using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SolitaireDesktop;

public sealed record BestRecord(long Ms, string Number, string Crc, int Suits, int Moves, int Overrides);
public sealed record GameEvent(string Id, string Mode, int Suits, string Number, string Crc, string Result, long EndedAt, long StartedAt, long Ms, int Moves, int Hints, int Undos, int Overrides);
public sealed record GameProgress(int Count, bool Started, string Result, int Suits, string Number, long Elapsed);
public sealed class GameStats { public int Wins { get; set; } public int Losses { get; set; } public BestRecord? FastWin { get; set; } public BestRecord? FastLoss { get; set; } }

public sealed class GameSession : IDisposable
{
    private const string FirstDeal = "30049075799529427238824045727080010904484541431109879625878480152858";
    private static readonly string[] Modes = ["klondike", "freecell", "spider"];
    private readonly Vault vault;
    private readonly Dictionary<string, Attempt> games = new();
    private readonly Dictionary<string, GameStats> stats = new();
    private readonly List<GameEvent> events = new(), pending = new();
    private readonly Stopwatch timer = new();
    private string mode = "klondike";
    private bool paused = true, migrated;
    private Attempt Current => games[mode];
    public Board State => Current.States[Current.Cursor];
    public string Result => Current.Result;
    public int Count => Current.Cursor;
    public bool CanUndo => Result == "playing" && Count > 0;
    public bool CanRedo => Result == "playing" && Count < Current.Actions.Count;
    public bool Assisted => mode == "klondike" && Current.Overrides > 0;
    public bool Persistent { get; private set; } = true;
    public long Elapsed => checked(Current.Elapsed + timer.ElapsedMilliseconds);
    public IReadOnlyList<GameEvent> Events => events.AsReadOnly();
    public IReadOnlyList<Board> RecentStates() => Current.States.Take(Count + 1).ToArray();
    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    internal static bool ValidSuits(string? mode, int suits) => mode switch { "klondike" or "freecell" => suits == 1, "spider" => suits is 1 or 2 or 4, _ => false };
    private static bool ValidMode(string? mode) => mode is "klondike" or "freecell" or "spider";

    public GameSession(string dbPath)
    {
        vault = new Vault(dbPath);
        foreach (var m in Modes) stats[m] = new GameStats();
        var (snapshot, history) = vault.Load();
        events.AddRange(history);
        if (snapshot is null)
        {
            if (history.Count != 0) throw new InvalidDataException("History exists without a snapshot.");
            migrated = true; games[mode] = Create(mode, 1, FirstDeal); FinishInitial(); Save();
        }
        else
        {
            LoadSnapshot(snapshot);
            if (!migrated) { Migrate(history); Save(); }
        }
    }
    private static Attempt Create(string mode, int suits, string? number)
    {
        if (!ValidSuits(mode, suits)) throw new InvalidDataException("Invalid game variant.");
        var board = Rules.Create(mode, suits, number);
        return new Attempt { Id = Guid.NewGuid().ToString(), Mode = mode, Suits = suits, Number = board.Number, States = [board] };
    }
    private void LoadSnapshot(string json)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("Invalid snapshot version.");
        mode = root.GetProperty("mode").GetString() ?? "";
        if (!ValidMode(mode)) throw new InvalidDataException("Invalid snapshot mode.");
        var savedGames = root.GetProperty("games"); var savedStats = root.GetProperty("stats");
        if (savedGames.ValueKind != JsonValueKind.Object || savedStats.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid snapshot data.");
        foreach (var m in Modes)
        {
            var st = savedStats.GetProperty(m);
            if (st.ValueKind != JsonValueKind.Object || !st.TryGetProperty("wins", out _) || !st.TryGetProperty("losses", out _) || !st.TryGetProperty("fastWin", out _) || !st.TryGetProperty("fastLoss", out _)) throw new InvalidDataException("Invalid statistics.");
            var value = JsonSerializer.Deserialize<GameStats>(st.GetRawText(), Vault.Json) ?? throw new InvalidDataException("Invalid statistics.");
            if (value.Wins < 0 || value.Losses < 0 || (value.Wins == 0 && value.FastWin != null) || (value.Losses == 0 && value.FastLoss != null)) throw new InvalidDataException("Invalid statistics.");
            ValidateBest(m, value.FastWin); ValidateBest(m, value.FastLoss); stats[m] = value;
            if (savedGames.TryGetProperty(m, out var game)) games[m] = Restore(m, game);
        }
        if (!games.ContainsKey(mode)) throw new InvalidDataException("Missing active game.");
        if (root.TryGetProperty("standardStatsMigrated", out var migration)) migrated = migration.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Invalid migration flag.") };
    }
    private static void ValidateBest(string mode, BestRecord? r)
    {
        if (r == null) return;
        if (r.Ms < 0 || r.Moves < 0 || r.Overrides < 0 || !ValidSuits(mode, r.Suits) || Rules.Create(mode, r.Suits, r.Number).Crc != r.Crc) throw new InvalidDataException("Invalid best record.");
    }
    private static Attempt Restore(string mode, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid saved game.");
        foreach (var name in new[] { "mode", "suits", "number", "actions", "cursor", "elapsed", "started", "result" }) if (!value.TryGetProperty(name, out _)) throw new InvalidDataException("Incomplete saved game.");
        var a = JsonSerializer.Deserialize<Attempt>(value.GetRawText(), Vault.Json) ?? throw new InvalidDataException("Invalid saved game.");
        if (a.Mode != mode || !ValidSuits(mode, a.Suits) || a.Number == null || a.Actions == null || a.Cursor < 0 || a.Cursor > a.Actions.Count || a.Elapsed < 0 || a.Hints < 0 || a.Undos < 0 || a.Overrides < 0 || a.StartedAt < 0 || (!a.Started && (a.Elapsed != 0 || a.Actions.Count != 0)) || (a.Result != "playing" && a.Result != "won" && a.Result != "lost")) throw new InvalidDataException("Invalid saved game fields.");
        if (string.IsNullOrEmpty(a.Id)) a.Id = Guid.NewGuid().ToString();
        if (!value.TryGetProperty("overrides", out _)) a.Overrides = a.Actions.Take(a.Cursor).Count(x => x.Type == "draw" && x.Count == 1);
        a.States = [Rules.Create(mode, a.Suits, a.Number)];
        foreach (var action in a.Actions)
        {
            if (action == null || Rules.Outcome(a.States[^1]) != "playing") throw new InvalidDataException("Invalid replay history.");
            a.States.Add(Rules.Apply(a.States[^1], action) ?? throw new InvalidDataException("Illegal replay action."));
        }
        var state = a.States[a.Cursor];
        // Older Windows versions could record a loss with fewer than ten cards
        // on the table. Under those rules the stock was permanently unreachable.
        // Recheck that loss without the stock, leaving the actual replay intact.
        if (a.Result == "lost" && Rules.CanDealSpider(state) && state.Tableau.Any(p => p.Count == 0))
        {
            state = state.Copy();
            state.Stock.Clear();
        }
        if (a.ProvenBlocked)
        {
            if (a.Result != "lost" || (mode == "klondike" && a.Overrides > 0) || Rules.Inspect(state).Status != "blocked") throw new InvalidDataException("Unverified blocked game.");
        }
        else if (Rules.Outcome(state) != a.Result) throw new InvalidDataException("Replay result mismatch.");
        if (a.Result != "playing" && a.Cursor != a.Actions.Count) throw new InvalidDataException("Terminal game has redo history.");
        return a;
    }
    private void Migrate(List<GameEvent> history)
    {
        var s = stats["klondike"];
        var completed = history.Where(e => e.Mode == "klondike" && (e.Result == "won" || e.Result == "lost")).ToList();
        int wins = completed.Count(e => e.Result == "won" && e.Overrides > 0), losses = completed.Count(e => e.Result == "lost" && e.Overrides > 0);
        if (wins > s.Wins || losses > s.Losses) throw new InvalidDataException("History conflicts with statistics.");
        s.Wins -= wins; s.Losses -= losses;
        if (s.FastWin?.Overrides > 0) s.FastWin = Best(completed, "won");
        if (s.FastLoss?.Overrides > 0) s.FastLoss = Best(completed, "lost");
        migrated = true;
    }
    private static BestRecord? Best(IEnumerable<GameEvent> events, string result)
    {
        var e = events.Where(e => e.Result == result && e.Overrides == 0).OrderBy(e => e.Ms).FirstOrDefault();
        return e == null ? null : new BestRecord(e.Ms, e.Number, e.Crc, e.Suits, e.Moves, 0);
    }
    public GameStats Stats(string m) { if (!ValidMode(m)) return new(); var s = stats[m]; return new() { Wins = s.Wins, Losses = s.Losses, FastWin = s.FastWin, FastLoss = s.FastLoss }; }
    public GameProgress? Progress(string m) => games.TryGetValue(m, out var a) ? new(a.Cursor, a.Started, a.Result, a.Suits, a.Number, m == mode ? Elapsed : a.Elapsed) : null;
    private void StopClock() { if (timer.IsRunning) { timer.Stop(); Current.Elapsed = Elapsed; timer.Reset(); } }
    private void StartClock() { if (!paused && Current.Started && Result == "playing") timer.Start(); }
    private void Log(string result)
    {
        var a = Current; long now = Now();
        var e = new GameEvent(a.Id, mode, a.Suits, a.Number, State.Crc, result, now, a.StartedAt ?? now, a.Elapsed, Count, a.Hints, a.Undos, a.Overrides);
        events.Add(e); pending.Add(e);
    }
    private void Finish(string result)
    {
        StopClock(); Current.Result = result;
        if (!Assisted)
        {
            var s = stats[mode]; var record = new BestRecord(Current.Elapsed, State.Number, State.Crc, State.Suits, Count, Current.Overrides);
            if (result == "won") { s.Wins++; if (s.FastWin == null || record.Ms < s.FastWin.Ms) s.FastWin = record; }
            else { s.Losses++; if (s.FastLoss == null || record.Ms < s.FastLoss.Ms) s.FastLoss = record; }
        }
        Log(result);
    }
    private void FinishInitial() { var outcome = Rules.Outcome(State); if (outcome is "won" or "lost") Finish(outcome); else if (outcome != "playing") throw new InvalidDataException("Invalid outcome."); }
    public bool Play(Move action)
    {
        if (Result != "playing") return false;
        var next = Rules.Apply(State, action); if (next == null) return false;
        var a = Current; a.Actions.RemoveRange(Count, a.Actions.Count - Count); a.States.RemoveRange(Count + 1, a.States.Count - Count - 1);
        a.Actions.Add(action); a.States.Add(next); a.Cursor++;
        if (!a.Started) { a.Started = true; a.StartedAt = Now(); }
        if (action.Type == "draw" && action.Count == 1) a.Overrides++;
        StartClock(); FinishInitial(); Save(); return true;
    }
    public bool Undo() { if (!CanUndo) return false; Current.Cursor--; Current.Undos++; Save(); return true; }
    public bool Redo() { if (!CanRedo) return false; Current.Cursor++; FinishInitial(); Save(); return true; }
    public bool SwitchMode(string m)
    {
        if (!ValidMode(m)) return false; if (m == mode) return true;
        StopClock(); mode = m; if (!games.ContainsKey(m)) { games[m] = Create(m, 1, null); FinishInitial(); }
        StartClock(); Save(); return true;
    }
    public bool NewDeal(int suits = 1, string? number = null)
    {
        if (!ValidSuits(mode, suits)) return false;
        Attempt a; try { a = Create(mode, suits, number); } catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException) { return false; }
        StopClock(); if (Current.Started && Result == "playing") Log("abandoned"); games[mode] = a; FinishInitial(); StartClock(); Save(); return true;
    }
    public bool Restart() => NewDeal(State.Suits, State.Number);
    public void HintUsed() { Current.Hints++; Save(); }
    public bool RecordDeadEnd()
    {
        if (Result != "playing" || Assisted || Rules.Inspect(State).Status != "blocked") return false;
        Current.Actions.RemoveRange(Count, Current.Actions.Count - Count); Current.States.RemoveRange(Count + 1, Current.States.Count - Count - 1);
        Current.ProvenBlocked = true; Finish("lost"); Save(); return true;
    }
    public void Pause() { StopClock(); paused = true; Save(); }
    public void Resume() { paused = false; StartClock(); }
    public void Save()
    {
        if (!Persistent) return;
        var data = new { version = 1, mode, games, stats, standardStatsMigrated = migrated };
        // Snapshot the active elapsed time without stopping the monotonic timer.
        long stored = Current.Elapsed; Current.Elapsed = Elapsed;
        try { vault.Commit(JsonSerializer.Serialize(data, Vault.Json), pending); pending.Clear(); }
        catch { Persistent = false; throw; }
        finally { Current.Elapsed = stored; }
    }
    public void Dispose() { Pause(); }
    private sealed class Attempt
    {
        public string Id { get; set; } = ""; public string Mode { get; set; } = ""; public int Suits { get; set; }
        public string Number { get; set; } = ""; public List<Move> Actions { get; set; } = []; public int Cursor { get; set; }
        public long Elapsed { get; set; } public bool Started { get; set; } public long? StartedAt { get; set; }
        public int Hints { get; set; } public int Undos { get; set; } public int Overrides { get; set; }
        public bool ProvenBlocked { get; set; } public string Result { get; set; } = "playing";
        [JsonIgnore] public List<Board> States { get; set; } = [];
    }
}
