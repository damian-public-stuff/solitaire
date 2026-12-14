using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SolitaireDesktop;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.AutoDispatch)]
public sealed class Vault
{
    private readonly string connectionString;

    internal Vault(string path)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS snapshot (id INTEGER PRIMARY KEY CHECK (id = 1), json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS results (
                sequence INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE,
                mode TEXT NOT NULL, suits INTEGER NOT NULL, number TEXT NOT NULL, crc TEXT NOT NULL,
                result TEXT NOT NULL, endedAt INTEGER NOT NULL, startedAt INTEGER NOT NULL,
                ms INTEGER NOT NULL, moves INTEGER NOT NULL, hints INTEGER NOT NULL,
                undos INTEGER NOT NULL, overrides INTEGER NOT NULL, payload TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    public string Load()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var snapshot = connection.CreateCommand();
        snapshot.Transaction = transaction;
        snapshot.CommandText = "SELECT json FROM snapshot WHERE id = 1";
        var saved = snapshot.ExecuteScalar() as string;
        using var results = connection.CreateCommand();
        results.Transaction = transaction;
        results.CommandText = "SELECT payload FROM results ORDER BY sequence";
        var events = new List<JsonElement>();
        using (var reader = results.ExecuteReader())
        {
            while (reader.Read())
            {
                using var document = JsonDocument.Parse(reader.GetString(0));
                events.Add(document.RootElement.Clone());
            }
        }
        transaction.Commit();
        return JsonSerializer.Serialize(new { snapshot = saved, events });
    }

    public bool Commit(string snapshotJsonString, string eventsArrayJsonString)
    {
        ArgumentNullException.ThrowIfNull(snapshotJsonString);
        ArgumentNullException.ThrowIfNull(eventsArrayJsonString);
        using var snapshotDocument = JsonDocument.Parse(snapshotJsonString);
        ValidateSnapshot(snapshotDocument.RootElement);
        using var eventsDocument = JsonDocument.Parse(eventsArrayJsonString);
        if (eventsDocument.RootElement.ValueKind != JsonValueKind.Array) throw new ArgumentException("Events must be an array.");
        var events = eventsDocument.RootElement.EnumerateArray().Select(ReadEvent).ToList();

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var item in events)
        {
            string payload = JsonSerializer.Serialize(item);
            using var check = connection.CreateCommand();
            check.Transaction = transaction;
            check.CommandText = "SELECT payload FROM results WHERE id = $id";
            check.Parameters.AddWithValue("$id", item.id);
            var existing = check.ExecuteScalar() as string;
            if (existing != null)
            {
                if (existing != payload) throw new InvalidOperationException("An event ID already exists with different data.");
                continue;
            }
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO results (id, mode, suits, number, crc, result, endedAt, startedAt, ms, moves, hints, undos, overrides, payload)
                VALUES ($id, $mode, $suits, $number, $crc, $result, $endedAt, $startedAt, $ms, $moves, $hints, $undos, $overrides, $payload)
                """;
            insert.Parameters.AddWithValue("$id", item.id);
            insert.Parameters.AddWithValue("$mode", item.mode);
            insert.Parameters.AddWithValue("$suits", item.suits);
            insert.Parameters.AddWithValue("$number", item.number);
            insert.Parameters.AddWithValue("$crc", item.crc);
            insert.Parameters.AddWithValue("$result", item.result);
            insert.Parameters.AddWithValue("$endedAt", item.endedAt);
            insert.Parameters.AddWithValue("$startedAt", item.startedAt);
            insert.Parameters.AddWithValue("$ms", item.ms);
            insert.Parameters.AddWithValue("$moves", item.moves);
            insert.Parameters.AddWithValue("$hints", item.hints);
            insert.Parameters.AddWithValue("$undos", item.undos);
            insert.Parameters.AddWithValue("$overrides", item.overrides);
            insert.Parameters.AddWithValue("$payload", payload);
            insert.ExecuteNonQuery();
        }
        using var save = connection.CreateCommand();
        save.Transaction = transaction;
        save.CommandText = "INSERT INTO snapshot (id, json) VALUES (1, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
        save.Parameters.AddWithValue("$json", snapshotJsonString);
        save.ExecuteNonQuery();
        transaction.Commit();
        return true;
    }

    private static Event ReadEvent(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new ArgumentException("An event must be an object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name)) throw new ArgumentException("Duplicate event property.");
            switch (property.Name)
            {
                case "id": case "mode": case "suits": case "number": case "crc": case "result":
                case "endedAt": case "startedAt": case "ms": case "moves": case "hints": case "undos": case "overrides": break;
                default: throw new ArgumentException("Unknown event property.");
            }
        }
        if (names.Count != 13) throw new ArgumentException("An event is missing a property.");
        string String(string name) => element.GetProperty(name).GetString() ?? throw new ArgumentException("Invalid event string.");
        long Long(string name)
        {
            var value = element.GetProperty(name).GetInt64();
            if (value < 0) throw new ArgumentException("Negative event number.");
            return value;
        }
        int Int(string name) => checked((int)Long(name));
        var item = new Event(String("id"), String("mode"), Int("suits"), String("number"), String("crc"), String("result"),
            Long("endedAt"), Long("startedAt"), Long("ms"), Int("moves"), Int("hints"), Int("undos"), Int("overrides"));
        if (string.IsNullOrWhiteSpace(item.id)) throw new ArgumentException("Invalid event ID.");
        switch (item.mode) { case "klondike": case "freecell": case "spider": break; default: throw new ArgumentException("Invalid mode."); }
        switch (item.suits) { case 1: case 2: case 4: break; default: throw new ArgumentException("Invalid suits."); }
        if (item.mode != "spider" && item.suits != 1) throw new ArgumentException("Invalid suits for mode.");
        switch (item.result) { case "won": case "lost": case "abandoned": break; default: throw new ArgumentException("Invalid result."); }
        if (!Regex.IsMatch(item.number, "^[1-9][0-9]*$", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(item.crc, "^[0-9A-F]{8}$", RegexOptions.CultureInvariant)) throw new ArgumentException("Invalid deal identity.");
        return item;
    }

    private static void ValidateSnapshot(JsonElement snapshot)
    {
        if (snapshot.ValueKind != JsonValueKind.Object ||
            !snapshot.TryGetProperty("version", out var version) || !version.TryGetInt32(out var number) || number != 1 ||
            !snapshot.TryGetProperty("mode", out var mode) || mode.ValueKind != JsonValueKind.String ||
            !snapshot.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Object ||
            !snapshot.TryGetProperty("stats", out var stats) || stats.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Invalid snapshot shape.");
        switch (mode.GetString())
        {
            case "klondike": case "freecell": case "spider": break;
            default: throw new ArgumentException("Invalid snapshot mode.");
        }
        if (!games.TryGetProperty(mode.GetString()!, out var active) || active.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Snapshot is missing its active game.");
        foreach (var name in new[] { "klondike", "freecell", "spider" })
        {
            if (!stats.TryGetProperty(name, out var entry) || entry.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Snapshot is missing statistics.");
            if (games.TryGetProperty(name, out var game) && game.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Invalid snapshot game.");
        }
    }

    private sealed record Event(string id, string mode, int suits, string number, string crc, string result,
        long endedAt, long startedAt, long ms, int moves, int hints, int undos, int overrides);
}
