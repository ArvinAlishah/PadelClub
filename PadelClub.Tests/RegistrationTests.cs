using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Dtos;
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
    private static AuthController Controller(TestAppDbContext db)
    {
        var tokens = new TokenService(Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Secret = "test-secret-key-that-is-long-enough-1234567890"
        }));
        return new AuthController(db, tokens, new PasswordService(), new MemoryCache(new MemoryCacheOptions()), new NoopFileManager())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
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
