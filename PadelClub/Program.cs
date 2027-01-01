
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using PadelClub.Common;
using PadelClub.Data;
using PadelClub.Services;
using System.Text;
using System.Threading.RateLimiting;

namespace PadelClub
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var config = builder.Configuration;

            // ---------- تنظیمات ----------
            var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
            jwt.Secret = ResolveJwtSecret(config);
            builder.Services.Configure<JwtOptions>(o =>
            {
                config.GetSection("Jwt").Bind(o);
                o.Secret = jwt.Secret;
            });

            var paymentOptions = config.GetSection("Payment").Get<PaymentOptions>() ?? new PaymentOptions();
            ValidatePaymentOptions(paymentOptions, builder.Environment.IsDevelopment());
            builder.Services.Configure<PaymentOptions>(config.GetSection("Payment"));

            // ---------- زمان (قابل تعویض در تست) و خطاهای استاندارد ----------
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddProblemDetails();

            // ---------- دیتابیس ----------
            var connectionString = config.GetConnectionString("Default");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "ConnectionStrings:Default is not configured. Set ConnectionStrings__Default in the environment.");

            builder.Services.AddSingleton<AuditInterceptor>();
            builder.Services.AddDbContext<AppDbContext>((sp, o) => o
                .UseSqlServer(connectionString)
                .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));

            builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

            // ---------- احراز هویت JWT ----------
            builder.Services
                .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(o =>
                {
                    o.MapInboundClaims = true;

                    o.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Issuer,

                        ValidateAudience = true,
                        ValidAudience = jwt.Audience,

                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(jwt.Secret)),

                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero
                    };
                });

            builder.Services.AddAppAuthorization();

            // ---------- سرویس‌ها ----------
            builder.Services.AddMemoryCache();
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSingleton<ActiveUserCache>();

            builder.Services.AddSingleton<TokenService>();
            builder.Services.AddSingleton<PasswordService>();

            builder.Services.AddHttpClient<ZarinpalGateway>();
            builder.Services.AddHttpClient<SnappPayGateway>();
            builder.Services.AddHttpClient<DigiPayGateway>();

            var isDevelopment = builder.Environment.IsDevelopment();
            builder.Services.AddScoped<IPaymentGateway>(sp =>
            {
                var gatewayName = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaymentOptions>>().Value.Gateway;
                if (gatewayName == "Zarinpal")
                    return sp.GetRequiredService<ZarinpalGateway>();
                if (gatewayName == "Sandbox" && isDevelopment)
                    return new SandboxGateway();
                throw new InvalidOperationException(
                    $"Payment gateway '{gatewayName}' is not allowed in environment '{builder.Environment.EnvironmentName}'.");
            });

            // همه adapterها برای رجیستری چنددرگاهی
            builder.Services.AddScoped<SandboxGateway>();
            builder.Services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<SandboxGateway>());
            builder.Services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<ZarinpalGateway>());
            builder.Services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<SnappPayGateway>());
            builder.Services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<DigiPayGateway>());
            builder.Services.AddScoped<PaymentGatewayFactory>();
            builder.Services.AddScoped<IdempotencyService>();
            builder.Services.AddScoped<PaymentOrchestrator>();
            builder.Services.AddScoped<GroupPaymentService>();
            builder.Services.AddScoped<InventoryReservationService>();

            builder.Services.AddScoped<PaymentService>();
            builder.Services.AddScoped<WalletService>();
            builder.Services.AddScoped<SlotService>();
            builder.Services.AddScoped<BookingService>();
            builder.Services.AddScoped<BookingQueryService>();
            builder.Services.AddScoped<MatchService>();
            builder.Services.AddScoped<OrderService>();

            // خانه، غرفه باشگاه، اجاره‌دهنده، بازیکن
            builder.Services.AddScoped<PlayerProfileService>();
            builder.Services.AddScoped<PlayerService>();
            builder.Services.AddScoped<ClubAccessService>();
            builder.Services.AddScoped<CardQueryService>();
            builder.Services.AddScoped<ReviewService>();
            builder.Services.AddScoped<CartService>();
            builder.Services.AddScoped<HomeService>();
            builder.Services.AddScoped<FeaturedService>();
            builder.Services.AddScoped<ClubStorefrontService>();
            builder.Services.AddScoped<CourtPublicService>();
            builder.Services.AddScoped<RentalOwnerService>();

            // مچ: چرخه زمان و امتیازدهی
            builder.Services.AddScoped<MatchLifecycleService>();
            builder.Services.AddScoped<MatchRatingService>();

            // تورنمنت
            builder.Services.AddScoped<TournamentFinanceService>();
            builder.Services.AddScoped<TournamentQueryService>();
            builder.Services.AddScoped<TournamentRegistrationService>();
            builder.Services.AddScoped<TournamentManagementService>();
            builder.Services.AddScoped<IFileManager, FileManager>();

            // شبکه اجتماعی
            builder.Services.AddScoped<SocialProfileService>();
            builder.Services.AddScoped<FollowService>();
            builder.Services.AddScoped<PostService>();
            builder.Services.AddScoped<LikeService>();
            builder.Services.AddScoped<CommentService>();
            builder.Services.AddScoped<FavoriteService>();
            builder.Services.AddScoped<SportPreferenceService>();
            builder.Services.AddScoped<ProfileHubService>();

            builder.Services.AddHostedService<HoldExpiryWorker>();
            builder.Services.AddScoped<PaymentReconciliationService>();
            builder.Services.AddHostedService<PaymentReconciliationWorker>();

            // ---------- کنترلرها ----------
            builder.Services.AddControllers(o =>
            {
                o.Filters.Add<ActiveUserFilter>();
                o.Filters.Add<ConcurrencyExceptionFilter>();
            });
            builder.Services.Configure<ApiBehaviorOptions>(o =>
            {
                o.InvalidModelStateResponseFactory = context =>
                    new BadRequestObjectResult(ApiErrors.Validation(context));
            });

            // ---------- Swagger ----------
            builder.Services.AddEndpointsApiExplorer();

            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo
                {
                    Title = "PadelClub API",
                    Version = "v1",
                    Description = """
                        واحد پول همهٔ مبالغ: تومان (Toman). درگاه زرین‌پال مقدار را به ریال تبدیل می‌کند (×۱۰).

                        مقادیر OrderStatus:
                        Pending = 1, Paid = 2, Delivered = 3, Cancelled = 4,
                        Refunded = 5, PartiallyPaid = 6, Expired = 7

                        مقادیر PaymentTransactionStatus: Pending = 1, Verified = 2, Failed = 3
                        مقادیر GroupPaymentStatus: Pending = 1, Completed = 2, Cancelled = 3, Expired = 4

                        درخواست‌های مالی (checkout، order pay، group-share pay) هدر اختیاری Idempotency-Key می‌پذیرند:
                        همان کاربر + همان کلید + همان بدنه، نتیجهٔ اصلی را برمی‌گرداند؛ همان کلید با بدنهٔ متفاوت 409.
                        """
                });

                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Enter your JWT token"
                });

                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
                });
            });

            // ---------- CORS ----------
            var allowedOrigins = ResolveCorsOrigins(config);
            builder.Services.AddCors(o => o.AddPolicy("Frontend", policy =>
            {
                if (allowedOrigins.Length > 0)
                    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
            }));

            // ---------- Forwarded Headers ----------
            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            });

            // ---------- Rate Limiting ----------
            builder.Services.AddRateLimiter(o =>
            {
                o.RejectionStatusCode = 429;

                o.AddPolicy("auth", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                o.AddPolicy("public", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 60,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                o.AddPolicy("search", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 30,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                o.AddPolicy("avatar", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.User.FindFirst(
                            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                            ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                o.AddPolicy("review", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));
            });

            var app = builder.Build();

            // ---------- دیتابیس: مسیردهی اختیاری migration در Startup ----------
            if (!EF.IsDesignTime && app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
            {
                using var scope = app.Services.CreateScope();
                scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
            }

            // ---------- فایل‌های آپلودشده ----------
            var webRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
            var uploadsPath = Path.Combine(webRoot, "uploads");
            Directory.CreateDirectory(uploadsPath);

            // ---------- Middleware ----------
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }
            else
            {
                app.UseExceptionHandler();      // خطای ۵۰۰ هم با قالب ProblemDetails
            }

            app.UseStatusCodePages();

            app.UseForwardedHeaders();
            app.UseCors("Frontend");

            app.UseHttpsRedirection();

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(uploadsPath),
                RequestPath = "/uploads",
                OnPrepareResponse = ctx =>
                    ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=604800"
            });

            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();

            app.MapControllers();
            app.MapHealthChecks("/health");

            app.Run();
        }

        public static string[] ResolveCorsOrigins(IConfiguration config)
            => (config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
                .Select(o => o?.Trim().TrimEnd('/'))
                .Where(o => !string.IsNullOrWhiteSpace(o))
                .Select(o => o!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        public static string ResolveJwtSecret(IConfiguration config)
        {
            var secret = config["Jwt:Secret"];
            if (string.IsNullOrWhiteSpace(secret))
                secret = config["JWT_SECRET"];

            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException(
                    "Jwt:Secret is not configured. Set Jwt:Secret in configuration or the JWT_SECRET environment variable.");

            if (secret.Contains("YourSuperSecret", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "Jwt:Secret contains a default placeholder value. Configure a strong secret.");

            if (Encoding.UTF8.GetByteCount(secret) < 32)
                throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes long.");

            return secret;
        }

        public static void ValidatePaymentOptions(PaymentOptions options, bool isDevelopment)
        {
            if (isDevelopment) return;

            if (!string.Equals(options.Gateway, "Zarinpal", StringComparison.Ordinal))
                throw new InvalidOperationException("Payment:Gateway must be 'Zarinpal' in non-Development environments.");

            if (string.IsNullOrWhiteSpace(options.MerchantId))
                throw new InvalidOperationException("Payment:MerchantId is required in non-Development environments.");

            if (!IsAbsoluteHttpUri(options.CallbackUrl))
                throw new InvalidOperationException("Payment:CallbackUrl must be an absolute HTTP(S) URI in non-Development environments.");

            if (!IsAbsoluteHttpUri(options.FrontendResultUrl))
                throw new InvalidOperationException("Payment:FrontendResultUrl must be an absolute HTTP(S) URI in non-Development environments.");
        }

        private static bool IsAbsoluteHttpUri(string? value)
            => Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
