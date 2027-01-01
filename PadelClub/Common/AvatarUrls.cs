namespace PadelClub.Common;

public static class AvatarUrls
{
    public static string? Versioned(string? avatarUrl, DateTimeOffset? updatedAt)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl)) return null;
        var url = avatarUrl.Trim();
        if (updatedAt is null) return url;
        var separator = url.Contains('?') ? "&" : "?";
        return $"{url}{separator}v={updatedAt.Value.ToUnixTimeMilliseconds()}";
    }

    public static string? StripVersion(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var trimmed = url.Trim();
        var query = trimmed.IndexOf('?');
        return query >= 0 ? trimmed[..query] : trimmed;
    }
}
