namespace SolitaireDesktop;

public sealed class DayScore
{
    public DateTime Date { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }
}

public sealed class Summary
{
    public int Wins { get; set; }
    public int Losses { get; set; }
    public int Abandoned { get; set; }
    public int Hints { get; set; }
    public int Undos { get; set; }
    public int Overrides { get; set; }
    public int WinStreak { get; set; }
    public int LossStreak { get; set; }
    public int BestWinStreak { get; set; }
    public int BestLossStreak { get; set; }
    public double? AvgWinMs { get; set; }
    public double? AvgMoves { get; set; }
    public GameEvent? FastWin { get; set; }
    public GameEvent? FastLoss { get; set; }
    public List<GameEvent> Rows { get; } = new();
    public List<DayScore> Daily { get; } = new();
}

public static class Trends
{
    private const long MaxSafeInteger = 9007199254740991;

    public static Summary Summarize(IReadOnlyList<GameEvent> events, string mode, string variant = "all", int days = 0, DateTimeOffset? now = null)
    {
        var summary = new Summary();
        if (!ValidVariant(mode, variant) || (days != 0 && days != 7 && days != 30) || events is null)
            return summary;
        var instant = now ?? DateTimeOffset.Now;
        long nowMs = instant.ToUnixTimeMilliseconds();
        if (nowMs < 0 || nowMs > MaxSafeInteger) return summary;
        DateTime today = instant.LocalDateTime.Date;
        DateTime start = today.AddDays(days == 0 ? 0 : 1 - days);
        for (int i = 0; i < days; i++)
            summary.Daily.Add(new DayScore { Date = start.AddDays(i) });

        var byId = new Dictionary<string, GameEvent>(StringComparer.Ordinal);
        var conflicts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in events)
        {
            if (e?.Id is null) continue;
            if (byId.TryGetValue(e.Id, out var previous))
            {
                if (!SameEvent(previous, e)) conflicts.Add(e.Id);
            }
            else byId.Add(e.Id, e);
        }

        double winMs = 0, moves = 0;
        int completed = 0, winRun = 0, lossRun = 0;
        foreach (var e in byId.Values)
        {
            if (conflicts.Contains(e.Id) || !ValidEvent(e, nowMs) || e.Mode != mode) continue;
            DateTime date = DateTimeOffset.FromUnixTimeMilliseconds(e.EndedAt).LocalDateTime.Date;
            if (days != 0 && date < start) continue;
            if (mode == "klondike" && ((variant == "standard" && e.Overrides != 0) || (variant == "override" && e.Overrides == 0))) continue;
            if (mode == "spider" && variant != "all" && e.Suits.ToString(System.Globalization.CultureInfo.InvariantCulture) != variant) continue;
            summary.Rows.Add(e);
            if (e.Result == "abandoned") { summary.Abandoned++; winRun = 0; lossRun = 0; continue; }
            completed++; moves += e.Moves;
            summary.Hints += e.Hints; summary.Undos += e.Undos; summary.Overrides += e.Overrides;
            int dayIndex = (date - start).Days;
            DayScore? daily = dayIndex >= 0 && dayIndex < summary.Daily.Count ? summary.Daily[dayIndex] : null;
            if (e.Result == "won")
            {
                summary.Wins++; winMs += e.Ms; winRun++; lossRun = 0;
                summary.BestWinStreak = Math.Max(summary.BestWinStreak, winRun);
                if (summary.FastWin is null || e.Ms < summary.FastWin.Ms) summary.FastWin = e;
                if (daily is not null) daily.Wins++;
            }
            else
            {
                summary.Losses++; lossRun++; winRun = 0;
                summary.BestLossStreak = Math.Max(summary.BestLossStreak, lossRun);
                if (summary.FastLoss is null || e.Ms < summary.FastLoss.Ms) summary.FastLoss = e;
                if (daily is not null) daily.Losses++;
            }
        }
        summary.WinStreak = winRun; summary.LossStreak = lossRun;
        summary.AvgWinMs = summary.Wins == 0 ? null : winMs / summary.Wins;
        summary.AvgMoves = completed == 0 ? null : moves / completed;
        summary.Rows.Reverse();
        return summary;
    }

    private static bool ValidVariant(string mode, string variant) => mode switch
    {
        "klondike" => variant is "all" or "standard" or "override",
        "freecell" => variant == "all",
        "spider" => variant is "all" or "1" or "2" or "4",
        _ => false
    };

    private static bool ValidEvent(GameEvent e, long now)
    {
        if (e.Id is null || e.Id.Length is < 1 or > 128 || !e.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) return false;
        if (e.Number is null || e.Number.Length is < 1 or > 200 || e.Number[0] is < '1' or > '9' || !e.Number.All(char.IsAsciiDigit)) return false;
        if (e.Crc is null || e.Crc.Length != 8 || !e.Crc.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F')) return false;
        bool suitsValid = e.Mode switch { "spider" => e.Suits is 1 or 2 or 4, "klondike" or "freecell" => e.Suits == 1, _ => false };
        if (!suitsValid || e.Result is not ("won" or "lost" or "abandoned")) return false;
        if (e.EndedAt < 0 || e.EndedAt > now || e.EndedAt > 253402300799999 || e.StartedAt < 0 || e.StartedAt > e.EndedAt || e.Ms < 0 || e.Ms > MaxSafeInteger) return false;
        return e.Moves >= 0 && e.Hints >= 0 && e.Undos >= 0 && e.Overrides >= 0;
    }

    private static bool SameEvent(GameEvent a, GameEvent b) =>
        a.Id == b.Id && a.Mode == b.Mode && a.Suits == b.Suits && a.Number == b.Number && a.Crc == b.Crc && a.Result == b.Result &&
        a.EndedAt == b.EndedAt && a.StartedAt == b.StartedAt && a.Ms == b.Ms && a.Moves == b.Moves && a.Hints == b.Hints && a.Undos == b.Undos && a.Overrides == b.Overrides;
}
