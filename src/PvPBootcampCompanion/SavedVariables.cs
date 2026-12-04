using System.Globalization;
using System.Text;

namespace PvPBootcampCompanion;

/// <summary>One battle as the addon counted it (its wasted presses), to send to pvpbootcamp.com.</summary>
public sealed record AddonBattle(DateTimeOffset Ended, string Kind, double Count, double Minutes);

/// <summary>A character's newest build as the addon saved it: talents, and from addon 0.8.5 its name, action bars with keys and
/// movement and target keys (Moves: "MOVEFORWARD" → "W", "UP").</summary>
public sealed record AddonBuild(string Guid, string Class, int Level, string? Race, string? Name, string From, List<string> Talents, List<AddonBar> Bars,
    Dictionary<string, List<string>>? Moves = null, string? Saved = null);

public sealed record AddonBar(string Bar, List<AddonSlot> Slots);

public sealed record AddonSlot(string? Spell, string? Key);

/// <summary>
/// Reads the PvP Bootcamp addon's saved file (WTF\Account\...\SavedVariables\PvPBootcamp.lua): only the two things the app
/// needs, the addon's battle counts (kaizenBattles) and your level per class (levels). The file is Lua data written by the
/// game; this is a small reader for that data, it runs nothing.
/// </summary>
public static class SavedVariables
{
    public static (List<AddonBattle> Battles, Dictionary<string, int> Levels) Read(string text)
    {
        var battles = new List<AddonBattle>();
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        var top = LuaData.Parse(text);
        if (top.GetValueOrDefault("PvPBootcampDB") is not Dictionary<object, object?> db) return (battles, levels);

        if (db.GetValueOrDefault("kaizenBattles") is Dictionary<object, object?> list)
        {
            foreach (var entry in list.Values.OfType<Dictionary<object, object?>>())
            {
                if (entry.GetValueOrDefault("ended") is string ended
                    && DateTimeOffset.TryParse(ended, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                    && entry.GetValueOrDefault("kind") is string kind
                    && entry.GetValueOrDefault("count") is double count
                    && entry.GetValueOrDefault("minutes") is double minutes)
                    battles.Add(new AddonBattle(at.ToUniversalTime(), kind, count, minutes));
            }
        }
        if (db.GetValueOrDefault("levels") is Dictionary<object, object?> byClass)
        {
            foreach (var (k, v) in byClass)
                if (k is string token && v is double level && level is >= 1 and <= 60) levels[token] = (int)level;
        }
        return (battles.OrderBy(b => b.Ended).ToList(), levels);
    }

    /// <summary>
    /// Each character's newest build (the addon keeps a list per character): class, level, race, name, talents and the
    /// action bars. Gear and older builds stay home. Builds of other files are merged with <see cref="Newest"/>.
    /// </summary>
    public static List<AddonBuild> Builds(string text)
    {
        var found = new List<AddonBuild>();
        if (LuaData.Parse(text).GetValueOrDefault("PvPBootcampDB") is not Dictionary<object, object?> db
            || db.GetValueOrDefault("builds") is not Dictionary<object, object?> byCharacter) return found;
        foreach (var (k, v) in byCharacter)
        {
            if (k is not string guid || !guid.StartsWith("Player-", StringComparison.Ordinal) || v is not Dictionary<object, object?> list) continue;
            var all = list.Values.OfType<Dictionary<object, object?>>()
                .Where(b => b.GetValueOrDefault("class") is string && b.GetValueOrDefault("date") is string)
                .OrderBy(b => (string)b["date"]!, StringComparer.Ordinal).ToList();
            if (all.Count == 0) continue;
            // Addons before 0.8.5's fix saved an empty build at logout (no talents, no bars): the newest build with talents
            // counts, and the bars and keys come from the newest build that carries them.
            var newest = all.LastOrDefault(b => TalentsOf(b).Count > 0) ?? all[^1];
            var withBars = all.LastOrDefault(b => BarsOf(b).Count > 0) ?? newest;
            var withMoves = all.LastOrDefault(b => b.GetValueOrDefault("moves") is Dictionary<object, object?>) ?? newest;
            var levels = all[^1].GetValueOrDefault("level") is double l1 ? (int)l1 : 0;
            found.Add(new AddonBuild(guid, ((string)newest["class"]!).ToUpperInvariant(),
                Math.Max(newest.GetValueOrDefault("level") is double level ? (int)level : 0, levels),
                Text(newest.GetValueOrDefault("race")), Text(newest.GetValueOrDefault("name")) ?? Text(all[^1].GetValueOrDefault("name")), (string)newest["date"]!,
                TalentsOf(newest), BarsOf(withBars), Moves(withMoves.GetValueOrDefault("moves")),
                Text(withBars.GetValueOrDefault("saved")) ?? Text(withBars.GetValueOrDefault("date"))));
        }
        return found;

        static List<string> TalentsOf(Dictionary<object, object?> b) =>
            Tables(b.GetValueOrDefault("trees")).SelectMany(t => List(t.GetValueOrDefault("talents")).OfType<string>()).ToList();
        static List<AddonBar> BarsOf(Dictionary<object, object?> b) => Tables(b.GetValueOrDefault("bars"))
            .Where(x => x.GetValueOrDefault("bar") is string)
            .Select(x => new AddonBar((string)x["bar"]!, Tables(x.GetValueOrDefault("slots"))
                .Select(s => new AddonSlot(Text(s.GetValueOrDefault("spell")), Text(s.GetValueOrDefault("key")))).ToList()))
            .ToList();
        static string? Text(object? o) => o is string { Length: > 0 } s ? s : null;
        static Dictionary<string, List<string>>? Moves(object? o) => o is Dictionary<object, object?> t
            ? t.Where(kv => kv.Key is string).ToDictionary(kv => (string)kv.Key, kv => List(kv.Value).OfType<string>().Where(k => k.Length > 0).ToList(), StringComparer.Ordinal)
            : null;
        // A Lua list's values in order, and the tables among them.
        static IEnumerable<object?> List(object? o) => o is Dictionary<object, object?> t
            ? t.Where(kv => kv.Key is double).OrderBy(kv => (double)kv.Key).Select(kv => kv.Value)
            : [];
        static IEnumerable<Dictionary<object, object?>> Tables(object? o) => List(o).OfType<Dictionary<object, object?>>();
    }

    /// <summary>The newest build per character over all files (two WoW accounts can hold the same character).</summary>
    public static List<AddonBuild> Newest(IEnumerable<List<AddonBuild>> all) =>
        all.SelectMany(l => l).Where(b => b.Level is >= 1 and <= 60)
            .GroupBy(b => b.Guid).Select(g => g.MaxBy(b => b.Saved ?? b.From, StringComparer.Ordinal)!)
            .OrderBy(b => b.Guid, StringComparer.Ordinal).ToList();

    /// <summary>"ROGUE:60,MAGE:42", the highest level per class over all files.</summary>
    public static string LevelsText(IEnumerable<Dictionary<string, int>> all)
    {
        var merged = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var levels in all)
            foreach (var (token, level) in levels)
                merged[token] = Math.Max(merged.GetValueOrDefault(token), level);
        return string.Join(",", merged.Select(kv => $"{kv.Key}:{kv.Value}"));
    }
}

/// <summary>
/// A reader for the Lua data WoW writes into saved-variables files: top-level "Name = value" lines, where a value is a
/// string, number, true, false, nil or a table ({ ["key"] = value, value, ... }). Tables come back as dictionaries with
/// string or number (double) keys; values in a list get the keys 1, 2, 3 ...
/// </summary>
public static class LuaData
{
    public static Dictionary<string, object?> Parse(string text)
    {
        var p = new Parser(text);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        while (true)
        {
            p.SkipSpace();
            if (p.AtEnd) break;
            var name = p.Identifier();
            if (name is null) break; // not data we understand: stop, keep what was read
            p.SkipSpace();
            if (!p.Eat('=')) break;
            result[name] = p.Value();
        }
        return result;
    }

    private sealed class Parser(string s)
    {
        private int i;
        public bool AtEnd => i >= s.Length;

        public void SkipSpace()
        {
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i])) i++;
                else if (s[i] == '-' && i + 1 < s.Length && s[i + 1] == '-')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                }
                else break;
            }
        }

        public bool Eat(char c)
        {
            SkipSpace();
            if (i < s.Length && s[i] == c) { i++; return true; }
            return false;
        }

        public string? Identifier()
        {
            var start = i;
            while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '_')) i++;
            return i > start && !char.IsAsciiDigit(s[start]) ? s[start..i] : null;
        }

        public object? Value()
        {
            SkipSpace();
            if (AtEnd) throw new FormatException("value expected");
            var c = s[i];
            if (c == '{') return Table();
            if (c == '"' || c == '\'') return String();
            if (c == '-' || char.IsAsciiDigit(c) || c == '.') return Number();
            var word = Identifier();
            return word switch
            {
                "true" => true,
                "false" => false,
                "nil" => null,
                _ => throw new FormatException("unknown value " + word),
            };
        }

        private Dictionary<object, object?> Table()
        {
            i++; // {
            var table = new Dictionary<object, object?>();
            var next = 1;
            while (true)
            {
                SkipSpace();
                if (Eat('}')) return table;
                object key;
                if (s[i] == '[')
                {
                    i++;
                    key = Value() ?? throw new FormatException("nil key");
                    if (!Eat(']') || !Eat('=')) throw new FormatException("] = expected");
                    table[key] = Value();
                }
                else
                {
                    var save = i;
                    var name = Identifier();
                    SkipSpace();
                    if (name is not null && i < s.Length && s[i] == '=')
                    {
                        i++;
                        table[name] = Value();
                    }
                    else
                    {
                        i = save;
                        table[(double)next++] = Value();
                    }
                }
                SkipSpace();
                if (!Eat(',') && !Eat(';'))
                {
                    if (Eat('}')) return table;
                    throw new FormatException(", or } expected");
                }
            }
        }

        private string String()
        {
            var quote = s[i++];
            var sb = new StringBuilder();
            while (i < s.Length && s[i] != quote)
            {
                var c = s[i++];
                if (c != '\\' || i >= s.Length) { sb.Append(c); continue; }
                var e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '\n': sb.Append('\n'); break;
                    default:
                        if (char.IsAsciiDigit(e))
                        {
                            var digits = e.ToString();
                            while (digits.Length < 3 && i < s.Length && char.IsAsciiDigit(s[i])) digits += s[i++];
                            sb.Append((char)int.Parse(digits, CultureInfo.InvariantCulture));
                        }
                        else sb.Append(e);
                        break;
                }
            }
            i++; // closing quote
            return sb.ToString();
        }

        private double Number()
        {
            var start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '.' || ((s[i] == '-' || s[i] == '+') && (s[i - 1] is 'e' or 'E')))) i++;
            var text = s[start..i];
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.StartsWith("-0x", StringComparison.OrdinalIgnoreCase))
            {
                var neg = text[0] == '-';
                var v = long.Parse(text[(neg ? 3 : 2)..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return neg ? -v : v;
            }
            return text switch
            {
                "inf" or "1.#INF" => double.PositiveInfinity,
                "-inf" or "-1.#INF" => double.NegativeInfinity,
                _ => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
            };
        }
    }
}
