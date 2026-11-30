using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PadelClub.Services;

// کارهای زمان‌بندی‌شده هر یک دقیقه: آزادسازی Holdها، تمام‌شدن رزروها و مچ‌ها، بستن ثبت‌نام تورنمنت‌ها
// ثبت: builder.Services.AddHostedService<HoldExpiryWorker>();
// اگر چند Instance دارید فقط یکی باید این Worker را اجرا کند (یا از Hangfire استفاده کنید)
public class HoldExpiryWorker(IServiceScopeFactory scopes, ILogger<HoldExpiryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var sp = scope.ServiceProvider;

                var expired = await sp.GetRequiredService<BookingService>().ExpireStaleAsync(stoppingToken);
                var matches = await sp.GetRequiredService<MatchLifecycleService>().AdvanceAsync(stoppingToken);
                var completed = await sp.GetRequiredService<BookingService>().CompleteFinishedAsync(stoppingToken);
                var tournaments = await sp.GetRequiredService<TournamentManagementService>().CloseDueRegistrationsAsync(stoppingToken);

                if (expired + completed + matches + tournaments > 0)
                    log.LogInformation("Holds expired: {Expired}, bookings completed: {Completed}, matches advanced: {Matches}, registrations closed: {Tournaments}",
                        expired, completed, matches, tournaments);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "HoldExpiryWorker failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
