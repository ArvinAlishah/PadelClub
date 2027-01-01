namespace PadelClub.Common;

// ترتیب الفبای فارسی: ا ب پ ت ث ج چ ح خ د ذ ر ز ژ س ش ص ض ط ظ ع غ ف ق ک گ ل م ن و ه ی
public sealed class PersianTextComparer : IComparer<string?>
{
    public static readonly PersianTextComparer Instance = new();
    private const string Alphabet = "اآبپتثجچحخدذرزژسشصضطظعغفقکگلمنوهی";

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        var a = Normalize(x);
        var b = Normalize(y);
        var len = Math.Min(a.Length, b.Length);
        for (var i = 0; i < len; i++)
        {
            var ai = Rank(a[i]);
            var bi = Rank(b[i]);
            if (ai != bi) return ai.CompareTo(bi);
        }
        return a.Length.CompareTo(b.Length);
    }

    private static string Normalize(string value)
        => value.Trim().Replace('ي', 'ی').Replace('ك', 'ک').Replace('ة', 'ه').ToLowerInvariant();

    private static int Rank(char c)
    {
        var idx = Alphabet.IndexOf(c);
        if (idx >= 0) return idx;
        if (char.IsDigit(c)) return 100 + (c - '0');
        if (c >= 'a' && c <= 'z') return 50 + (c - 'a');
        return 1000 + c;
    }
}
