using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PadelClub.Services;

public class PaymentOptions
{
    // Sandbox (فقط توسعه) یا Zarinpal
    public string Gateway { get; set; } = "";
    public string MerchantId { get; set; } = "";
    public bool ZarinpalSandbox { get; set; } = true;

    // آدرس کامل API که درگاه کاربر را به آن برمی‌گرداند، مثلا https://api.example.com/api/payments/callback
    public string CallbackUrl { get; set; } = "";

    // صفحه نتیجه در فرانت‌اند؛ پارامترهای purpose, id, status به آن اضافه می‌شود
    public string FrontendResultUrl { get; set; } = "";

    // درگاه‌های جدید (SnappPay/DigiPay)؛ فعال‌سازی فقط پس از مستندات و اعتبارنامه رسمی
    public Dictionary<string, GatewayProviderOptions> Providers { get; set; } = new();

    // ---------- مهلت‌های زمانی (دقیقه) ----------
    // پرداخت گروهی (دنگی)؛ پیش‌فرض ۲۰ دقیقه هم‌تراز GatewayHoldCapMinutes رزرو زمین
    public int GroupPaymentExpiryMinutes { get; set; } = 20;

    // توکن دعوت پرداخت گروهی؛ پیش‌فرض برابر مهلت پرداخت گروهی است
    // (دعوت‌نامه بعد از منقضی شدن خود گروه ارزشی ندارد)
    public int InviteTokenExpiryMinutes { get; set; } = 20;

    // رزرو موجودی محصول در پنجرهٔ درگاه؛ پیش‌فرض برابر سقف Hold زمین (BookingService.GatewayHoldCapMinutes)
    public int InventoryReservationExpiryMinutes { get; set; } = 20;
}

public class GatewayProviderOptions
{
    public bool Enabled { get; set; }
    public string DisplayName { get; set; } = "";
    public string? BaseUrl { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? TerminalId { get; set; }
    public decimal MinAmount { get; set; }
    public decimal MaxAmount { get; set; } = 500_000_000m;
    public int DisplayOrder { get; set; }
}

public record GatewayRequestResult(bool Success, string? Authority, string? PaymentUrl, string? Error);
public record GatewayVerifyResult(bool Success, string? RefId, string? Error);

// لایه انتزاعی درگاه؛ برای PSP دیگر فقط همین interface را پیاده کنید
public interface IPaymentGateway
{
    string Name { get; }
    Task<GatewayRequestResult> RequestAsync(decimal amountToman, string description, string callbackUrl, CancellationToken ct);
    Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amountToman, CancellationToken ct);
}

// فقط برای توسعه: پرداخت همیشه موفق است. در Production استفاده نکنید
public class SandboxGateway : IPaymentGateway
{
    public string Name => "Sandbox";

    public Task<GatewayRequestResult> RequestAsync(decimal amountToman, string description, string callbackUrl, CancellationToken ct)
    {
        var authority = "SANDBOX-" + Guid.NewGuid().ToString("N");
        var url = $"{callbackUrl}?Authority={authority}&Status=OK";
        return Task.FromResult(new GatewayRequestResult(true, authority, url, null));
    }

    public Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amountToman, CancellationToken ct)
        => Task.FromResult(new GatewayVerifyResult(authority.StartsWith("SANDBOX-"), "SBX-" + authority[^8..], null));
}

// مشخصات Endpointها و کدها را با مستندات فعلی زرین‌پال تطبیق دهید
public class ZarinpalGateway : IPaymentGateway
{
    private readonly HttpClient _http;
    private readonly PaymentOptions _options;

    public ZarinpalGateway(HttpClient http, IOptions<PaymentOptions> options)
    {
        _http = http;
        _options = options.Value;
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public string Name => "Zarinpal";
    private string Host => _options.ZarinpalSandbox ? "https://sandbox.zarinpal.com" : "https://payment.zarinpal.com";

    // سیستم به تومان است و زرین‌پال ریال می‌خواهد؛ مبلغ اعشاری ریال یعنی خطای محاسباتی و نباید بی‌صدا قطع شود
    private static long ToRial(decimal toman)
    {
        var rial = toman * 10;
        if (rial != Math.Floor(rial))
            throw new InvalidOperationException($"AMOUNT_NOT_WHOLE_RIAL: {toman} Toman is not a whole Rial amount");
        return (long)rial;
    }

    public async Task<GatewayRequestResult> RequestAsync(decimal amountToman, string description, string callbackUrl, CancellationToken ct)
    {
        try
        {
            var payload = new
            {
                merchant_id = _options.MerchantId, amount = ToRial(amountToman),
                callback_url = callbackUrl, description
            };
            using var resp = await _http.PostAsync($"{Host}/pg/v4/payment/request.json",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("code", out var code) && code.GetInt32() == 100
                && data.TryGetProperty("authority", out var authority))
            {
                var a = authority.GetString()!;
                return new GatewayRequestResult(true, a, $"{Host}/pg/StartPay/{a}", null);
            }
            return new GatewayRequestResult(false, null, null, "درگاه درخواست را نپذیرفت");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GatewayRequestResult(false, null, null, "ارتباط با درگاه برقرار نشد");
        }
    }

    public async Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amountToman, CancellationToken ct)
    {
        try
        {
            var payload = new { merchant_id = _options.MerchantId, amount = ToRial(amountToman), authority };
            using var resp = await _http.PostAsync($"{Host}/pg/v4/payment/verify.json",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

            // 100 = تأیید موفق، 101 = قبلاً تأیید شده
            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("code", out var code) && code.GetInt32() is 100 or 101)
            {
                var refId = data.TryGetProperty("ref_id", out var r) ? r.ToString() : null;
                return new GatewayVerifyResult(true, refId, null);
            }
            return new GatewayVerifyResult(false, null, "پرداخت تأیید نشد");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // خطای شبکه یعنی نتیجه نامشخص؛ Payment در حالت Pending می‌ماند تا Reconcile شود
            return new GatewayVerifyResult(false, null, "NETWORK");
        }
    }
}

public class PaymentService
{
    private readonly IPaymentGateway _gateway;
    private readonly PaymentOptions _options;

    public PaymentService(IPaymentGateway gateway, IOptions<PaymentOptions> options)
    {
        _gateway = gateway;
        _options = options.Value;
    }

    public string GatewayName => _gateway.Name;

    public Task<GatewayRequestResult> RequestAsync(decimal amount, string description, CancellationToken ct)
        => _gateway.RequestAsync(amount, description, _options.CallbackUrl, ct);

    public Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amount, CancellationToken ct)
        => _gateway.VerifyAsync(authority, amount, ct);

    public string FrontendUrl(string purpose, int id, bool success)
        => $"{_options.FrontendResultUrl}?purpose={purpose}&id={id}&status={(success ? "success" : "failed")}";

    public static string NewTrackingCode() => Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
}

// رجیستری درگاه‌ها: انتخاب adapter بر اساس کلید درگاه انتخابی کاربر
public class PaymentGatewayFactory
{
    private readonly IEnumerable<IPaymentGateway> _gateways;
    private readonly PaymentOptions _options;

    public PaymentGatewayFactory(IEnumerable<IPaymentGateway> gateways, IOptions<PaymentOptions> options)
    {
        _gateways = gateways;
        _options = options.Value;
    }

    // کلیدهای مجاز؛ Sandbox فقط در توسعه
    public IReadOnlyList<string> AvailableKeys(bool isProduction)
        => _gateways.Select(g => g.Name)
            .Where(n => n != "Sandbox" || !isProduction)
            .ToList();

    public IPaymentGateway Resolve(string? key, bool isProduction)
    {
        var name = string.IsNullOrWhiteSpace(key) ? DefaultKey(isProduction) : key.Trim();
        var gateway = _gateways.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Payment gateway '{name}' is not registered.");
        if (isProduction && gateway.Name == "Sandbox")
            throw new InvalidOperationException("Sandbox gateway is not allowed in production.");
        return gateway;
    }

    private string DefaultKey(bool isProduction)
        => string.IsNullOrWhiteSpace(_options.Gateway) ? (isProduction ? "Zarinpal" : "Sandbox") : _options.Gateway;
}
