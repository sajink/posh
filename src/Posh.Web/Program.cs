using Posh.Core;
using Posh.Web;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
// This installation's own values, such as the SMS sender. Not in the repository. Environment variables and arguments still win.
config.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables().AddCommandLine(args);

// The audit record. A relative Posh:AuditFolder is inside the app folder, or on Azure App Service in HOME, which deploys leave alone.
var home = config["WEBSITE_SITE_NAME"] is { Length: > 0 } ? config["HOME"] : null;
builder.Services.AddSingleton(new AuditStore(Path.Combine(home is { Length: > 0 } ? home : builder.Environment.ContentRootPath,
    config["Posh:AuditFolder"] is { Length: > 0 } folder ? folder : "_audit")));
builder.Services.AddSingleton(new Training(Path.Combine(builder.Environment.ContentRootPath, "Content")));
builder.Services.AddSingleton(TimeProvider.System);

builder.AddMobileSignIn();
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
app.UseAuthentication();
app.UseDemoSignIn();
app.UseAuthorization();

app.MapSignIn();
app.MapPoshApi();

app.Run();
