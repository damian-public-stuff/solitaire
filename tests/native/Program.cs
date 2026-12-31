using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using SolitaireDesktop;

if (args.Length != 1) throw new ArgumentException("Supply generated fixture path.");
var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
var root = JsonNode.Parse(File.ReadAllText(args[0]))!;
int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
string BoardJson(Board b) => JsonSerializer.Serialize(b, json);
string ActionKey(Move m) => $"{m.Type}|{m.From ?? ""}|{m.To ?? ""}|{m.Count}";
Move ReadMove(JsonNode n) => new((string)n["type"]!, (string?)n["from"], (string?)n["to"], (int?)n["count"] ?? 0);
foreach (var fixture in root["cases"]!.AsArray())
{
    var mode = (string)fixture!["mode"]!; int suits = (int)fixture["suits"]!; var number = (string)fixture["number"]!;
    var board = Rules.Create(mode, suits, number);
    foreach (var step in fixture["steps"]!.AsArray())
    {
        Check(JsonNode.DeepEquals(JsonNode.Parse(BoardJson(board)), step!["board"]), $"Board mismatch: {mode}/{suits}/{number}");
        var expected = step["moves"]!.AsArray().Select(x => ActionKey(ReadMove(x!))).Order().ToArray();
        var actual = Rules.Moves(board).Select(ActionKey).Order().ToArray();
        Check(expected.SequenceEqual(actual), $"Moves mismatch: {mode}/{suits}/{number}");
        if (step["action"] is { } action) board = Rules.Apply(board, ReadMove(action)) ?? throw new Exception("Legal action rejected");
    }
}
Check(Rules.Apply(Rules.Create("klondike", 1, "1"), new Move("unknown")) is null, "Unknown action accepted");

// Native Spider permits a row with gaps only if filling ten columns is impossible.
var deal = new Move("deal");
void CheckDeal(Board board, bool allowed, string label)
{
    string before = BoardJson(board);
    var next = Rules.Apply(board, deal);
    Check((next != null) == allowed, $"Deal dispatch: {label}");
    Check(Rules.Moves(board).Count(m => m == deal) == (allowed ? 1 : 0), $"Deal enumeration: {label}");
    Check(BoardJson(board) == before, $"Source changed: {label}");
    if (next == null) return;
    Check(next.Stock.SequenceEqual(board.Stock.SkipLast(10)), $"Wrong packet: {label}");
    for (int i = 0; i < 10; i++)
        Check(next.Tableau[i].SequenceEqual(board.Tableau[i].Append(board.Stock[^(i + 1)] with { Up = true })), $"Bad column {i}: {label}");
}
foreach (int suits in new[] { 1, 2, 4 })
{
    foreach (int runs in new[] { 5, 6, 7 })
    {
        var board = Rules.Create("spider", suits, "1");
        var cards = board.Tableau.SelectMany(p => p).Concat(board.Stock).ToArray();
        foreach (var pile in board.Tableau) pile.Clear();
        for (int r = 0; r < runs; r++)
            board.Completed.Add(cards.Skip(13 * r).Take(13).Reverse().Select(c => c with { Up = true }).ToList());
        int left = 3 * (8 - runs);
        board.Stock = cards.Skip(13 * runs + left).ToList();
        for (int i = 0; i < left; i++)
            board.Tableau[i].Add(cards[13 * runs + i] with { Up = true });
        CheckDeal(board, true, $"{suits} suits, {left} cards");
        Check(Rules.Outcome(board) == "playing" && Rules.Inspect(board) == ("open", deal), "A deal should prevent a dead end");
        if (left == 3)
        {
            // Three nonconsecutive singletons leave dealing as the only progress.
            (board.Tableau[1][0], board.Stock[1]) = (board.Stock[1] with { Up = true }, board.Tableau[1][0] with { Up = false });
            Check(Rules.Outcome(board) == "playing" && Rules.Inspect(board) == ("open", deal), "False automatic Spider loss");
        }
    }
}
var boundary = Rules.Create("spider", 1, "1");
foreach (var pile in boundary.Tableau) pile.RemoveRange(0, pile.Count - 1);
CheckDeal(boundary, true, "ten occupied columns");
boundary.Tableau[0].Insert(0, boundary.Tableau[9][0] with { Up = false });
boundary.Tableau[9].Clear();
CheckDeal(boundary, false, "ten cards including a hidden card and a gap");
boundary.Tableau[0].RemoveAt(0);
CheckDeal(boundary, true, "nine cards");
var wrongWidth = boundary.Copy();
wrongWidth.Tableau = wrongWidth.Tableau[..9];
CheckDeal(wrongWidth, false, "missing column");
foreach (int count in new[] { 0, 9, 11 })
{
    var shortStock = boundary.Copy();
    shortStock.Stock = shortStock.Stock.Take(count).ToList();
    CheckDeal(shortStock, false, $"stock of {count}");
}
CheckDeal(Rules.Create("klondike", 1, "1"), false, "Klondike");
CheckDeal(Rules.Create("freecell", 1, "1"), false, "FreeCell");
var directory = Path.Combine(Path.GetTempPath(), "solitaire-native-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var dbPath = Path.Combine(directory, "synthetic.sqlite");
    var vault = new Vault(dbPath);
    var snapshot = root["snapshot"]!.ToJsonString();
    vault.Commit(snapshot, []);
    using (var session = new GameSession(dbPath))
    {
        Check(JsonNode.DeepEquals(JsonNode.Parse(BoardJson(session.State)), root["snapshotBoard"]), "Legacy snapshot board mismatch");
        Check(session.CanRedo && session.Redo() && session.Undo(), "Legacy snapshot redo/undo failed");
    }
    var b = Rules.Create("klondike", 1, "1");
    var e = new GameEvent("synthetic", "klondike", 1, b.Number, b.Crc, "won", 2, 1, 1, 1, 0, 0, 0);
    vault.Commit(snapshot, [e]); vault.Commit(snapshot, [e]);
    Check(vault.Load().Events.Count == 1, "Duplicate result persisted twice");
    bool rejected = false;
    try { vault.Commit(snapshot, [e with { Ms = 2 }]); } catch (InvalidDataException) { rejected = true; }
    Check(rejected && vault.Load().Events.Count == 1, "Conflicting duplicate was not rejected");
    string saved = Path.Combine(directory, "played.sqlite");
    int played = 0;
    foreach (var end in root["endings"]!.AsArray())
    {
        string mode = (string)end!["mode"]!, number = (string)end["number"]!;
        using (var hand = new GameSession(saved))
        {
            Check(hand.SwitchMode(mode) && hand.NewDeal(1, number), "Unable to start test hand");
            foreach (var step in end["steps"]!.AsArray())
            {
                Check(Rules.Key(hand.State) == (string)step!["key"]!, "Position key does not match the web version");
                Check(hand.Result == (string)step["outcome"]!, "Intermediate game result differs");
                Check(hand.Play(ReadMove(step["action"]!)), "Expected move failed");
            }
            Check(hand.Result == (string)end["expect"]!, "Wrong terminal outcome");
            Check(JsonNode.DeepEquals(JsonNode.Parse(BoardJson(hand.State)), end["board"]), "Final board does not match");
            Check(!hand.Undo() && !hand.Redo(), "A completed deal was reopened");
            Check(hand.Events.Count == ++played, "Double-counted or missing result");
        }
        using var resumed = new GameSession(saved);
        Check(resumed.Events.Count == played && resumed.Result == (string)end["expect"]!, "Result changed after reopening");
        var trends = Trends.Summarize(resumed.Events, mode);
        Check(trends.Wins == resumed.Stats(mode).Wins && trends.Losses == resumed.Stats(mode).Losses, "Trends disagree with lifetime results");
    }
    var broken = new Vault(Path.Combine(directory,"future.sqlite"));
    var future = root["snapshot"]!.DeepClone();
    future["version"] = 99;
    broken.Commit(future.ToJsonString(), []);
    bool unreadable = false;
    try { using var invalid = new GameSession(Path.Combine(directory,"future.sqlite")); }
    catch (InvalidDataException) { unreadable = true; }
    Check(unreadable && broken.Load().Snapshot == future.ToJsonString(), "Unknown save format was lost");
}
finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
Console.WriteLine($"Passed {checks} differential and persistence checks.");
