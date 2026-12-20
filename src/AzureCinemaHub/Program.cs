using System.Threading.RateLimiting;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using AzureCinemaHub.Data;
using AzureCinemaHub.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.ApplicationInsights;

var builder = WebApplication.CreateBuilder(args);
var local = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Blob:UseAzurite");
var migrate = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Cinema:MigrateOnStartup");
var configuration = builder.Configuration;
builder.Logging.AddFilter<Microsoft.Extensions.Logging.Console.ConsoleLoggerProvider>("AzureCinemaHub", LogLevel.Information);
var design = args.Contains("--design-time", StringComparer.Ordinal);
var sql = configuration.GetConnectionString("Cinema") ??
          (design ? "Server=localhost;Database=AzureCinemaHub;Integrated Security=True" :
              throw new InvalidOperationException("Укажіть ConnectionStrings__Cinema."));
var admins = configuration["Cinema:AdminPassword"];
var viewers = configuration["Cinema:ViewerPassword"];
if ((admins is not null && (admins.Length < 16 || admins.Length > 256 || string.IsNullOrWhiteSpace(admins))) ||
    (viewers is not null && (viewers.Length < 16 || viewers.Length > 256 || string.IsNullOrWhiteSpace(viewers))) ||
    (admins is not null && admins == viewers))
    throw new InvalidOperationException("Паролі мають бути різними та містити 16–256 символів.");

builder.Services.AddControllersWithViews(opts => opts.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<CinemaDb>(opts => opts.UseSqlServer(sql));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(opts =>
    {
        opts.LoginPath = "/Account/Login";
        opts.AccessDeniedPath = "/Account/Denied";
        opts.Cookie.HttpOnly = true;
        opts.Cookie.Name = "CinemaHub.Session";
        opts.Cookie.SameSite = SameSiteMode.Strict;
        opts.Cookie.SecurePolicy = local ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        opts.ExpireTimeSpan = TimeSpan.FromHours(4);
        opts.SlidingExpiration = false;
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(opts =>
{
    opts.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opts.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSingleton(_ =>
{
    if (local)
    {
        var emulator = configuration["Blob:ConnectionString"] ?? configuration["AZURE_STORAGE_CONNECTION_STRING"]
            ?? "UseDevelopmentStorage=true";
        var options = new BlobClientOptions();
        options.Retry.MaxRetries = 1;
        options.Retry.NetworkTimeout = TimeSpan.FromSeconds(4);
        var client = new BlobServiceClient(emulator, options);
        if (!client.Uri.IsLoopback) throw new InvalidOperationException("Емулятор має бути на loopback.");
        return client;
    }
    if (!Uri.TryCreate(configuration["Blob:ServiceUri"], UriKind.Absolute, out var uri) ||
        uri.Scheme != "https" || uri.IsLoopback || uri.Query.Length != 0 || uri.UserInfo.Length != 0 ||
        uri.AbsolutePath != "/" || !uri.Host.EndsWith(".blob.core.windows.net", StringComparison.Ordinal))
        throw new InvalidOperationException("Укажіть Blob__ServiceUri (HTTPS Azure Blob).");
    return new BlobServiceClient(uri, new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned));
});
builder.Services.AddSingleton<IBlobService, BlobService>();
builder.Services.AddHostedService<CleanupWorker>();
var insights = configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
if (!string.IsNullOrWhiteSpace(insights))
{
    builder.Services.AddApplicationInsightsTelemetry(opts => opts.ConnectionString = insights);
    builder.Services.AddApplicationInsightsTelemetryProcessor<SafeTelemetry>();
    builder.Logging.AddFilter<ApplicationInsightsLoggerProvider>("AzureCinemaHub", LogLevel.Information);
}

var app = builder.Build();
if (local)
{
    var container = app.Services.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(BlobService.ContainerName);
    await container.CreateIfNotExistsAsync(PublicAccessType.None);
    await container.SetAccessPolicyAsync(PublicAccessType.None);
}
if (migrate)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CinemaDb>().Database.MigrateAsync();
}
if (!local)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    try { await next(); }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
    catch (Exception e)
    {
        app.Logger.LogError("Помилка обробки запиту: {ErrorType}", e.GetType().Name);
        if (context.Response.HasStarted) { context.Abort(); return; }
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Сталася внутрішня помилка. Спробуйте ще раз пізніше.");
    }
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (CinemaDb db, BlobServiceClient storage, CancellationToken ct) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync(ct)) return Results.StatusCode(503);
        var container = storage.GetBlobContainerClient(BlobService.ContainerName);
        var status = await container.GetPropertiesAsync(cancellationToken: ct);
        return status.Value.PublicAccess == PublicAccessType.None ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503);
    }
    catch (Azure.RequestFailedException) { return Results.StatusCode(503); }
});
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
await app.RunAsync();
