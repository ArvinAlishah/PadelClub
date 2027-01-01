using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PadelClub.Services;

// SnappPay (Buy-Now-Pay-Later)؛ فعال‌سازی واقعی پس از دریافت مستندات و اعتبارنامه رسمی
public class SnappPayGateway : IPaymentGateway
{
    private readonly HttpClient _http;
    private readonly PaymentOptions _options;

    public SnappPayGateway(HttpClient http, IOptions<PaymentOptions> options)
    {
        _http = http;
        _options = options.Value;
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public string Name => "SnappPay";
    private GatewayProviderOptions Config => _options.Providers.TryGetValue(Name, out var c) ? c : new GatewayProviderOptions();

    public async Task<GatewayRequestResult> RequestAsync(decimal amountToman, string description, string callbackUrl, CancellationToken ct)
    {
        var cfg = Config;
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.BaseUrl))
            return new GatewayRequestResult(false, null, null, "درگاه SnappPay پیکربندی نشده است");
        try
        {
            var payload = new
            {
                amount = ToRial(amountToman),
                description,
                callbackUrl,
                terminalId = cfg.TerminalId
            };
            using var resp = await _http.PostAsync($"{cfg.BaseUrl}/api/v1/payment/request",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("authority", out var a) && doc.RootElement.TryGetProperty("paymentUrl", out var u))
            {
                var authority = a.GetString()!;
                return new GatewayRequestResult(true, authority, u.GetString(), null);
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
        var cfg = Config;
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.BaseUrl))
            return new GatewayVerifyResult(false, null, "درگاه SnappPay پیکربندی نشده است");
        try
        {
            var payload = new { authority, amount = ToRial(amountToman), terminalId = cfg.TerminalId };
            using var resp = await _http.PostAsync($"{cfg.BaseUrl}/api/v1/payment/verify",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("verified", out var v) && v.GetBoolean())
            {
                var refId = doc.RootElement.TryGetProperty("referenceId", out var r) ? r.GetString() : null;
                return new GatewayVerifyResult(true, refId, null);
            }
            return new GatewayVerifyResult(false, null, "پرداخت تأیید نشد");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GatewayVerifyResult(false, null, "NETWORK");
        }
    }

    // سیستم به تومان است؛ اکثر PSPهای ایرانی ریال می‌خواهند
    private static long ToRial(decimal toman)
    {
        var rial = toman * 10;
        if (rial != Math.Floor(rial))
            throw new InvalidOperationException($"AMOUNT_NOT_WHOLE_RIAL: {toman} Toman is not a whole Rial amount");
        return (long)rial;
    }
}

// دیجی‌پی؛ فعال‌سازی واقعی پس از دریافت مستندات و اعتبارنامه رسمی
public class DigiPayGateway : IPaymentGateway
{
    private readonly HttpClient _http;
    private readonly PaymentOptions _options;

    public DigiPayGateway(HttpClient http, IOptions<PaymentOptions> options)
    {
        _http = http;
        _options = options.Value;
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public string Name => "DigiPay";
    private GatewayProviderOptions Config => _options.Providers.TryGetValue(Name, out var c) ? c : new GatewayProviderOptions();

    public async Task<GatewayRequestResult> RequestAsync(decimal amountToman, string description, string callbackUrl, CancellationToken ct)
    {
        var cfg = Config;
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.BaseUrl))
            return new GatewayRequestResult(false, null, null, "درگاه DigiPay پیکربندی نشده است");
        try
        {
            var payload = new
            {
                amount = ToRial(amountToman),
                description,
                callbackUrl,
                terminalId = cfg.TerminalId
            };
            using var resp = await _http.PostAsync($"{cfg.BaseUrl}/api/v1/payment/request",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("authority", out var a) && doc.RootElement.TryGetProperty("paymentUrl", out var u))
            {
                var authority = a.GetString()!;
                return new GatewayRequestResult(true, authority, u.GetString(), null);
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
        var cfg = Config;
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.BaseUrl))
            return new GatewayVerifyResult(false, null, "درگاه DigiPay پیکربندی نشده است");
        try
        {
            var payload = new { authority, amount = ToRial(amountToman), terminalId = cfg.TerminalId };
            using var resp = await _http.PostAsync($"{cfg.BaseUrl}/api/v1/payment/verify",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("verified", out var v) && v.GetBoolean())
            {
                var refId = doc.RootElement.TryGetProperty("referenceId", out var r) ? r.GetString() : null;
                return new GatewayVerifyResult(true, refId, null);
            }
            return new GatewayVerifyResult(false, null, "پرداخت تأیید نشد");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new GatewayVerifyResult(false, null, "NETWORK");
        }
    }

    private static long ToRial(decimal toman)
    {
        var rial = toman * 10;
        if (rial != Math.Floor(rial))
            throw new InvalidOperationException($"AMOUNT_NOT_WHOLE_RIAL: {toman} Toman is not a whole Rial amount");
        return (long)rial;
    }
}
