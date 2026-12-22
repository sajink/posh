using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Posh.Core;

namespace Posh.Web;

/// <summary>
/// Sign-in with a code sent to the person's mobile. There are no accounts or passwords; the cookie only lets them finish
/// the slides and quiz, and ends when the browser closes or after Posh:SessionHours.
/// </summary>
public static class SignIn
{
    public sealed record PhoneDto(string? Phone);
    public sealed record CodeDto(string? Phone, string? Code);
    public sealed record SentDto(int ResendIn);

    /// <summary>The 10-digit number of the signed-in person.</summary>
    public static string? PhoneOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? Phone.Normalize(user.Identity.Name) : null;

    public static void AddMobileSignIn(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var sms = (config.GetSection("Sms").Get<SmsOptions>() ?? new SmsOptions()).Resolve();
        if (sms.Url.Length > 0)
        {
            sms.Validate();
            // The default HTTP logs include the address, which can hold the code.
            builder.Services.AddHttpClient("sms", c => c.Timeout = TimeSpan.FromSeconds(15)).RemoveAllLoggers();
            builder.Services.AddSingleton<ISmsSender>(sp => new HttpSmsSender(sp.GetRequiredService<IHttpClientFactory>().CreateClient("sms"),
                sms, sp.GetRequiredService<ILogger<HttpSmsSender>>()));
        }
        else if (builder.Environment.IsDevelopment()) builder.Services.AddSingleton<ISmsSender, ConsoleSmsSender>();
        else throw new InvalidOperationException("Set Sms:ApiKey, or Sms:Url for another SMS provider. See README.md.");

        builder.Services.AddSingleton(config.GetSection("Otp").Get<OtpLimits>() ?? new OtpLimits());
        builder.Services.AddSingleton<OtpService>();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = "posh-s";
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromHours(config.GetValue("Posh:SessionHours", 8));
            o.SlidingExpiration = false;
        });
    }

    public static void MapSignIn(this WebApplication app)
    {
        app.MapPost("/api/otp", async (PhoneDto dto, HttpContext http, OtpService otp) =>
        {
            if (Phone.Normalize(dto.Phone) is not { } phone) return Problem(400, "badPhone");
            return await otp.SendAsync(phone, http.Connection.RemoteIpAddress?.ToString() ?? "") switch
            {
                OtpSend.Sent => Results.Ok(new SentDto((int)otp.Limits.ResendAfter.TotalSeconds)),
                OtpSend.TooSoon => Problem(429, "tooSoon"),
                OtpSend.TooMany => Problem(429, "tooManyCodes"),
                _ => Problem(502, "smsFailed"),
            };
        });

        app.MapPost("/api/session", async (CodeDto dto, HttpContext http, OtpService otp, AuditStore store, TimeProvider time) =>
        {
            if (Phone.Normalize(dto.Phone) is not { } phone) return Problem(400, "badPhone");
            switch (otp.Check(phone, dto.Code))
            {
                case OtpCheck.Wrong: return Problem(400, "wrongCode");
                case OtpCheck.Expired: return Problem(400, "codeExpired");
                case OtpCheck.TooManyTries: return Problem(400, "tooManyTries");
            }
            await EnterAsync(http, phone, store, time);
            return Results.NoContent();
        });

        app.MapDelete("/api/session", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return Results.NoContent();
        });
    }

    /// <summary>
    /// For looking around on a developer machine: with Posh:DemoPhone set, opening the site signs that number in without a
    /// code. The app refuses to start with it anywhere but in Development.
    /// </summary>
    public static void UseDemoSignIn(this WebApplication app)
    {
        var setting = app.Configuration["Posh:DemoPhone"];
        if (string.IsNullOrWhiteSpace(setting)) return;
        if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Posh:DemoPhone skips sign-in, so it only works in Development.");
        var phone = Phone.Normalize(setting) ?? throw new InvalidOperationException("Posh:DemoPhone must be a 10-digit Indian mobile number.");
        app.Logger.LogWarning("Demo: everyone is signed in as {Phone} without a code", phone);
        app.Use(async (http, next) =>
        {
            if (http.Request.Path == "/api/me" && HttpMethods.IsGet(http.Request.Method) && PhoneOf(http.User) is null)
                await EnterAsync(http, phone, app.Services.GetRequiredService<AuditStore>(), app.Services.GetRequiredService<TimeProvider>());
            await next();
        });
    }

    /// <summary>Records the sign-in, then gives the cookie, so nobody gets in without a trace.</summary>
    private static async Task EnterAsync(HttpContext http, string phone, AuditStore store, TimeProvider time)
    {
        var at = time.GetUtcNow();
        await store.UpdateAsync(phone, p => p with { Logins = [.. p.Logins, at] });
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, phone)], CookieAuthenticationDefaults.AuthenticationScheme));
        await http.SignInAsync(http.User);
    }

    /// <summary>The page shows its own text for the code, in the person's language.</summary>
    private static IResult Problem(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}
