using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PadelClub.Data;

namespace PadelClub.Services;

// کارهای زمان‌بندی‌شده هر یک دقیقه: آزادسازی Holdها، تمام‌شدن رزروها و مچ‌ها، بستن ثبت‌نام تورنمنت‌ها
// ثبت: builder.Services.AddHostedService<HoldExpiryWorker>();
// قفل توزیع‌شده (SQL Server sp_getapplock) مانع اجرای هم‌زمان این Worker در چند Instance می‌شود
public class HoldExpiryWorker(IServiceScopeFactory scopes, ILogger<HoldExpiryWorker> log) : BackgroundService
{
    private static readonly SemaphoreSlim InstanceGate = new(1, 1);
    private const string WorkerLockResource = "padelclub:hold-expiry-worker";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if (!await InstanceGate.WaitAsync(0, stoppingToken))
                continue;

            try
            {
                using var lockScope = scopes.CreateScope();
                var lockDb = lockScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var distributedLock = await DatabaseAppLock.TryAcquireSessionAsync(lockDb, WorkerLockResource, stoppingToken);
                if (distributedLock is null)
                {
                    log.LogDebug("Another instance is running HoldExpiryWorker; skipping this tick");
                    continue;
                }

                await using (distributedLock)
                {
                    using var scope = scopes.CreateScope();
                    var sp = scope.ServiceProvider;

                    var expired = await sp.GetRequiredService<BookingService>().ExpireStaleAsync(stoppingToken);
                    var matches = await sp.GetRequiredService<MatchLifecycleService>().AdvanceAsync(stoppingToken);
                    var completed = await sp.GetRequiredService<BookingService>().CompleteFinishedAsync(stoppingToken);
                    var tournaments = await sp.GetRequiredService<TournamentManagementService>().CloseDueRegistrationsAsync(stoppingToken);
                    var reservations = await sp.GetRequiredService<InventoryReservationService>().ExpireDueAsync(stoppingToken);
                    var groupsExpired = await sp.GetRequiredService<GroupPaymentService>().ExpireDueAsync(stoppingToken);

                    if (expired + completed + matches + tournaments + reservations + groupsExpired > 0)
                        log.LogInformation("Holds expired: {Expired}, bookings completed: {Completed}, matches advanced: {Matches}, registrations closed: {Tournaments}, inventory reservations released: {Reservations}, group payments expired: {Groups}",
                            expired, completed, matches, tournaments, reservations, groupsExpired);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "HoldExpiryWorker failed");
            }
            finally
            {
                InstanceGate.Release();
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
