using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using PadelClub.Data;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;

namespace PadelClub.Tests;

// SQLite نمی‌تواند rowversion را سمت سرور بسازد؛ توکن به‌صورت مقدار اولیه و تریگر شبیه‌سازی می‌شود.
public class TestAppDbContext : AppDbContext
{
    public TestAppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);
        foreach (var entityType in mb.Model.GetEntityTypes())
            foreach (var property in entityType.GetProperties())
            {
                if (property.IsConcurrencyToken && property.ValueGenerated == ValueGenerated.OnAddOrUpdate)
                    mb.Entity(entityType.ClrType).Property(property.Name).ValueGeneratedNever();
                if (property.ClrType == typeof(DateTimeOffset))
                    mb.Entity(entityType.ClrType).Property<DateTimeOffset>(property.Name)
                        .HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
                else if (property.ClrType == typeof(DateTimeOffset?))
                    mb.Entity(entityType.ClrType).Property<DateTimeOffset?>(property.Name)
                        .HasConversion(v => v.HasValue ? v.Value.UtcTicks : (long?)null,
                            v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : (DateTimeOffset?)null);
            }
    }
}

public sealed class FakeGateway : IPaymentGateway
{
    public string Name => "fake";
    public Task<GatewayRequestResult> RequestAsync(decimal amount, string description, string callbackUrl, CancellationToken ct)
        => Task.FromResult(new GatewayRequestResult(true, "AUTH-TEST", "https://example.invalid/pay", null));
    public Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amount, CancellationToken ct)
        => Task.FromResult(new GatewayVerifyResult(true, "REF-TEST", null));
}

public sealed class FakeDbConnection : DbConnection
{
    private ConnectionState _state = ConnectionState.Closed;

    public List<FakeDbCommand> Commands { get; } = new();
    public int ScalarResult { get; set; }
    public int OpenCount { get; private set; }
    public int CloseCount { get; private set; }

    [AllowNull]
    public override string ConnectionString { get; set; } = "";
    public override string Database => "Fake";
    public override string DataSource => "Fake";
    public override string ServerVersion => "16.0.1000";
    public override ConnectionState State => _state;
    public override void ChangeDatabase(string databaseName) { }
    public override void Close() { _state = ConnectionState.Closed; CloseCount++; }
    public override void Open() { _state = ConnectionState.Open; OpenCount++; }
    public override Task OpenAsync(CancellationToken cancellationToken) { Open(); return Task.CompletedTask; }
    public override Task CloseAsync() { Close(); return Task.CompletedTask; }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        => new FakeDbTransaction(this, isolationLevel);

    protected override DbCommand CreateDbCommand()
    {
        var command = new FakeDbCommand(this) { ScalarResult = ScalarResult };
        Commands.Add(command);
        return command;
    }
}

public sealed class FakeDbTransaction : DbTransaction
{
    private readonly DbConnection _connection;
    private readonly IsolationLevel _isolationLevel;

    public FakeDbTransaction(DbConnection connection, IsolationLevel isolationLevel)
    {
        _connection = connection;
        _isolationLevel = isolationLevel;
    }

    public override IsolationLevel IsolationLevel => _isolationLevel;
    protected override DbConnection DbConnection => _connection;
    public override void Commit() { }
    public override void Rollback() { }
    public override Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public override Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class FakeDbCommand : DbCommand
{
    private readonly FakeDbParameterCollection _parameters = new();

    public FakeDbCommand(DbConnection connection) => DbConnection = connection;

    public int ScalarResult { get; set; }
    public int ExecuteScalarCount { get; private set; }

    [AllowNull]
    public override string CommandText { get; set; } = "";
    public override int CommandTimeout { get; set; }
    public override CommandType CommandType { get; set; }
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get; set; }
    protected override DbParameterCollection DbParameterCollection => _parameters;
    protected override DbTransaction? DbTransaction { get; set; }
    public override void Cancel() { }
    public override int ExecuteNonQuery() => ScalarResult;
    public override object? ExecuteScalar() => RunScalar();
    public override void Prepare() { }
    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) => Task.FromResult(ScalarResult);
    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) => Task.FromResult<object?>(RunScalar());
    protected override DbParameter CreateDbParameter() => new FakeDbParameter();
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();

    private int RunScalar()
    {
        ExecuteScalarCount++;
        return ScalarResult;
    }
}

public sealed class FakeDbParameter : DbParameter
{
    public override DbType DbType { get; set; }
    public override ParameterDirection Direction { get; set; }
    public override bool IsNullable { get; set; }
    [AllowNull]
    public override string ParameterName { get; set; } = "";
    [AllowNull]
    public override string SourceColumn { get; set; } = "";
    public override object? Value { get; set; }
    public override bool SourceColumnNullMapping { get; set; }
    public override int Size { get; set; }
    public override void ResetDbType() { }
}

public sealed class FakeDbParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _items = new();

    public override int Count => _items.Count;
    public override object SyncRoot => _items;
    public override int Add(object value) { _items.Add((DbParameter)value); return _items.Count - 1; }
    public override void AddRange(Array values) { foreach (var value in values) Add(value!); }
    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((DbParameter)value);
    public override bool Contains(string value) => _items.Any(p => p.ParameterName == value);
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
    public override int IndexOf(string parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);
    public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
    public override void Remove(object value) => _items.Remove((DbParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName)
    {
        var index = IndexOf(parameterName);
        if (index >= 0) _items.RemoveAt(index);
    }
    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
    protected override void SetParameter(string parameterName, DbParameter value)
    {
        var index = IndexOf(parameterName);
        if (index >= 0) _items[index] = value;
        else Add(value);
    }
}

// یک پایگاه‌داده SQLite در حافظه با مدل واقعی AppDbContext
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection;

    public TestDb()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        Options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using var db = Create();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw(
            "CREATE TRIGGER wallet_rv AFTER UPDATE ON Wallets BEGIN UPDATE Wallets SET RowVersion = randomblob(8) WHERE Id = NEW.Id; END;");
        db.Database.ExecuteSqlRaw(
            "CREATE TRIGGER order_rv AFTER UPDATE ON Orders BEGIN UPDATE Orders SET RowVersion = randomblob(8) WHERE Id = NEW.Id; END;");
    }

    public DbContextOptions<AppDbContext> Options { get; }

    public TestAppDbContext Create() => new(Options);

    public BookingService Bookings(TestAppDbContext db)
    {
        var payments = new PaymentService(new FakeGateway(), Microsoft.Extensions.Options.Options.Create(new PaymentOptions()));
        return new BookingService(db, new SlotService(db), new WalletService(db), payments);
    }

    public void Dispose() => _connection.Dispose();
}

public sealed record ClubFixture(int ClubId, int CourtId, int PlayerAProfileId, int PlayerBProfileId, DateTime LocalDate);

public static class Seed
{
    public static ClubFixture Club(TestAppDbContext db, DateTime localDate, string timezone = "Asia/Tehran")
    {
        var province = new Province { Name = "Tehran" };
        db.Add(province);
        db.SaveChanges();
        var city = new City { Name = "Tehran", ProvinceId = province.Id };
        db.Add(city);
        db.SaveChanges();

        var ownerUser = User(db, "09120000000", city, province);
        var owner = new RentalOwnerProfile { UserId = ownerUser.Id, IsVerified = true, BusinessName = "Owner" };
        db.Add(owner);
        db.SaveChanges();

        var club = new Club
        {
            RentalOwnerProfileId = owner.Id, Name = "Club", Status = ClubStatus.Approved, IsActive = true,
            CityId = city.Id, EstablishmentYear = 1400
        };
        db.Add(club);
        db.SaveChanges();

        var court = new Court { ClubId = club.Id, Name = "Court 1", HourlyRate = 1_000_000m, MinimumBookingPayment = 500_000m, IsActive = true };
        db.Add(court);
        db.Add(new ClubSettings { ClubId = club.Id, Timezone = timezone, DefaultSlotDurationMinutes = 60, AdvanceBookingDays = 30, MinNoticeMinutes = 0 });
        db.Add(new OpeningHour { ClubId = club.Id, DayOfWeek = localDate.DayOfWeek, OpenTime = timezone == "Asia/Tehran" ? TimeSpan.FromHours(8) : TimeSpan.FromHours(1), CloseTime = timezone == "Asia/Tehran" ? TimeSpan.FromHours(23) : TimeSpan.FromHours(5), IsActive = true });
        db.SaveChanges();

        var userA = User(db, "09120000011", city, province);
        var userB = User(db, "09120000012", city, province);
        var profileA = new PlayerProfile { UserId = userA.Id, Status = PlayerStatusEnum.Offline };
        var profileB = new PlayerProfile { UserId = userB.Id, Status = PlayerStatusEnum.Offline };
        db.AddRange(profileA, profileB);
        db.SaveChanges();

        return new ClubFixture(club.Id, court.Id, profileA.Id, profileB.Id, localDate.Date);
    }

    public static User User(TestAppDbContext db, string mobile, City city, Province province)
    {
        var existing = db.Users.FirstOrDefault(u => u.Mobile == mobile);
        if (existing is not null) return existing;
        var user = new User
        {
            Mobile = mobile, Name = "Test", LastName = mobile, PasswordHash = "x",
            CityId = city.Id, ProvinceId = province.Id
        };
        db.Add(user);
        db.SaveChanges();
        return user;
    }

    public static DateTime SlotStartUtc(DateTime localDate, int hour)
        => TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(localDate.Date.AddHours(hour), DateTimeKind.Unspecified),
            SlotService.IranTimeZone);
}
