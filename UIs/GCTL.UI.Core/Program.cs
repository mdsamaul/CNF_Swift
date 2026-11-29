using GCTL.Core.Data;
using GCTL.Core.ViewModels.Menu;
using GCTL.Data.Context;
using GCTL.Data.DapperContext;
using GCTL.Data.Models;
using GCTL.Framework.Extensions;
using GCTL.Service.Menu;
//using GCTL.Data.Identity;
using GCTL.UI.Core;
using GCTL.UI.Core.Filters;
using GCTL.UI.Core.Helpers.BackgroundServices;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using OfficeOpenXml;
using QuestPDF.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------
// Serilog
// ---------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();

// ---------------------------------------------------------------------
// Data Protection (Persist keys across app restarts)
// ---------------------------------------------------------------------
var keysFolder = new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Keys"));
if (!keysFolder.Exists)
{
    keysFolder.Create();
}
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(keysFolder)
    .SetApplicationName("GCTL.UI.Core");

// ---------------------------------------------------------------------
// EF Core - Identity DbContext (Auto-decrypts if password is encrypted with ENC(...))
// ---------------------------------------------------------------------
var rawConnectionString = builder.Configuration.GetConnectionString("connection")
    ?? throw new InvalidOperationException("Connection string 'connection' not found in appsettings.json.");

var connectionString = GCTL.UI.Core.Helpers.ConnectionEncryptor.DecryptConnectionString(rawConnectionString);
builder.Configuration["ConnectionStrings:connection"] = connectionString;

// Register DB contexts and application services via extension methods
builder.Services.ConfigureContexts(builder.Configuration);
builder.Services.RegisterApplicationServices();
builder.Services.ReadConfigaration(builder.Configuration);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        // App-specific cookie name: other apps on the same server (e.g. under another IIS folder)
        // can't overwrite or read this login cookie.
        options.Cookie.Name = ".GCTL.Formosa.Auth";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var expiresUtc = context.Properties.ExpiresUtc;
                if (expiresUtc.HasValue && expiresUtc.Value < DateTimeOffset.UtcNow)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                var sessionId = context.Principal?.FindFirst("SessionId")?.Value;
                if (!string.IsNullOrEmpty(sessionId))
                {
                    var cache = context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
                    if (cache != null && cache.TryGetValue($"Session_Terminated_{sessionId}", out _))
                    {
                        // Session was terminated (e.g. single session superseded by a new login)
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return;
                    }

                    // Keep activity timestamp fresh in memory cache
                    cache?.Set($"UserSession_LastActivity_{sessionId}", DateTime.Now, TimeSpan.FromHours(1));
                }
            }
        };
    });
builder.Services.AddHostedService<StaleSessionSweepService>();

builder.Services.AddAutoMapper(cfg => { }, AppDomain.CurrentDomain.GetAssemblies());

// ---------------------------------------------------------------------
// MVC + Swagger
// ---------------------------------------------------------------------
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<BreadcrumbActionFilter>();
});
builder.Services.AddRazorPages(); // needed for Identity UI scaffolded pages
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
// Make HttpContext available to non-controller code via IHttpContextAccessor
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.Name = ".GCTL.Formosa.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// Quest PDF License
QuestPDF.Settings.License = LicenseType.Community;
ExcelPackage.License.SetNonCommercialOrganization("GCTL");

var app = builder.Build();

// Expose the DI service provider to the ServiceLocator for extension helpers.
GCTL.UI.Core.Helpers.ServiceLocator.ServiceProvider = app.Services;

// ---------------------------------------------------------------------
// IIS Virtual Application / Subdirectory / PathBase Middleware
// Automatically normalizes virtual directory paths (e.g., http://103.169.105.52/formosa26)
// so that routing, Razor TagHelpers, Url.Content("~/"), static files,
// cookies, and redirects work seamlessly both locally and when published under a sub-application.
// ---------------------------------------------------------------------
var configuredVirtualPath = builder.Configuration["ApplicationSettings:VirtualPath"]
    ?? builder.Configuration["VirtualPath"]
    ?? builder.Configuration["PathBase"];

if (!string.IsNullOrWhiteSpace(configuredVirtualPath))
{
    var pathBaseSegment = "/" + configuredVirtualPath.Trim().Trim('/');
    app.UsePathBase(pathBaseSegment);
}

app.Use((context, next) =>
{
    var path = context.Request.Path;

    // 1. Check configured virtual path from appsettings
    if (!string.IsNullOrWhiteSpace(configuredVirtualPath))
    {
        var normalizedSegment = "/" + configuredVirtualPath.Trim().Trim('/');
        if (path.StartsWithSegments(normalizedSegment, StringComparison.OrdinalIgnoreCase, out var remainingPath))
        {
            context.Request.PathBase = normalizedSegment;
            context.Request.Path = remainingPath;
            return next();
        }
    }

    // 2. Check X-Forwarded-Prefix header from reverse proxy (ARR, Nginx, YARP)
    var forwardedPrefix = context.Request.Headers["X-Forwarded-Prefix"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(forwardedPrefix))
    {
        forwardedPrefix = "/" + forwardedPrefix.Trim().Trim('/');
        context.Request.PathBase = forwardedPrefix;
        if (context.Request.Path.StartsWithSegments(forwardedPrefix, StringComparison.OrdinalIgnoreCase, out var remaining))
        {
            context.Request.Path = remaining;
        }
        return next();
    }

    // 3. Fallback for sub-application folder name "/formosa26"
    if (path.StartsWithSegments("/formosa26", StringComparison.OrdinalIgnoreCase, out var remPath))
    {
        context.Request.PathBase = "/formosa26";
        context.Request.Path = remPath;
    }

    return next();
});

// ---------------------------------------------------------------------
// Middleware pipeline
// ---------------------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/NotFoundPage", "?statusCode={0}");

// app.UseHttpsRedirection();
app.UseStaticFiles();

var docInfoDir = Path.Combine(app.Environment.ContentRootPath, "DocumentInfo");
if (!Directory.Exists(docInfoDir))
{
    Directory.CreateDirectory(docInfoDir);
}

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(docInfoDir),
    RequestPath = "/DocumentInfo"
});

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();