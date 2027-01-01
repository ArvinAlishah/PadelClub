using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace PadelClub.Services;

public class JwtOptions
{
    // حداقل ۳۲ کاراکتر؛ از User Secrets یا متغیر محیطی بخوانید، نه از فایل کد
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "PadelClub";
    public string Audience { get; set; } = "PadelClub";
    public int ExpiryMinutes { get; set; } = 120;
}

public record IssuedToken(string AccessToken, DateTime ExpiresAt);

public class TokenService
{
    private readonly JwtOptions _options;

    public TokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
        if (Encoding.UTF8.GetByteCount(_options.Secret) < 32)
            throw new InvalidOperationException("Jwt:Secret باید حداقل ۳۲ بایت باشد");
    }

    // در هر توکن دقیقاً یک نقش است: نقشی که کاربر هنگام ورود انتخاب کرده
    public IssuedToken Create(int userId, int tokenVersion, string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role),
            new Claim("tv", tokenVersion.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.ExpiryMinutes);

        var token = new JwtSecurityToken(_options.Issuer, _options.Audience, claims, now, expires, credentials);
        return new IssuedToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

// هش PBKDF2 استاندارد ASP.NET Core (با Salt و تعداد تکرار بالا)
public class PasswordService
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Dummy = new();

    // برای کاربر ناموجود هم یک بار هش بررسی می‌شود تا زمان پاسخ چیزی لو ندهد
    private static readonly string DummyHash = Hasher.HashPassword(Dummy, "dummy-password-for-timing");

    public string Hash(string password) => Hasher.HashPassword(Dummy, password);

    public (bool Ok, bool NeedsRehash) Verify(string? hash, string password)
    {
        var result = Hasher.VerifyHashedPassword(Dummy, hash ?? DummyHash, password);
        var ok = hash is not null && result != PasswordVerificationResult.Failed;
        return (ok, ok && result == PasswordVerificationResult.SuccessRehashNeeded);
    }
}
