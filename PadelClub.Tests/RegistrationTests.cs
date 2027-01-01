using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public sealed class NoopFileManager : IFileManager
{
    public Task<string> UploadAsync(IFormFile file, string folder) => Task.FromResult($"/uploads/{folder}/test");
    public Task<bool> DeleteAsync(string fileUrl) => Task.FromResult(true);
    public Task<string> UpdateAsync(IFormFile newFile, string oldFileUrl, string folder) => Task.FromResult($"/uploads/{folder}/test");
}

// رگرسیون رفع باگ: ثبت‌نام تکراری باید ۴۰۹ MOBILE_EXISTS بدهد، نه ۵۰۰
public class RegistrationTests
{
    private sealed class TempWebEnv : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "padel-uploads-" + Guid.NewGuid().ToString("N"));
        public string ContentRootPath { get; set; } = System.IO.Path.GetTempPath();
        public string ApplicationName { get; set; } = "Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private static AuthController Controller(TestAppDbContext db, IFileManager? files = null)
    {
        var tokens = new TokenService(Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Secret = "test-secret-key-that-is-long-enough-1234567890"
        }));
        return new AuthController(db, tokens, new PasswordService(), new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), files ?? new NoopFileManager())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public async Task Register_with_invalid_image_returns_400_invalid_image()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var cityId = await SeedCity(db);
        var dto = Dto(cityId, "09121111112");
        dto.Images = new List<IFormFile>
        {
            new FormFile(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("not an image")), 0, 12, "Images", "fake.jpg")
        };

        var result = await Controller(db, new FileManager(new TempWebEnv())).Register(dto, CancellationToken.None);

        Assert.Equal(400, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Equal("INVALID_IMAGE", problem.Extensions["code"]);
        await using var check = fixture.Create();
        Assert.False(await check.Users.AnyAsync(u => u.Mobile == "09121111112"));
    }

    private static RegisterDto Dto(int cityId, string mobile) => new()
    {
        Mobile = mobile, Password = "Password123", Name = "Test", LastName = "User", CityId = cityId
    };

    private static async Task<int> SeedCity(TestAppDbContext db)
    {
        var province = new PadelClub.Entities.Province { Name = "Tehran" };
        db.Add(province);
        await db.SaveChangesAsync();
        var city = new PadelClub.Entities.City { Name = "Tehran", ProvinceId = province.Id };
        db.Add(city);
        await db.SaveChangesAsync();
        return city.Id;
    }

    [Fact]
    public async Task Registering_an_existing_mobile_returns_409_mobile_exists()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var cityId = await SeedCity(db);

        var first = await Controller(db).Register(Dto(cityId, "09121111111"), CancellationToken.None);
        var second = await Controller(db).Register(Dto(cityId, "09121111111"), CancellationToken.None);

        Assert.Equal(409, (second.Result as ObjectResult)?.StatusCode);
        var problem = (second.Result as ObjectResult)?.Value as ProblemDetails;
        Assert.Equal("MOBILE_EXISTS", problem?.Extensions["code"]);
    }

    [Theory]
    [InlineData(2601, "Cannot insert duplicate key row in object 'dbo.Users' with unique index 'IX_Users_Mobile'. The duplicate key value is (0912).", true)]
    [InlineData(2627, "Violation of UNIQUE KEY constraint 'IX_Users_Mobile'. Cannot insert duplicate key.", true)]
    [InlineData(2601, "Cannot insert duplicate key row in object 'dbo.LedgerEntries' with unique index 'IX_LedgerEntries_IdempotencyKey'.", false)]
    [InlineData(547, "The INSERT statement conflicted with the FOREIGN KEY constraint 'FK_Users_Cities_CityId'.", false)]
    [InlineData(1205, "Transaction was deadlocked on lock resources.", false)]
    public void Duplicate_mobile_detection_is_specific(int number, string message, bool expected)
    {
        Assert.Equal(expected, DatabaseErrors.IsDuplicateKey(number, message, DatabaseErrors.UserMobileIndex));
    }

    [Fact]
    public void Duplicate_mobile_detection_ignores_other_providers()
    {
        // SQLite یک خطای یکتا نمی‌دهد که با SqlException شناسایی شود؛ نباید اشتباه «تکراری» تفسیر شود
        using var fixture = new TestDb();
        using var db = fixture.Create();
        db.Database.ExecuteSqlRaw("CREATE TABLE t (m TEXT UNIQUE)");
        db.Database.ExecuteSqlRaw("INSERT INTO t (m) VALUES ('a')");

        var ex = Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(
            () => db.Database.ExecuteSqlRaw("INSERT INTO t (m) VALUES ('a')"));

        Assert.False(DatabaseErrors.IsDuplicateKey(2601, ex.Message, DatabaseErrors.UserMobileIndex));
    }

    // رقابت واقعی دو ثبت‌نام هم‌زمان فقط روی SQL Server آزمون‌پذیر است (ایندکس یکتا + ۲۶۰۱/۲۶۲۷)
    [Fact(Skip = "نیازمند SQL Server است: خطای ایندکس یکتا (2601/2627) در SQLite قابل تولید نیست")]
    public Task Two_simultaneous_registrations_with_one_mobile_succeed_exactly_once() => Task.CompletedTask;
}

// رگرسیون C9: ادمین نباید کاربر دارای نقش مدیریتی (Admin/SuperAdmin) را غیرفعال/فعال کند یا نقشش را تغییر دهد
public sealed class AdminUserGuardTests
{
    private static AdminUsersController Controller(TestAppDbContext db, int actorId, string role)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, actorId.ToString()),
            new Claim(ClaimTypes.Role, role)
        }, "test");
        return new AdminUsersController(db, new ActiveUserCache(new MemoryCache(new MemoryCacheOptions())))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    private static async Task<(int ActorId, int TargetId)> SeedActorAndTarget(TestAppDbContext db)
    {
        var seed = Seed.Club(db, DateTime.UtcNow.AddDays(7).Date);
        var actor = await db.Users.FirstAsync(u => u.Mobile == "09120000012");
        var target = await db.Users.FirstAsync(u => u.Mobile == "09120000011");
        db.UserRoles.Add(new UserRoleEntity { UserId = actor.Id, RoleId = 5 });   // Admin
        db.UserRoles.Add(new UserRoleEntity { UserId = target.Id, RoleId = 6 });  // SuperAdmin
        db.UserRoles.Add(new UserRoleEntity { UserId = target.Id, RoleId = 1 });  // Player
        await db.SaveChangesAsync();
        return (actor.Id, target.Id);
    }

    [Fact]
    public async Task Admin_cannot_deactivate_or_activate_a_privileged_user()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (actorId, targetId) = await SeedActorAndTarget(db);

        var deactivate = await Controller(db, actorId, AppRoles.Admin).Deactivate(targetId, null, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(deactivate).StatusCode);

        var target = await db.Users.FirstAsync(u => u.Id == targetId);
        target.IsActive = false;
        await db.SaveChangesAsync();

        var activate = await Controller(db, actorId, AppRoles.Admin).Activate(targetId, null, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(activate).StatusCode);

        await using var check = fixture.Create();
        Assert.False((await check.Users.SingleAsync(u => u.Id == targetId)).IsActive);
    }

    [Fact]
    public async Task Admin_cannot_change_roles_of_a_privileged_user()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var (actorId, targetId) = await SeedActorAndTarget(db);

        // نقش هدف غیرمدیریتی است اما چون کاربر SuperAdmin است تغییر نقشش ممنوع است
        var add = await Controller(db, actorId, AppRoles.Admin)
            .AddRole(targetId, new RoleAssignDto { Role = "Coach" }, CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(add).StatusCode);

        var remove = await Controller(db, actorId, AppRoles.Admin).RemoveRole(targetId, "Player", CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(remove).StatusCode);

        await using var check = fixture.Create();
        Assert.Equal(2, await check.UserRoles.CountAsync(r => r.UserId == targetId && r.IsActive));
    }

    [Fact]
    public async Task SuperAdmin_can_still_deactivate_an_admin_user()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, DateTime.UtcNow.AddDays(7).Date);
        var superAdmin = await db.Users.FirstAsync(u => u.Mobile == "09120000012");
        var admin = await db.Users.FirstAsync(u => u.Mobile == "09120000011");
        db.UserRoles.Add(new UserRoleEntity { UserId = superAdmin.Id, RoleId = 6 });
        db.UserRoles.Add(new UserRoleEntity { UserId = admin.Id, RoleId = 5 });
        await db.SaveChangesAsync();

        var result = await Controller(db, superAdmin.Id, AppRoles.SuperAdmin).Deactivate(admin.Id, null, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        await using var check = fixture.Create();
        Assert.False((await check.Users.SingleAsync(u => u.Id == admin.Id)).IsActive);
    }
}

// رگرسیون C5: رکورد شارژ کیف پول باید پیش از فراخوانی درگاه با وضعیت Pending ذخیره شود
public sealed class WalletTopUpTests
{
    private sealed class InspectingGateway : IPaymentGateway
    {
        private readonly TestAppDbContext _db;
        public InspectingGateway(TestAppDbContext db) => _db = db;

        public string Name => "inspect";
        public bool Succeed { get; set; } = true;
        public bool RowExistedDuringRequest { get; private set; }
        public TopUpStatus? StatusDuringRequest { get; private set; }
        public string? AuthorityDuringRequest { get; private set; }

        public async Task<GatewayRequestResult> RequestAsync(decimal amount, string description, string callbackUrl, CancellationToken ct)
        {
            var row = await _db.WalletTopUps.AsNoTracking().OrderByDescending(t => t.Id).FirstOrDefaultAsync(ct);
            RowExistedDuringRequest = row is not null;
            StatusDuringRequest = row?.Status;
            AuthorityDuringRequest = row?.Authority;
            return Succeed
                ? new GatewayRequestResult(true, "AUTH-TOPUP", "https://example.invalid/pay", null)
                : new GatewayRequestResult(false, null, null, "gateway down");
        }

        public Task<GatewayVerifyResult> VerifyAsync(string authority, decimal amount, CancellationToken ct)
            => Task.FromResult(new GatewayVerifyResult(true, "REF-TOPUP", null));
    }

    private static WalletController Controller(TestAppDbContext db, int userId, InspectingGateway gateway)
    {
        var payments = new PaymentService(gateway, Options.Create(new PaymentOptions()));
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) }, "test");
        return new WalletController(db, new WalletService(db), payments)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    private static async Task<int> SeedUser(TestAppDbContext db)
    {
        var province = new Province { Name = "Tehran" };
        db.Add(province);
        await db.SaveChangesAsync();
        var city = new City { Name = "Tehran", ProvinceId = province.Id };
        db.Add(city);
        await db.SaveChangesAsync();
        var user = Seed.User(db, "09120000077", city, province);
        db.Wallets.Add(new Wallet { UserId = user.Id, Balance = 0m, RowVersion = new byte[8], CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return user.Id;
    }

    [Fact]
    public async Task TopUp_persists_pending_row_before_gateway_call_and_stores_authority_on_success()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var userId = await SeedUser(db);
        var gateway = new InspectingGateway(db);

        var result = await Controller(db, userId, gateway).TopUp(new TopUpDto { Amount = 250_000m }, CancellationToken.None);

        var dto = Assert.IsType<TopUpResultDto>(result.Value);
        Assert.True(gateway.RowExistedDuringRequest, "WalletTopUp row must be saved before the gateway call");
        Assert.Equal(TopUpStatus.Pending, gateway.StatusDuringRequest);
        Assert.Null(gateway.AuthorityDuringRequest);

        await using var check = fixture.Create();
        var row = await check.WalletTopUps.SingleAsync(t => t.Id == dto.TopUpId);
        Assert.Equal(TopUpStatus.Pending, row.Status);
        Assert.Equal("AUTH-TOPUP", row.Authority);
        Assert.Equal("inspect", row.Gateway);
    }

    [Fact]
    public async Task TopUp_marks_row_failed_when_gateway_request_fails()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var userId = await SeedUser(db);
        var gateway = new InspectingGateway(db) { Succeed = false };

        var result = await Controller(db, userId, gateway).TopUp(new TopUpDto { Amount = 250_000m }, CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        Assert.True(gateway.RowExistedDuringRequest, "WalletTopUp row must be saved before the gateway call");
        Assert.Equal(TopUpStatus.Pending, gateway.StatusDuringRequest);

        await using var check = fixture.Create();
        var row = await check.WalletTopUps.SingleAsync();
        Assert.Equal(TopUpStatus.Failed, row.Status);
        Assert.Null(row.Authority);
    }
}

// رگرسیون M5: پذیرش هم‌تیمی و انصراف هم‌زمان نباید تیم را بعد از بازپرداخت Registered باقی بگذارد
public sealed class TournamentRegistrationConcurrencyTests
{
    [Fact]
    public async Task Concurrent_accept_and_withdraw_cannot_leave_team_registered_after_refund()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"padel-tournament-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={dbPath};Default Timeout=30").Options;
        try
        {
            int tournamentId, teamId, player1ProfileId, player2ProfileId;
            const decimal entryFee = 500_000m;
            await using (var setup = new TestAppDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                var club = Seed.Club(setup, DateTime.UtcNow.AddDays(3).Date);
                player1ProfileId = club.PlayerAProfileId;
                player2ProfileId = club.PlayerBProfileId;
                var player1User = await setup.PlayerProfiles.Where(p => p.Id == player1ProfileId).Select(p => p.UserId).FirstAsync();
                setup.Wallets.Add(new Wallet { UserId = player1User, Balance = 1_000_000m, CreatedAt = DateTime.UtcNow, RowVersion = new byte[] { 1 } });
                var tournament = new Tournament
                {
                    ClubId = club.ClubId, Title = "Concurrency Cup", Format = TournamentFormat.SingleElimination,
                    Status = TournamentStatus.RegistrationOpen, StartDate = DateTime.UtcNow.AddDays(4),
                    EndDate = DateTime.UtcNow.AddDays(5), RegistrationDeadline = DateTime.UtcNow.AddDays(2),
                    EntryFee = entryFee, MaxTeams = 8, MinTeams = 2, CreatedAt = DateTime.UtcNow
                };
                setup.Tournaments.Add(tournament);
                await setup.SaveChangesAsync();
                tournamentId = tournament.Id;

                var registration = new TournamentRegistrationService(setup,
                    new TournamentFinanceService(setup, new WalletService(setup)), TimeProvider.System);
                var registered = await registration.RegisterAsync(player1User, player1ProfileId, tournamentId,
                    new TeamRegisterDto { PartnerPlayerProfileId = player2ProfileId }, CancellationToken.None);
                Assert.True(registered.Ok);
                teamId = registered.Value;
            }

            await using var dbAccept = new TestAppDbContext(options);
            await using var dbWithdraw = new TestAppDbContext(options);
            var acceptService = new TournamentRegistrationService(dbAccept,
                new TournamentFinanceService(dbAccept, new WalletService(dbAccept)), TimeProvider.System);
            var withdrawService = new TournamentRegistrationService(dbWithdraw,
                new TournamentFinanceService(dbWithdraw, new WalletService(dbWithdraw)), TimeProvider.System);

            var acceptTask = Task.Run(() => acceptService.RespondAsync(player2ProfileId, tournamentId, teamId, true, CancellationToken.None));
            var withdrawTask = Task.Run(() => withdrawService.WithdrawAsync(player1ProfileId, tournamentId, teamId, CancellationToken.None));
            var results = await Task.WhenAll(acceptTask, withdrawTask);

            await using var check = new TestAppDbContext(options);
            var team = await check.TournamentTeams.AsNoTracking().SingleAsync(x => x.Id == teamId);
            var refundCount = await check.LedgerEntries.AsNoTracking()
                .CountAsync(l => l.IdempotencyKey == $"refund:tournament-team:{teamId}");

            Assert.Contains(results, r => r.Ok);
            Assert.False(team.Status == TournamentTeamStatus.Registered && (refundCount > 0 || team.EntryFeePaid < entryFee),
                "a team must never remain Registered after its entry fee was refunded");
            Assert.True(refundCount <= 1, "entry fee must be refunded at most once");
        }
        finally
        {
            try { File.Delete(dbPath); } catch { }
        }
    }
}
