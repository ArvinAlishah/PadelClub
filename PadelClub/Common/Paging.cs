namespace PadelClub.Common;

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public static class Paging
{
    public static (int Page, int Size) Normalize(int page, int size, int defaultSize = 20, int maxSize = 100)
        => (page < 1 ? 1 : page, size < 1 ? defaultSize : size > maxSize ? maxSize : size);

    public static int Clamp(int count, int min = 1, int max = 30, int fallback = 10)
        => count < min ? fallback : count > max ? max : count;
}
