using Inda.Rp;
using Posh.Core;
using Posh.Web;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// The audit record. A relative Posh:AuditFolder is inside the app folder; in production point it at a disk that deploys leave alone.
builder.Services.AddSingleton(new AuditStore(Path.Combine(builder.Environment.ContentRootPath,
    config["Posh:AuditFolder"] is { Length: > 0 } folder ? folder : "_audit")));
builder.Services.AddSingleton(new Training(Path.Combine(builder.Environment.ContentRootPath, "Content")));
builder.Services.AddSingleton(TimeProvider.System);

// ---------------- sign-in with inda.id
// Inda:ClientId + Inda:ClientSecret → OIDC (Inda.Rp 2.1). Keep the secret in Key Vault / app settings / user-secrets.
var indaClientId = config["Inda:ClientId"];
var useInda = !string.IsNullOrWhiteSpace(indaClientId);
if (useInda)
{
    var options = new IndaOptions
    {
        ClientId = indaClientId,
        ClientSecret = config["Inda:ClientSecret"],
        SessionLifetime = TimeSpan.FromDays(config.GetValue("Inda:SessionDays", 1)),
    };
    if (config["Inda:Issuer"] is { Length: > 0 } issuer) options.Issuer = new Uri(issuer); // https://beta.inda.io/ to test on Beta
    builder.Services.AddIndaIdentity(options);
    builder.Services.AddControllers(); // Inda.Rp's /inda/login, /inda/logout, /inda/callback
}
else if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDevSignIn();
}
else
{
    throw new InvalidOperationException("Set Inda:ClientId and Inda:ClientSecret for the inda.id OIDC app.");
}
builder.Services.AddLoginAudit();
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.Logger.LogInformation("Audit folder: {Folder}", app.Services.GetRequiredService<AuditStore>().Folder);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
    app.UseHsts();
}
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Revalidated on every load, so a deploy reaches people straight away.
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});
app.UseRouting();
if (useInda) app.UseIndaIdentity(); else app.UseAuthentication();
app.UseAuthorization();

if (useInda) app.MapControllers(); else app.MapDevSignIn();
app.MapPoshApi();

app.Run();
