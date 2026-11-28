
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using PadelClub.Api;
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

            // ---------- دیتابیس ----------
            builder.Services.AddDbContext<AppDbContext>(o =>
                o.UseSqlServer(config.GetConnectionString("Default")));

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

            builder.Services.AddAuthorization();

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
            builder.Services.AddScoped<IFileManager, FileManager>();

            builder.Services.AddHostedService<HoldExpiryWorker>();

            // ---------- کنترلرها ----------
            builder.Services.AddControllers(o =>
            {
                o.Filters.Add<ActiveUserFilter>();
                o.Filters.Add<ConcurrencyExceptionFilter>();
            });

            // ---------- Swagger ----------
            builder.Services.AddEndpointsApiExplorer();

            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo
                {
                    Title = "PadelClub API",
                    Version = "v1"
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

            // ---------- Rate Limiting ----------
            builder.Services.AddRateLimiter(o =>
            {
                o.RejectionStatusCode = 429;

                o.AddFixedWindowLimiter("auth", l =>
                {
                    l.PermitLimit = 10;
                    l.Window = TimeSpan.FromMinutes(1);
                });
            });

            var app = builder.Build();

            // ---------- Middleware ----------
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseHttpsRedirection();

            app.UseRateLimiter();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}
