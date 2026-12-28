using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using HIS.BLL;
using HIS.DAL;
using HIS.DAL.Seed;
using HIS.Web.Common;
using HIS.Web.Data;
using HIS.Web.Services;
using HIS.Web.Workers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Npgsql;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Add DAL & BLL
builder.Services.AddHisDataAccess(builder.Configuration);
builder.Services.AddHisBusiness(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddDataProtection();
builder.Services.Configure<ChatbotOptions>(builder.Configuration.GetSection(ChatbotOptions.SectionName));
builder.Services.AddSingleton<IChatJwtService, ChatJwtService>();
builder.Services.AddSingleton<IChatSessionService, ChatSessionService>();
builder.Services.AddScoped<ITriageRuleProvider, TriageRuleProvider>();
builder.Services.AddHttpClient("HospitalChatbot", (sp, client) =>
{
    var chatbot = sp.GetRequiredService<IOptions<ChatbotOptions>>().Value;
    client.BaseAddress = new Uri(chatbot.BaseUrl, UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(chatbot.TimeoutSeconds, 1, 120));
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    UseCookies = false,
    AllowAutoRedirect = false
});
builder.Services.ConfigureOptions<HIS.Web.Common.AccountStatusCookieOptions>();

// Cookie Authentication (default scheme) + HospitalChatBearer for chatbot read APIs
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    })
    .AddScheme<AuthenticationSchemeOptions, HospitalChatBearerHandler>(
        HospitalChatBearerDefaults.AuthenticationScheme, _ => { });

// Authorization Policies (Cổng Bệnh nhân)
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("PatientOnly", policy => policy.RequireClaim(ClaimTypes.Role, "PATIENT"));
    options.AddPolicy(HospitalChatBearerDefaults.ReadPolicyName, policy =>
    {
        policy.AddAuthenticationSchemes(HospitalChatBearerDefaults.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("role", "PATIENT");
        policy.RequireAssertion(context =>
        {
            var scopes = context.User.FindAll("scope")
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return scopes.Contains(HospitalChatBearerDefaults.RequiredScope, StringComparer.Ordinal);
        });
    });
});

// MVC & Antiforgery
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

// Rate limiting for authentication endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        var policy = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        if (policy is "register" or "password-reset-request" or "password-reset-confirm" or "guest-booking")
        {
            await context.HttpContext.Response.WriteAsJsonAsync(new
            {
                success = false,
                message = "Bạn đã gửi quá nhiều yêu cầu. Vui lòng đợi một phút rồi thử lại."
            }, cancellationToken: ct);
            return;
        }

        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Bạn đã thử đăng nhập quá nhiều lần. Vui lòng đợi một phút rồi thử lại.", ct);
    };
    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    foreach (var (name, limit) in new[] { ("register", 3), ("password-reset-request", 3), ("password-reset-confirm", 10), ("guest-booking", 20) })
    {
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    }
});

// Health checks
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

// Background workers
builder.Services.AddHostedService<HoldExpirationWorker>();
builder.Services.AddHostedService<OverdueMaintenanceWorker>();
builder.Services.AddSingleton<PasswordResetQueue>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<PasswordResetQueue>());
builder.Services.AddSingleton<PaymentReceiptEmailQueue>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<PaymentReceiptEmailQueue>());

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();
        var error = feature?.Error;

        if (context.Request.Path.StartsWithSegments("/api"))
        {
            if (error is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
            {
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
                return;
            }

            var isDbUnavailable = error is NpgsqlException or TimeoutException
                || error?.InnerException is NpgsqlException or TimeoutException;
            var statusCode = isDbUnavailable
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status500InternalServerError;
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiExceptionHandler");
            logger.LogError(error, "Unhandled API exception on {Path} (Status={StatusCode}, TraceId={TraceId})",
                context.Request.Path, statusCode, context.TraceIdentifier);

            context.Response.StatusCode = statusCode;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = statusCode,
                Title = isDbUnavailable ? "Dịch vụ cơ sở dữ liệu tạm thời không khả dụng" : "Đã xảy ra lỗi hệ thống",
                Detail = isDbUnavailable
                    ? "Không thể kết nối cơ sở dữ liệu lúc này. Vui lòng thử lại sau."
                    : "Không thể xử lý yêu cầu lúc này. Vui lòng thử lại sau.",
                Extensions = { ["traceId"] = context.TraceIdentifier }
            }, options: null, contentType: "application/problem+json; charset=utf-8");
            return;
        }

        if (!app.Environment.IsDevelopment())
        {
            context.Response.Redirect("/Home/Error");
        }
        else if (error != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    if (httpContext.Response.StatusCode == StatusCodes.Status404NotFound
        && HttpMethods.IsGet(httpContext.Request.Method)
        && !httpContext.Request.Path.StartsWithSegments("/api"))
    {
        var originalPath = httpContext.Request.Path;
        var originalQueryString = httpContext.Request.QueryString;

        httpContext.Request.Path = "/Home/NotFound";
        httpContext.Request.QueryString = QueryString.Empty;
        try
        {
            await statusCodeContext.Next(httpContext);
        }
        finally
        {
            httpContext.Request.Path = originalPath;
            httpContext.Request.QueryString = originalQueryString;
        }
    }
});

app.UseHttpsRedirection();
app.UseStaticFiles();

// Request Localization: vi-VN
var supportedCultures = new[] { new CultureInfo("vi-VN") };
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("vi-VN"),
    SupportedCultures = supportedCultures,
    SupportedUICultures = supportedCultures
});

app.UseRouting();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Route mappings
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

app.MapDefaultControllerRoute();

app.MapHealthChecks("/health");

// Khởi tạo cấu hình nghiệp vụ mặc định trong mọi môi trường (idempotent, không ghi đè giá trị đã sửa).
using (var seedScope = app.Services.CreateScope())
{
    var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
    var clock = seedScope.ServiceProvider.GetRequiredService<TimeProvider>();
    var startupLogger = seedScope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    try
    {
        await SystemConfigurationSeeder.EnsureSeededAsync(db, clock);
    }
    catch (NpgsqlException ex)
    {
        startupLogger.LogCritical(ex, "Startup failed: cannot initialize SystemConfigurations in PostgreSQL (SqlState={SqlState}).", ex.SqlState);
        throw;
    }
    catch (Exception ex)
    {
        startupLogger.LogCritical(ex, "Startup failed while seeding SystemConfigurations ({ErrorType}).", ex.GetType().Name);
        throw;
    }
}

// Run DevDataSeeder: tự bỏ qua trừ khi Seed:Enabled=true (Development, hoặc env Seed__Enabled trên Render).
await DevDataSeeder.SeedAsync(app.Services);

app.Run();

public partial class Program { }
