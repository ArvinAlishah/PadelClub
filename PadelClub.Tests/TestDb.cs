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
                if (property.IsConcurrencyToken && property.ValueGenerated == ValueGenerated.OnAddOrUpdate)
                    mb.Entity(entityType.ClrType).Property(property.Name).ValueGeneratedNever();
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
