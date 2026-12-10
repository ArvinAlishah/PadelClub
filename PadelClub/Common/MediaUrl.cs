using System.Text.RegularExpressions;

namespace PadelClub.Common;

// فقط عکس‌هایی که خودِ سیستم آپلود کرده پذیرفته می‌شوند؛
// لینک بیرونی (ردیابی، جعل محتوا، javascript:) هرگز ذخیره نمی‌شود
public static partial class MediaUrl
{
    [GeneratedRegex(@"^/uploads/(Profiles|Clubs|Courts|Listings|Products)/[0-9a-f]{32}\.webp$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnUploadPattern();

    public static bool IsOwnUpload(string? url) => url is { Length: <= 200 } && OwnUploadPattern().IsMatch(url);

    // خالی مجاز است؛ مقدار قبلیِ همان رکورد هم مجاز است (داده‌ی قدیمی بدون خطا ذخیره می‌ماند)
    public static bool IsValid(string? url, IEnumerable<string?>? existing = null)
        => string.IsNullOrWhiteSpace(url) || IsOwnUpload(url) || (existing?.Contains(url) ?? false);

    public static bool AreValid(IEnumerable<string>? urls, IEnumerable<string?>? existing = null)
        => urls is null || urls.All(u => IsValid(u, existing));
}
