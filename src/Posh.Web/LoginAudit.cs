using Microsoft.AspNetCore.Authentication.Cookies;
using Posh.Core;

namespace Posh.Web;

/// <summary>
/// Records every sign-in. Hooks the session cookie's SignedIn event, which both Inda.Rp and DevSignIn raise once per
/// sign-in (page loads and cookie renewals don't).
/// </summary>
public static class LoginAudit
{
    public static void AddLoginAudit(this IServiceCollection services) =>
        services.PostConfigureAll<CookieAuthenticationOptions>(o =>
        {
            var before = o.Events.OnSignedIn;
            o.Events.OnSignedIn = async ctx =>
            {
                await before(ctx);
                var sp = ctx.HttpContext.RequestServices;
                if (ctx.Principal is null || PoshApi.PhoneOf(ctx.Principal) is not { } phone) return;
                var at = sp.GetRequiredService<TimeProvider>().GetUtcNow();
                // The name inda.id gives fills in a new record; after that the person's own spelling stays.
                var name = PoshApi.ClaimName(ctx.Principal) ?? "";
                try
                {
                    await sp.GetRequiredService<AuditStore>().UpdateAsync(phone,
                        p => p with { Name = p.Name.Length > 0 ? p.Name : name, Logins = [.. p.Logins, at] });
                }
                catch (Exception e)
                {
                    // A disk problem shouldn't lock people out, but the gap in the record must be visible.
                    sp.GetRequiredService<ILoggerFactory>().CreateLogger("Posh.Audit").LogError(e, "Couldn't record a sign-in");
                }
            };
        });
}
