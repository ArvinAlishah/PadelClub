
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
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
            builder.Services.Configure<JwtOptions>(config.GetSection("Jwt"));
            builder.Services.Configure<PaymentOptions>(config.GetSection("Payment"));

            // ---------- زمان (قابل تعویض در تست) و خطاهای استاندارد ----------
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddProblemDetails();

            // ---------- دیتابیس ----------
            builder.Services.AddSingleton<AuditInterceptor>();
            builder.Services.AddDbContext<AppDbContext>((sp, o) => o
                .UseSqlServer(config.GetConnectionString("Default"))
                .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));

            builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

            // ---------- احراز هویت JWT ----------
            var jwt = config.GetSection("Jwt").Get<JwtOptions>()
                      ?? throw new InvalidOperationException("بخش Jwt در تنظیمات پیدا نشد");

            if (Encoding.UTF8.GetByteCount(jwt.Secret) < 32)
                throw new InvalidOperationException("Jwt:Secret باید حداقل ۳۲ بایت باشد");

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

            builder.Services.AddSingleton<TokenService>();
            builder.Services.AddSingleton<PasswordService>();

            builder.Services.AddHttpClient<ZarinpalGateway>();

            builder.Services.AddScoped<IPaymentGateway>(sp =>
                config["Payment:Gateway"] == "Zarinpal"
                    ? sp.GetRequiredService<ZarinpalGateway>()
                    : new SandboxGateway());

            builder.Services.AddScoped<PaymentService>();
            builder.Services.AddScoped<WalletService>();
            builder.Services.AddScoped<SlotService>();
            builder.Services.AddScoped<BookingService>();
            builder.Services.AddScoped<OrderService>();

            // خانه، غرفه باشگاه، اجاره‌دهنده، بازیکن
            builder.Services.AddScoped<PlayerProfileService>();
            builder.Services.AddScoped<PlayerService>();
            builder.Services.AddScoped<ClubAccessService>();
            builder.Services.AddScoped<CardQueryService>();
            builder.Services.AddScoped<HomeService>();
            builder.Services.AddScoped<FeaturedService>();
            builder.Services.AddScoped<ClubStorefrontService>();
            builder.Services.AddScoped<CourtPublicService>();
            builder.Services.AddScoped<RentalOwnerService>();

            // مچ: چرخه زمان و امتیازدهی
            builder.Services.AddScoped<MatchLifecycleService>();
            builder.Services.AddScoped<MatchRatingService>();
            builder.Services.AddScoped<MatchResultService>();
            builder.Services.AddScoped<CoachService>();
            builder.Services.AddScoped<AdminService>();

            // تورنمنت
            builder.Services.AddScoped<TournamentFinanceService>();
            builder.Services.AddScoped<TournamentQueryService>();
            builder.Services.AddScoped<TournamentRegistrationService>();
            builder.Services.AddScoped<TournamentManagementService>();
            builder.Services.AddScoped<IFileManager, FileManager>();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<AuditService>();

            builder.Services.AddHostedService<HoldExpiryWorker>();

            // ---------- کنترلرها ----------
            builder.Services.AddControllers(o =>
            {
                o.Filters.Add<ActiveUserFilter>();
                o.Filters.Add<ConcurrencyExceptionFilter>();
            });

            // ---------- Swagger ----------
            builder.Services.AddEndpointsApiExplorer();

            // ---------- Rate Limiting ----------
            builder.Services.AddRateLimiter(o =>
            {
                o.RejectionStatusCode = 429;

                o.AddFixedWindowLimiter("auth", l =>
                {
                    l.PermitLimit = 10;
                    l.Window = TimeSpan.FromMinutes(1);
                });

                // آپلود عکس: هر IP حداکثر ۳۰ فایل در دقیقه (پردازش WebP سنگین است)
                o.AddPolicy("upload", ctx => RateLimitPartition.GetFixedWindowLimiter(
                    ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
            });

            var app = builder.Build();

            // ---------- Middleware ----------
            if (app.Environment.IsDevelopment())
            {
         
            }
            else
            {
                app.UseExceptionHandler();      // خطای ۵۰۰ هم با قالب ProblemDetails
            }

            app.UseStatusCodePages();

            app.UseHttpsRedirection();

            // عکس‌های آپلودشده: نام‌ها GUID هستند (تغییرناپذیر)، پس کش بلندمدت امن است
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    var h = ctx.Context.Response.Headers;
                    h["X-Content-Type-Options"] = "nosniff";
                    h["Content-Security-Policy"] = "default-src 'none'; sandbox";
                    h["Cache-Control"] = "public,max-age=31536000,immutable";
                }
            });

            app.UseRateLimiter();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();
            app.MapHealthChecks("/health");

            app.Run();
        }
    }
}
