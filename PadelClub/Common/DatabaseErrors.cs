using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace PadelClub.Common;

// خطاهای ایندکس یکتای SQL Server با شماره و نام ایندکس شناسایی می‌شوند؛
// هر DbUpdateException به‌صورت «تکراری» تفسیر نمی‌شود.
public static class DatabaseErrors
{
    public const string UserMobileIndex = "IX_Users_Mobile";

    private const int DuplicateKeyInIndex = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static bool IsDuplicateMobile(DbUpdateException ex)
        => ex.InnerException is SqlException sql
           && IsDuplicateKey(sql.Number, sql.Message, UserMobileIndex);

    public static bool IsDuplicateKey(int number, string? message, string indexOrConstraint)
        => (number == DuplicateKeyInIndex || number == UniqueConstraintViolation)
           && message is not null
           && message.Contains(indexOrConstraint, StringComparison.OrdinalIgnoreCase);
}
