using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace SolitaireDesktop;

public readonly record struct Card(int Id, int Rank, int Suit, bool Up);
public sealed record Move(string Type, string? From = null, string? To = null, int Count = 0);

public sealed class Board
{
    public string Mode { get; internal set; } = "";
    public int Suits { get; internal set; }
    public string Number { get; internal set; } = "";
    public string Crc { get; internal set; } = "";
    public List<Card>[] Tableau { get; internal set; } = [];
    public List<Card>[] Cells { get; internal set; } = [];
    public List<Card>[] Foundations { get; internal set; } = [];
    public List<Card> Stock { get; internal set; } = [];
    public List<Card> Waste { get; internal set; } = [];
    public List<List<Card>> Completed { get; internal set; } = [];

    public List<Card> Pile(string key) => TryPile(key) ?? throw new ArgumentException("Invalid pile", nameof(key));
    internal List<Card>? TryPile(string? key)
    {
        if (key == "w") return Waste;
        if (key == "stock") return Stock;
        if (key is null || key.Length < 2 || (key.Length > 2 && key[1] == '0')) return null;
        int index = 0;
        for (int i = 1; i < key.Length; i++)
        {
            int digit = key[i] - '0';
            if ((uint)digit > 9 || index > (int.MaxValue - digit) / 10) return null;
            index = index * 10 + digit;
        }
        var piles = key[0] switch { 't' => Tableau, 'c' => Cells, 'f' => Foundations, _ => null };
        return piles is not null && index < piles.Length ? piles[index] : null;
    }
    internal Board Copy() => new()
    {
        Mode = Mode, Suits = Suits, Number = Number, Crc = Crc,
        Tableau = Tableau.Select(p => new List<Card>(p)).ToArray(),
        Cells = Cells.Select(p => new List<Card>(p)).ToArray(),
        Foundations = Foundations.Select(p => new List<Card>(p)).ToArray(),
        Stock = new(Stock), Waste = new(Waste), Completed = Completed.Select(p => new List<Card>(p)).ToList()
    };
    // Search boards are private and never escape; unchanged piles can be shared.
    internal Board CopyForSearch(Move action)
    {
        if (Mode == "spider") return Copy();
        var copy = new Board
        {
            Mode = Mode, Suits = Suits, Number = Number, Crc = Crc,
            Tableau = (List<Card>[])Tableau.Clone(), Cells = (List<Card>[])Cells.Clone(),
            Foundations = (List<Card>[])Foundations.Clone(), Stock = Stock, Waste = Waste, Completed = Completed
        };
        void ClonePile(string key)
        {
            if (key == "w") { copy.Waste = new(Waste); return; }
            int index = int.Parse(key.AsSpan(1));
            switch (key[0])
            {
                case 't': copy.Tableau[index] = new(Tableau[index]); break;
                case 'c': copy.Cells[index] = new(Cells[index]); break;
                case 'f': copy.Foundations[index] = new(Foundations[index]); break;
            }
        }
        if (action.Type == "move") { ClonePile(action.From!); ClonePile(action.To!); }
        else { copy.Stock = new(Stock); copy.Waste = new(Waste); }
        return copy;
    }
}

public static class Rules
{
    private static readonly BigInteger[] Factorials = MakeFactorials();
    private static BigInteger[] MakeFactorials()
    {
        var f = new BigInteger[105]; f[0] = BigInteger.One;
        for (var i = 1; i < f.Length; i++) f[i] = f[i - 1] * i;
        return f;
    }
    private static int Size(string mode) => mode switch
    {
        "klondike" or "freecell" => 52, "spider" => 104, _ => throw new ArgumentException("Invalid mode")
    };
    public static string Total(string mode) => Factorials[Size(mode)].ToString();

    public static Board Create(string mode, int suits = 1, string? number = null)
    {
        int length = Size(mode);
        if (mode == "spider")
        {
            switch (suits) { case 1: case 2: case 4: break; default: throw new ArgumentException("Invalid suits"); }
        }
        int[] ids;
        if (number is null)
        {
            ids = Enumerable.Range(0, length).ToArray();
            for (int i = length - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (ids[i], ids[j]) = (ids[j], ids[i]);
            }
        }
        else
        {
            if (number.Length == 0 || number.Length > Factorials[length].ToString().Length ||
                number[0] < '1' || number[0] > '9' || number.Any(c => c < '0' || c > '9') ||
                !BigInteger.TryParse(number, out var n) || n > Factorials[length]) throw new ArgumentException("Invalid deal number");
            n--;
            var pool = Enumerable.Range(0, length).ToList(); ids = new int[length];
            for (int i = length; i > 0; i--)
            {
                int k = (int)(n / Factorials[i - 1]); n %= Factorials[i - 1];
                ids[length - i] = pool[k]; pool.RemoveAt(k);
            }
        }
        var remaining = Enumerable.Range(0, length).ToList(); var rank = BigInteger.Zero;
        foreach (int id in ids)
        {
            int k = remaining.IndexOf(id); rank = rank * remaining.Count + k; remaining.RemoveAt(k);
        }
        uint crc = 0xffffffff;
        foreach (var id in ids)
        {
            crc ^= (uint)id;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
        }
        var deck = ids.Select(id => new Card(id, id % 13 + 1,
            mode == "spider" ? suits == 1 ? 3 : suits == 2 ? 3 - id / 13 % 2 : id / 13 % 4 : id / 13, false)).ToArray();
        var s = new Board { Mode = mode, Suits = suits, Number = (rank + 1).ToString(), Crc = (~crc).ToString("X8") };
        int pos = 0;
        switch (mode)
        {
            case "klondike":
                s.Tableau = Piles(7); s.Foundations = Piles(4);
                for (int i = 0; i < 7; i++) for (int j = 0; j <= i; j++) s.Tableau[i].Add(deck[pos++] with { Up = j == i });
                s.Stock.AddRange(deck[pos..]); break;
            case "freecell":
                s.Tableau = Piles(8); s.Cells = Piles(4); s.Foundations = Piles(4);
                for (int i = 0; i < deck.Length; i++) s.Tableau[i % 8].Add(deck[i] with { Up = true }); break;
            case "spider":
                s.Tableau = Piles(10);
                for (int i = 0; i < 10; i++) for (int j = 0; j < (i < 4 ? 6 : 5); j++) s.Tableau[i].Add(deck[pos++] with { Up = j == (i < 4 ? 5 : 4) });
                s.Stock.AddRange(deck[pos..]); break;
        }
        return s;
    }
    private static List<Card>[] Piles(int n) => Enumerable.Range(0, n).Select(_ => new List<Card>()).ToArray();
    private static bool Red(Card c) => c.Suit is 1 or 2;
    public static bool StackValid(IEnumerable<Card> run, string mode)
    {
        Card? previous = null;
        foreach (var c in run)
        {
            if (!c.Up || (previous is Card p && (p.Rank != c.Rank + 1 || (mode == "spider" ? p.Suit != c.Suit : Red(p) == Red(c))))) return false;
            previous = c;
        }
        return true;
    }
    private static bool ValidRun(List<Card> p, int start, string mode)
    {
        for (int i = start; i < p.Count; i++)
            if (!p[i].Up || (i > start && (p[i - 1].Rank != p[i].Rank + 1 || (mode == "spider" ? p[i - 1].Suit != p[i].Suit : Red(p[i - 1]) == Red(p[i]))))) return false;
        return true;
    }
    public static int CarryLimit(Board s, int destination = -1) =>
        (s.Cells.Count(p => p.Count == 0) + 1) * (1 << s.Tableau.Where((p, i) => p.Count == 0 && i != destination).Count());
    private static bool Legal(Board s, Move a) => Legal(s, a.From, a.To, a.Count);
    private static bool Legal(Board s, string? fromKey, string? toKey, int count)
    {
        if (count < 1 || fromKey is null || toKey is null || fromKey == toKey || fromKey == "stock" || toKey is "w" or "stock") return false;
        var src = s.TryPile(fromKey); var dst = s.TryPile(toKey);
        if (src is null || dst is null || src.Count < count) return false;
        char from = fromKey[0], to = toKey[0];
        switch (from) { case 't': case 'c': case 'f': case 'w': break; default: return false; }
        switch (to) { case 't': case 'c': case 'f': break; default: return false; }
        if (from != 't' && count != 1 || from == 'f' && s.Mode != "klondike") return false;
        int start = src.Count - count; if (!ValidRun(src, start, s.Mode)) return false;
        var c = src[start]; Card? d = dst.Count == 0 ? null : dst[^1];
        if (to == 'c') return s.Mode == "freecell" && count == 1 && dst.Count == 0;
        if (to == 'f') return s.Mode != "spider" && count == 1 && int.Parse(toKey.AsSpan(1)) == c.Suit &&
            (d is Card f ? f.Suit == c.Suit && f.Rank + 1 == c.Rank : c.Rank == 1);
        if (s.Mode == "freecell" && count > 1 && count > CarryLimit(s, int.Parse(toKey.AsSpan(1)))) return false;
        return d is Card t ? t.Up && t.Rank == c.Rank + 1 && (s.Mode == "spider" || Red(t) != Red(c)) : s.Mode != "klondike" || c.Rank == 13;
    }
    internal static bool CanDealSpider(Board s) =>
        s.Mode == "spider" && s.Tableau.Length == 10 &&
        s.Stock.Count is >= 10 and <= 50 && s.Stock.Count % 10 == 0 &&
        // Completed runs can leave too few cards to occupy all ten columns.
        (s.Tableau.All(p => p.Count > 0) || s.Tableau.Sum(p => p.Count) < 10);

    public static List<Move> Moves(Board s)
    {
        var sources = s.Tableau.Select((_, i) => "t" + i).Concat(s.Cells.Select((_, i) => "c" + i)).Concat(s.Foundations.Select((_, i) => "f" + i)).ToList();
        var destinations = sources.ToArray(); if (s.Mode == "klondike") sources.Add("w");
        var result = new List<Move>();
        foreach (var from in sources)
            for (int count = 1; count <= (from[0] == 't' ? s.Pile(from).Count : 1); count++)
                foreach (var to in destinations) if (Legal(s, from, to, count)) result.Add(new Move("move", from, to, count));
        if (s.Mode == "klondike")
        {
            if (s.Stock.Count > 0) { result.Add(new("draw", Count: 3)); result.Add(new("draw", Count: 1)); }
            else if (s.Waste.Count > 0) result.Add(new("recycle"));
        }
        if (CanDealSpider(s)) result.Add(new("deal"));
        return result;
    }
    public static Board? Apply(Board s, Move a) => ApplyCore(s, a, false);
    private static Board? ApplyCore(Board s, Move a, bool search)
    {
        if (a is null) return null;
        switch (a.Type)
        {
            case "move": if (!Legal(s, a)) return null; break;
            case "draw": if (s.Mode != "klondike" || s.Stock.Count == 0 || (a.Count != 1 && a.Count != 3)) return null; break;
            case "recycle": if (s.Mode != "klondike" || s.Stock.Count != 0 || s.Waste.Count == 0) return null; break;
            case "deal": if (!CanDealSpider(s)) return null; break;
            default: return null;
        }
        var n = search ? s.CopyForSearch(a) : s.Copy();
        switch (a.Type)
        {
            case "move":
                var src = n.Pile(a.From!); var dst = n.Pile(a.To!); int start = src.Count - a.Count;
                dst.AddRange(src.GetRange(start, a.Count)); src.RemoveRange(start, a.Count);
                if (a.From![0] == 't' && src.Count > 0) src[^1] = src[^1] with { Up = true };
                break;
            case "draw":
                for (int i = 0; i < a.Count && n.Stock.Count > 0; i++)
                { var c = n.Stock[^1]; n.Stock.RemoveAt(n.Stock.Count - 1); n.Waste.Add(c with { Up = true }); }
                break;
            case "recycle":
                while (n.Waste.Count > 0)
                { var c = n.Waste[^1]; n.Waste.RemoveAt(n.Waste.Count - 1); n.Stock.Add(c with { Up = false }); }
                break;
            case "deal":
                foreach (var p in n.Tableau)
                { var c = n.Stock[^1]; n.Stock.RemoveAt(n.Stock.Count - 1); p.Add(c with { Up = true }); }
                break;
        }
        if (n.Mode == "spider")
        {
            bool changed;
            do
            {
                changed = false;
                foreach (var p in n.Tableau)
                {
                    int start = p.Count - 13;
                    if (start < 0 || p[start].Rank != 13 || p[^1].Rank != 1 || !ValidRun(p, start, "spider")) continue;
                    n.Completed.Add(p.GetRange(start, 13)); p.RemoveRange(start, 13);
                    if (p.Count > 0) p[^1] = p[^1] with { Up = true };
                    changed = true;
                }
            } while (changed);
        }
        return n;
    }
    private static bool Progress(Board s, Move a)
    {
        if (a.Type != "move") return a.Type == "deal";
        var src = s.Pile(a.From!); var dst = s.Pile(a.To!);
        if (a.From![0] == 'c' && a.To![0] == 'c') return false;
        return !(a.From[0] == 't' && a.To![0] == 't' && dst.Count == 0 && a.Count == src.Count);
    }
    private static bool Won(Board s)
    {
        if (s.Tableau.Any(p => p.Count > 0) || s.Cells.Any(p => p.Count > 0) || s.Stock.Count > 0 || s.Waste.Count > 0) return false;
        IEnumerable<List<Card>> piles;
        if (s.Mode == "spider")
        {
            if (s.Foundations.Any(p => p.Count > 0) || s.Completed.Count != 8 || s.Completed.Any(p => p.Count != 13 || p[0].Rank != 13 || p[^1].Rank != 1 || !ValidRun(p, 0, "spider"))) return false;
            piles = s.Completed;
        }
        else
        {
            if (s.Completed.Count > 0 || s.Foundations.Length != 4) return false;
            for (int i = 0; i < 4; i++)
                if (s.Foundations[i].Count != 13 || s.Foundations[i].Where((c, j) => c.Suit != i || c.Rank != j + 1).Any()) return false;
            piles = s.Foundations;
        }
        var cards = piles.SelectMany(p => p).ToArray();
        return cards.Select(c => c.Id).Distinct().Count() == cards.Length;
    }
    public static string Outcome(Board s)
    {
        if (Won(s)) return "won";
        if (Moves(s).Any(a => Progress(s, a))) return "playing";
        if (s.Mode == "klondike")
        {
            var current = s; var seen = new HashSet<string>();
            while (true)
            {
                var key = string.Join(',', current.Stock.Select(c => c.Id)) + "|" + string.Join(',', current.Waste.Select(c => c.Id));
                if (!seen.Add(key)) break;
                if (Moves(current).Any(a => a.Type == "move" && Progress(current, a))) return "playing";
                var next = Apply(current, current.Stock.Count > 0 ? new Move("draw", Count: 1) : new Move("recycle"));
                if (next is null) break;
                current = next;
            }
        }
        return "lost";
    }
    private static string Encode(List<Card> p)
    {
        var b = new StringBuilder(p.Count * 2);
        foreach (var c in p) { b.Append((char)(c.Suit * 13 + c.Rank + (c.Up ? 0 : 64) + 65)); }
        return b.ToString();
    }
    public static string Key(Board s) => string.Join('|', s.Mode, s.Suits.ToString(),
        string.Join(',', s.Tableau.Select(Encode).Order(StringComparer.Ordinal)),
        string.Join(',', s.Cells.Select(Encode).Order(StringComparer.Ordinal)),
        string.Join(',', s.Foundations.Select(p => p.Count)), s.Completed.Count.ToString(), Encode(s.Stock), Encode(s.Waste));
    public static int RepeatDistance(IReadOnlyList<Board> states)
    {
        if (states.Count < 2) return 0;
        string key = Key(states[^1]);
        for (int i = states.Count - 2; i >= 0; i--) if (Key(states[i]) == key) return states.Count - 1 - i;
        return 0;
    }
    private static int Score(Board s, Move a)
    {
        if (a.Type == "deal") return -5;
        if (a.Type != "move") return -10;
        var src = s.Pile(a.From!); var dst = s.Pile(a.To!); var moving = src[src.Count - a.Count];
        if (!Progress(s, a)) return -1000;
        if (src.Count > a.Count && !src[src.Count - a.Count - 1].Up) return 200;
        if (a.To![0] == 'f') return 100;
        if (a.From == "w") return 70;
        if (a.From![0] == 'f') return -100;
        if (a.To[0] == 'c') return -20;
        if (s.Mode == "spider" && dst.Count > 0 && dst[^1].Suit == moving.Suit) return 40;
        return a.From[0] == 'c' ? 30 : 10;
    }
    public static (string Status, Move? Action) Inspect(Board s, IReadOnlyList<Board>? history = null, int budget = 1400, CancellationToken token = default)
    {
        if (token.IsCancellationRequested || budget < 1) return ("unknown", null);
        if (Won(s)) return ("open", null);
        history ??= Array.Empty<Board>();
        var exposed = history.SelectMany(h => h.Waste).Select(c => c.Id).ToHashSet();
        var prior = history.Select(Key).ToHashSet(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal) { Key(s) };
        var queue = new Queue<(Board board, Move? first)>(); queue.Enqueue((s, null));
        Move? fallback = null;
        while (queue.Count > 0)
        {
            if (token.IsCancellationRequested) return ("unknown", fallback);
            var (current, first) = queue.Dequeue();
            var actions = Moves(current).Where(a => a.Type != "draw" || a.Count == 3).OrderByDescending(a => Score(current, a));
            foreach (var a in actions)
            {
                if (token.IsCancellationRequested) return ("unknown", fallback);
                var choice = first ?? a;
                if (a.Type == "deal") return ("open", choice);
                if (a.Type == "draw" && history.Count > 0 && current.Stock.TakeLast(3).Any(c => !exposed.Contains(c.Id))) return ("open", choice);
                if (a.Type == "move")
                {
                    var source = current.Pile(a.From!);
                    if (a.From == "w" || (a.To![0] == 'f' && current.Mode == "freecell") ||
                        (source.Count > a.Count && !source[source.Count - a.Count - 1].Up)) return ("open", choice);
                    if (!Progress(current, a)) continue;
                }
                var next = ApplyCore(current, a, true);
                if (next is null) return ("unknown", null);
                if (next.Completed.Count > current.Completed.Count || Won(next)) return ("open", choice);
                var key = Key(next);
                if (!visited.Add(key)) continue;
                if (first is null && !prior.Contains(key) && fallback is null && a.From?[0] != 'f') fallback = a;
                queue.Enqueue((next, choice));
            }
            if (visited.Count > budget) return ("unknown", fallback);
        }
        return ("blocked", null);
    }
}
