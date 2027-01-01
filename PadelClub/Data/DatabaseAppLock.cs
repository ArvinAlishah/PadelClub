using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PadelClub.Data;

// قفل درون‌پردازه‌ای و اختیاری SQL Server (sp_getapplock) برای جلوگیری از پردازش هم‌زمان توسط چند Instance
public static class DatabaseAppLock
{
    private static readonly SemaphoreSlim ProcessGate = new(1, 1);

    public static async Task<IAsyncDisposable> AcquireInProcessAsync(CancellationToken ct)
    {
        await ProcessGate.WaitAsync(ct);
        return new ProcessRelease();
    }

    // باید داخل یک تراکنش فعال فراخوانی شود؛ در SQLite بدون خطا true برمی‌گردد
    public static async Task<bool> TryAcquireTransactionAsync(AppDbContext db, string resource, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer()) return true;

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);
        try
        {
            var transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            var result = await ExecuteAppLockAsync(connection, resource, "Transaction", ct, transaction);
            return result >= 0;
        }
        finally
        {
            if (openedHere) await connection.CloseAsync();
        }
    }

    // قفل Session روی یک اتصال باز نگهداشته‌شده؛ در SQLite بدون خطا یک قفل no-op برمی‌گرداند
    public static async Task<IAsyncDisposable?> TryAcquireSessionAsync(AppDbContext db, string resource, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer())
            return NoopLock.Instance;

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);

        var result = await ExecuteAppLockAsync(connection, resource, "Session", ct);
        if (result < 0)
        {
            if (openedHere) await connection.CloseAsync();
            return null;
        }

        return new SessionLock(connection, resource, openedHere);
    }

    private static async Task<int> ExecuteAppLockAsync(DbConnection connection, string resource, string owner,
        CancellationToken ct, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        if (transaction is not null) command.Transaction = transaction;
        command.CommandText = "DECLARE @result int; EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = @lockOwner, @LockTimeout = 0; SELECT @result;";

        var resourceParameter = command.CreateParameter();
        resourceParameter.ParameterName = "@resource";
        resourceParameter.Value = resource;
        command.Parameters.Add(resourceParameter);

        var ownerParameter = command.CreateParameter();
        ownerParameter.ParameterName = "@lockOwner";
        ownerParameter.Value = owner;
        command.Parameters.Add(ownerParameter);

        var scalar = await command.ExecuteScalarAsync(ct);
        return Convert.ToInt32(scalar);
    }

    private sealed class ProcessRelease : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            ProcessGate.Release();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class NoopLock : IAsyncDisposable
    {
        public static readonly NoopLock Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SessionLock(DbConnection connection, string resource, bool closeOnDispose) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';";
                var resourceParameter = command.CreateParameter();
                resourceParameter.ParameterName = "@resource";
                resourceParameter.Value = resource;
                command.Parameters.Add(resourceParameter);
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                if (closeOnDispose) await connection.CloseAsync();
            }
        }
    }
}
