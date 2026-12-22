using System.Security.Claims;
using System.Text;
using Posh.Core;

namespace Posh.Web;

/// <summary>
/// JSON API under /api; every route needs a signed-in phone. The quiz opens only after every slide is finished,
/// is marked on the server, and /api/admin is limited to the phones in Posh:Admins (404 for anyone else).
/// </summary>
public static class PoshApi
{
    public sealed record MeDto(string Phone, string Name, string Language, int SlidesDone, int SlideCount, bool IsAdmin, string? CommitteeContact, IReadOnlyList<Attempt> Attempts);
    public sealed record ProfileDto(string Name, string Language);
    public sealed record ProgressDto(int SlidesDone);
    public sealed record AnswersDto(string Language, int[] Answers);
    /// <summary>Key is only sent once the person has passed; Review lists the slides to read again.</summary>
    public sealed record ResultDto(int Score, int Total, bool Passed, IReadOnlyList<bool> Correct, IReadOnlyList<int> Review, IReadOnlyList<int>? Key, DateTimeOffset TakenAt);

    /// <summary>The 10-digit phone inda.id puts in Identity.Name.</summary>
    public static string? PhoneOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? Phone.Normalize(user.Identity.Name) : null;

    public static string? ClaimName(ClaimsPrincipal user)
    {
        var name = $"{user.FindFirstValue(ClaimTypes.GivenName)} {user.FindFirstValue(ClaimTypes.Surname)}".Trim();
        return name.Length > 0 && Phone.Normalize(name) is null ? name : null;
    }

    /// <summary>Posh:Admins is a comma-separated list of mobile numbers.</summary>
    private static bool IsAdmin(IConfiguration config, string phone) =>
        (config["Posh:Admins"] ?? "").Split(',', StringSplitOptions.TrimEntries).Any(a => Phone.Normalize(a) == phone);

    public static void MapPoshApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
        {
            if (PhoneOf(ctx.HttpContext.User) is null) return Results.Unauthorized();
            ctx.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(ctx);
        });

        api.MapGet("/me", async (ClaimsPrincipal user, AuditStore store, Training training, IConfiguration config, CancellationToken ct) =>
        {
            var phone = PhoneOf(user)!;
            var p = await store.GetAsync(phone, ct);
            var contact = config["Posh:CommitteeContact"];
            return new MeDto(phone, p.Name, p.Language, p.SlidesDone, training.SlideCount, IsAdmin(config, phone),
                string.IsNullOrWhiteSpace(contact) ? null : contact, p.Attempts);
        });

        api.MapPut("/me", async (ProfileDto dto, ClaimsPrincipal user, AuditStore store, Training training, CancellationToken ct) =>
        {
            var name = dto.Name?.Trim() ?? "";
            if (name.Length is 0 or > 80) return Problem("Enter your full name (up to 80 characters).");
            if (training.Get(dto.Language) is null) return Problem("Pick one of the listed languages.");
            await store.UpdateAsync(PhoneOf(user)!, p => p with { Name = name, Language = dto.Language }, ct);
            return Results.NoContent();
        });

        // Slides are finished one at a time and in order.
        api.MapPut("/me/progress", async (ProgressDto dto, ClaimsPrincipal user, AuditStore store, Training training, TimeProvider time, CancellationToken ct) =>
        {
            var phone = PhoneOf(user)!;
            var p = await store.GetAsync(phone, ct);
            if (dto.SlidesDone <= p.SlidesDone) return Results.NoContent();
            if (dto.SlidesDone != p.SlidesDone + 1 || dto.SlidesDone > training.SlideCount) return Problem("Finish the slides in order.");
            await store.UpdateAsync(phone, now => dto.SlidesDone <= now.SlidesDone ? now : now with
            {
                SlidesDone = dto.SlidesDone,
                TrainedAt = dto.SlidesDone == training.SlideCount ? time.GetUtcNow() : null,
            }, ct);
            return Results.NoContent();
        });

        api.MapGet("/training/{lang}", (string lang, Training training) =>
            training.Get(lang) is { } c ? Results.Ok(c.Slides) : Results.NotFound());

        api.MapGet("/quiz/{lang}", async (string lang, ClaimsPrincipal user, AuditStore store, Training training, CancellationToken ct) =>
        {
            if (training.Get(lang) is not { } c) return Results.NotFound();
            var p = await store.GetAsync(PhoneOf(user)!, ct);
            return p.SlidesDone < training.SlideCount ? Locked() : Results.Ok(c.Quiz);
        });

        api.MapPost("/attempts", async (AnswersDto dto, ClaimsPrincipal user, AuditStore store, Training training, TimeProvider time, CancellationToken ct) =>
        {
            var phone = PhoneOf(user)!;
            var p = await store.GetAsync(phone, ct);
            if (p.SlidesDone < training.SlideCount) return Locked();
            if (p.Name.Length == 0) return Problem("Enter your full name first.");
            if (training.Get(dto.Language) is null) return Problem("Pick one of the listed languages.");
            if (training.Quiz.Mark(dto.Answers) is not { } r) return Problem("Answer every question.");
            var now = time.GetUtcNow();
            var attempt = new Attempt(p.Name, dto.Language, r.Score, r.Total, r.Passed, now, dto.Answers);
            await store.UpdateAsync(phone, x => x with { Attempts = [.. x.Attempts, attempt] }, ct);
            var review = training.Quiz.ReviewSlide.Where((_, i) => !r.Correct[i]).Distinct().Order().ToList();
            // Which answers were wrong is held back until they pass, so a retake isn't trial and error.
            return Results.Ok(new ResultDto(r.Score, r.Total, r.Passed, r.Passed ? r.Correct : [], review, r.Passed ? training.Quiz.Key : null, now));
        });

        // ---------------- training record
        var admin = api.MapGroup("/admin").AddEndpointFilter(async (ctx, next) =>
            IsAdmin(ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>(), PhoneOf(ctx.HttpContext.User)!)
                ? await next(ctx) : Results.NotFound());

        admin.MapGet("/people", async (AuditStore store, Training training, CancellationToken ct) => await ReportAsync(store, training, ct));

        admin.MapGet("/people.csv", async (AuditStore store, Training training, IConfiguration config, CancellationToken ct) =>
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(config["Posh:TimeZone"] is { Length: > 0 } z ? z : "Asia/Kolkata");
            var csv = Report.Csv(await ReportAsync(store, training, ct), zone);
            return Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(csv)], "text/csv", "posh-training-record.csv");
        });
    }

    private static async Task<List<ReportRow>> ReportAsync(AuditStore store, Training training, CancellationToken ct) =>
        Report.Build(await store.GetAllAsync(ct), training);

    private static IResult Locked() => Results.Problem(statusCode: 403, title: "Finish the training slides first.");
    private static IResult Problem(string message) => Results.Problem(statusCode: 400, title: message);
}
