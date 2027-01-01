namespace PadelClub.Services;

public sealed record BracketSlot(int Round, int Position, int? Team1Id, int? Team2Id,
    int? NextRound, int? NextPosition, int? NextSlot, bool IsBye);

public sealed record RoundRobinPairing(int Round, int Position, int Team1Id, int Team2Id);

// تولید جدول مسابقات. کلاس خالص است: نه دیتابیس دارد نه HTTP، پس قابل تست و قابل استفاده در هر UI
public static class BracketGenerator
{
    // teamIds باید به ترتیب Seed باشد (اول = قوی‌ترین). ظرفیت جدول به توان ۲ رُند می‌شود و تیم‌های اول Bye می‌گیرند
    public static List<BracketSlot> SingleElimination(IReadOnlyList<int> teamIds)
    {
        var n = teamIds.Count;
        if (n < 2) throw new ArgumentException("حداقل دو تیم لازم است");

        var size = 2;
        while (size < n) size *= 2;
        var rounds = (int)Math.Log2(size);
        var order = SeedOrder(size);

        var slots = new List<BracketSlot>();
        for (var round = 1; round <= rounds; round++)
        {
            var matchesInRound = size >> round;
            for (var pos = 0; pos < matchesInRound; pos++)
            {
                int? team1 = null, team2 = null;
                var bye = false;
                if (round == 1)
                {
                    var seed1 = order[2 * pos];
                    var seed2 = order[2 * pos + 1];
                    team1 = seed1 <= n ? teamIds[seed1 - 1] : null;
                    team2 = seed2 <= n ? teamIds[seed2 - 1] : null;
                    bye = team1 is null || team2 is null;
                }

                var hasNext = round < rounds;
                slots.Add(new BracketSlot(round, pos, team1, team2,
                    hasNext ? round + 1 : (int?)null,
                    hasNext ? pos / 2 : (int?)null,
                    hasNext ? (pos % 2 == 0 ? 1 : 2) : (int?)null,
                    bye));
            }
        }
        return slots;
    }

    // ترتیب استاندارد Seed در جدول: ۱ با آخرین، ۲ با ماقبل آخر و ...
    private static List<int> SeedOrder(int size)
    {
        var order = new List<int> { 1 };
        while (order.Count < size)
        {
            var next = order.Count * 2;
            order = order.SelectMany(s => new[] { s, next + 1 - s }).ToList();
        }
        return order;
    }

    // لیگ همه با همه (روش دایره‌ای)
    public static List<RoundRobinPairing> RoundRobin(IReadOnlyList<int> teamIds)
    {
        var teams = teamIds.Select(t => (int?)t).ToList();
        if (teams.Count % 2 == 1) teams.Add(null);

        var n = teams.Count;
        var result = new List<RoundRobinPairing>();
        for (var round = 0; round < n - 1; round++)
        {
            var position = 0;
            for (var i = 0; i < n / 2; i++)
            {
                var a = teams[i];
                var b = teams[n - 1 - i];
                if (a is not null && b is not null) result.Add(new RoundRobinPairing(round + 1, position++, a.Value, b.Value));
            }

            // همه به جز نفر اول یک خانه می‌چرخند
            var last = teams[n - 1];
            teams.RemoveAt(n - 1);
            teams.Insert(1, last);
        }
        return result;
    }
}
