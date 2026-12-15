using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SolitaireDesktop;

internal sealed class Vault
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = false };
    private readonly string connectionString;
    internal Vault(string path)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS snapshot (id INTEGER PRIMARY KEY CHECK (id = 1), json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS results (sequence INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE,
              mode TEXT NOT NULL, suits INTEGER NOT NULL, number TEXT NOT NULL, crc TEXT NOT NULL,
              result TEXT NOT NULL, endedAt INTEGER NOT NULL, startedAt INTEGER NOT NULL, ms INTEGER NOT NULL,
              moves INTEGER NOT NULL, hints INTEGER NOT NULL, undos INTEGER NOT NULL, overrides INTEGER NOT NULL, payload TEXT NOT NULL);
            """;
        cmd.ExecuteNonQuery();
    }
    private SqliteConnection Open() { var db = new SqliteConnection(connectionString); db.Open(); return db; }
    internal (string? Snapshot, List<GameEvent> Events) Load()
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        using var snapshot = db.CreateCommand(); snapshot.Transaction = tx; snapshot.CommandText = "SELECT json FROM snapshot WHERE id=1";
        var saved = snapshot.ExecuteScalar() as string;
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT id,mode,suits,number,crc,result,endedAt,startedAt,ms,moves,hints,undos,overrides,payload FROM results ORDER BY sequence";
        var events = new List<GameEvent>();
        using (var r = cmd.ExecuteReader()) while (r.Read())
        {
            var item = ReadEvent(r.GetString(13));
            if (item.Id != r.GetString(0) || item.Mode != r.GetString(1) || item.Suits != r.GetInt32(2) || item.Number != r.GetString(3) || item.Crc != r.GetString(4) || item.Result != r.GetString(5) || item.EndedAt != r.GetInt64(6) || item.StartedAt != r.GetInt64(7) || item.Ms != r.GetInt64(8) || item.Moves != r.GetInt32(9) || item.Hints != r.GetInt32(10) || item.Undos != r.GetInt32(11) || item.Overrides != r.GetInt32(12)) throw new InvalidDataException("History row and payload disagree.");
            events.Add(item);
        }
        tx.Commit(); return (saved, events);
    }
    internal static GameEvent ReadEvent(string payload)
    {
        using var doc = JsonDocument.Parse(payload); var element = doc.RootElement;
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid event.");
        var names = new HashSet<string>();
        foreach (var p in element.EnumerateObject()) if (!names.Add(p.Name) || !new[] { "id", "mode", "suits", "number", "crc", "result", "endedAt", "startedAt", "ms", "moves", "hints", "undos", "overrides" }.Contains(p.Name)) throw new InvalidDataException("Invalid event property.");
        if (names.Count != 13) throw new InvalidDataException("Missing event property.");
        var e = JsonSerializer.Deserialize<GameEvent>(payload, Json) ?? throw new InvalidDataException("Invalid event.");
        if (string.IsNullOrWhiteSpace(e.Id) || !GameSession.ValidSuits(e.Mode, e.Suits) || (e.Result != "won" && e.Result != "lost" && e.Result != "abandoned") || e.EndedAt < 0 || e.StartedAt < 0 || e.StartedAt > e.EndedAt || e.Ms < 0 || e.Moves < 0 || e.Hints < 0 || e.Undos < 0 || e.Overrides < 0) throw new InvalidDataException("Invalid history event.");
        var board = Rules.Create(e.Mode, e.Suits, e.Number);
        if (board.Crc != e.Crc) throw new InvalidDataException("Invalid event deal identity.");
        return e;
    }
    internal void Commit(string snapshot, IReadOnlyList<GameEvent> events)
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        foreach (var e in events)
        {
            string payload = JsonSerializer.Serialize(e, Json); _ = ReadEvent(payload);
            using var check = db.CreateCommand(); check.Transaction = tx; check.CommandText = "SELECT payload FROM results WHERE id=$id"; check.Parameters.AddWithValue("$id", e.Id);
            if (check.ExecuteScalar() is string existing)
            {
                if (ReadEvent(existing) != e) throw new InvalidDataException("Conflicting event ID.");
                continue;
            }
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO results (id,mode,suits,number,crc,result,endedAt,startedAt,ms,moves,hints,undos,overrides,payload) VALUES ($id,$mode,$suits,$number,$crc,$result,$ended,$started,$ms,$moves,$hints,$undos,$overrides,$payload)";
            cmd.Parameters.AddWithValue("$id", e.Id); cmd.Parameters.AddWithValue("$mode", e.Mode); cmd.Parameters.AddWithValue("$suits", e.Suits); cmd.Parameters.AddWithValue("$number", e.Number); cmd.Parameters.AddWithValue("$crc", e.Crc); cmd.Parameters.AddWithValue("$result", e.Result); cmd.Parameters.AddWithValue("$ended", e.EndedAt); cmd.Parameters.AddWithValue("$started", e.StartedAt); cmd.Parameters.AddWithValue("$ms", e.Ms); cmd.Parameters.AddWithValue("$moves", e.Moves); cmd.Parameters.AddWithValue("$hints", e.Hints); cmd.Parameters.AddWithValue("$undos", e.Undos); cmd.Parameters.AddWithValue("$overrides", e.Overrides); cmd.Parameters.AddWithValue("$payload", payload); cmd.ExecuteNonQuery();
        }
        using var save = db.CreateCommand(); save.Transaction = tx; save.CommandText = "INSERT INTO snapshot (id,json) VALUES (1,$json) ON CONFLICT(id) DO UPDATE SET json=excluded.json"; save.Parameters.AddWithValue("$json", snapshot); save.ExecuteNonQuery(); tx.Commit();
    }
}
