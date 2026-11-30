using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace PadelClub.Data;

// CreatedAt و UpdatedAt را خودکار پر می‌کند؛ فقط برای انتیتی‌هایی که این فیلدها را دارند
public sealed class AuditInterceptor(TimeProvider time) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null) return;
        var now = time.GetUtcNow().UtcDateTime;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added) Set(entry, "CreatedAt", now, onlyIfEmpty: true);
            if (entry.State == EntityState.Modified) Set(entry, "UpdatedAt", now, onlyIfEmpty: false);
        }
    }

    private static void Set(EntityEntry entry, string name, DateTime value, bool onlyIfEmpty)
    {
        var meta = entry.Metadata.FindProperty(name);
        if (meta is null || (meta.ClrType != typeof(DateTime) && meta.ClrType != typeof(DateTime?))) return;

        var property = entry.Property(name);
        if (onlyIfEmpty && property.CurrentValue is DateTime existing && existing != default) return;
        property.CurrentValue = value;
    }
}
