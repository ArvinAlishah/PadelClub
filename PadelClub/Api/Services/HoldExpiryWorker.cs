using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PadelClub.Services;

// معادل جاب‌های expire_holds و complete_bookings سند؛ هر یک دقیقه
// ثبت: builder.Services.AddHostedService<HoldExpiryWorker>();
// اگر چند Instance دارید، فقط یکی باید این Worker را اجرا کند
public class HoldExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<HoldExpiryWorker> _log;

    public HoldExpiryWorker(IServiceScopeFactory scopes, ILogger<HoldExpiryWorker> log)
    {
        _scopes = scopes; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var bookings = scope.ServiceProvider.GetRequiredService<BookingService>();
                var expired = await bookings.ExpireStaleAsync(stoppingToken);
                var completed = await bookings.CompleteFinishedAsync(stoppingToken);
                if (expired + completed > 0) _log.LogInformation("Holds expired: {Expired}, bookings completed: {Completed}", expired, completed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "HoldExpiryWorker failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
