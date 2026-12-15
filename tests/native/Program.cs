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
}
finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
Console.WriteLine($"Passed {checks} differential and persistence checks.");
