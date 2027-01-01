using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PadelClub.Data;

// Factory فقط برای dotnet-ef در زمان طراحی؛ کانکشن‌استرینگ واقعی لازم نیست چون
// خروجی migrations script مستقل از دیتابیس تولید می‌شود
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=design-time;Database=design-time;Trusted_Connection=True;")
            .Options;
        return new AppDbContext(options);
    }
}
