using System.Globalization;
using System.Text.RegularExpressions;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Waystones;
using Tune = Poe2Pricer.Core.Tuning.Gear;

namespace Poe2Pricer.Core.Gear;

// A row of the tooltip below "PREFIX" or "SUFFIX". Tier (1 is the best): only when it is
// certain, then with Mod and Values, the numbers as printed. Otherwise Could: the mods of the
// item type the words fit, and Known: the words are those of some mod at all. Box: from the
// tooltip's corner.
public sealed record GearRow(Box Box, string Line, GearMod? Mod, int? Tier, decimal[] Values, GearMod[] Could, bool Known);

// A mark beside a row.
public sealed record GearMark(GearRow Row, GearMod Mod, int Tier, ModTier Mark);

// What the tooltip of a piece of gear said with Alt held.
public sealed partial record GearReading(GearRow[] Rows, bool Corrupted, bool Unidentified)
{
    // The marks of this item. A corrupted magic item has none: it cannot be crafted on. The two
    // lines of a hybrid get one.
    public GearMark[] Marks(IReadOnlyCollection<GearRule> rules, bool rare)
    {
        if (Unidentified || Corrupted && !rare)
            return [];
        var marks = new List<GearMark>();
        foreach (var row in Rows)
            if (row is { Mod: { } mod, Tier: { } tier } && RuleOf(rules, mod)?.Mark(rare, tier) is { } mark && !marks.Any(m => m.Mod == mod))
                marks.Add(new(row, mod, tier, mark));
        return marks.ToArray();
    }

    // Whether a row may hide something: a mod on the list whose tier is not certain, or words that
    // are no known mod. A mod that is known and not on the list hides nothing.
    public bool Hides(IReadOnlyCollection<GearRule> rules, bool rare) =>
        !Unidentified && !(Corrupted && !rare)
        && (Rows.Length == 0 || Rows.Any(r => r.Tier is null && (r.Could.Any(m => RuleOf(rules, m)?.Counts(rare) == true) || r.Could.Length == 0 && !r.Known)));

    // Every row has its tier or is a mod nobody asks for: reading on would show nothing new.
    public bool Settled(IReadOnlyCollection<GearRule> rules, bool rare) => Unidentified || Rows.Length > 0 && !Hides(rules, rare);

    private static GearRule? RuleOf(IEnumerable<GearRule> rules, GearMod mod) => rules.FirstOrDefault(r => r.Kind == mod.Kind && r.Text == mod.Text);

    // The line below the title: with Alt held it names the item level ("WAND: ITEM LEVEL 82"),
    // without it only the item type. Level null: Alt is held, the number was not read. One letter
    // may be misread; "Requires: Level 64" is two away.
    public static (bool Alt, int? Level) TypeLine(IEnumerable<string> lines, string language = GameLanguage.English)
    {
        foreach (string line in lines)
        {
            string key = GearMods.KeyOf(line, language);
            if (!In(language, ItemLevel).Any(word => key.Length >= word.Length && WaystoneMods.PartDistance(word, key) <= 1))
                continue;
            var digits = Digits().Matches(line);
            return (true, digits.Count > 0 && int.TryParse(digits[^1].Value, out int level) && level is >= 1 and <= 100 ? level : null);
        }
        return (false, null);
    }

    // The words of the tooltip, English and French (Exiled Exchange 2 has them from the game files; the
    // asking price is a guess). Under a French window (GameConfig) both count.
    private static readonly (string[] English, string[] French) ItemLevel = (["itemlevel"], ["niveaudelobjet"]);

    private static string[] In(string language, (string[] English, string[] French) words) => language == GameLanguage.French ? [.. words.English, .. words.French] : words.English;

    // The rows from any number of readings of the same tooltip (the text recognition run on
    // differently prepared pictures, or on later ones). middle: where the tooltip's text is
    // centred, from its left edge. written: whether something in the colour of a mod stands in
    // this part of the tooltip, for a last row nobody read. number: the number that stands in a part
    // of it, by the game's own digits (NumberGlyphs), for one the recognition left out.
    public static GearReading Of(GearClass itemClass, IReadOnlyList<IReadOnlyList<OcrLine>> readings, Box tooltip, double middle, double popup, Func<Box, bool>? written = null, Func<Box, string?>? number = null, string language = GameLanguage.English)
    {
        double Px(double reference) => reference * popup;
        bool Says((string[], string[]) words) => readings.Any(r => r.Any(l => l.Words.Any(w => GearMods.KeyOf(w.Text, language) is var key && In(language, words).Any(word => Near(key, word)))));
        bool Marks(OcrWord word, (string[], string[]) affix) => GearMods.KeyOf(word.Text, language) is var key && In(language, affix).Any(a => Near(key, a));
        // One word each: "Non identifié" is told by its second.
        bool corrupted = Says((["corrupted"], ["corrompu"])), unidentified = Says((["unidentified"], ["identifie"]));

        // "PREFIX" and "SUFFIX", in the column at the left edge, each beside the first row of its
        // kind.
        var marks = readings.SelectMany(r => r).SelectMany(l => l.Words)
            .Where(w => w.Box.Right - tooltip.X <= Px(Tune.SideColumn + 8) && (Marks(w, Prefix) || Marks(w, Suffix)))
            .Select(w => (Row: w.Box.Y + w.Box.Height / 2.0 - tooltip.Y + Px(Tune.MarkAbove), Prefix: Marks(w, Prefix))).OrderBy(m => m.Row).ToArray();
        if (marks.Length == 0)
            return new([], corrupted, unidentified);

        var found = Found(readings, tooltip, middle, popup, number, language);
        var rows = new List<(double Y, GearRow Row)>();
        void Unread(double y) => rows.Add((y, new(new(0, (int)(y - Px(Tune.LetterHeight) / 2), 0, 0), "", null, null, [], [], false)));

        double pitch = Px(Tune.Pitch), slack = Px(Tune.PitchSlack), first = marks[0].Row;
        int at = found.FindIndex(r => r.Y >= first - pitch / 2);
        if (at < 0)
            at = found.Count;
        if (!marks[0].Prefix)
        {
            // "SUFFIX" alone: there are no prefixes, or their mark was not read (a key hint lay
            // over it). They stand one row above the other right over the suffixes; what is above
            // the mods is further off, by the line between, and further still if a row is missing.
            while (at > 0 && Math.Abs(first - found[at - 1].Y - pitch) <= slack)
                first = found[--at].Y;
            if (at == 0 || first - found[at - 1].Y > pitch * 1.75)
                Unread(first - pitch);
        }

        // One row below the other, down to the line that ends the mods: the text below it is centred
        // too, but not where a row would be. Text that is neither is none of the tooltip's. One of
        // two or three rows' distance hides rows nobody read.
        double before = first - pitch;
        for (int i = at; i < found.Count; i++)
        {
            if (found[i].Ends)
            {
                // "Corrupted" stands a row and a line below the last mod.
                for (int missing = 1; missing <= Math.Min(Tune.MissingAtMost, (int)Math.Floor((found[i].Y - before - pitch - slack) / pitch)); missing++)
                    Unread(before + missing * pitch);
                break;
            }
            var row = Named(itemClass, found[i], language);
            double y = found[i].Y;
            int steps = Math.Max(1, (int)Math.Round((y - before) / pitch));
            if (!row.Known && (steps > Tune.MissingAtMost || Math.Abs(y - before - steps * pitch) > slack))
            {
                if (found[i].Centred)
                    break;
                continue;
            }
            for (int missing = 1; missing < Math.Min(steps, Tune.MissingAtMost); missing++)
                Unread(before + missing * pitch);
            // A long mod on two rows: neither is one by itself.
            if (!row.Known && i + 1 < found.Count && !found[i + 1].Ends && found[i + 1].Y - y <= pitch + slack && Named(itemClass, found[i].With(found[i + 1]), language) is { Known: true } both)
            {
                row = both;
                y = found[++i].Y;
            }
            rows.Add((y, row));
            before = y;
        }

        // The last row, or that beside a mark, which nobody read; the end of the picture.
        var below = new Box((int)Px(Tune.SideColumn), (int)(before + pitch - Px(Tune.LetterHeight) / 2), (int)(2 * middle - 2 * Px(Tune.SideColumn)), (int)Px(Tune.LetterHeight));
        if (below.Bottom > tooltip.Height || written?.Invoke(below) == true)
            Unread(before + pitch);
        foreach (var mark in marks)
            if (!rows.Any(r => Math.Abs(r.Y - mark.Row) < pitch / 2))
                Unread(mark.Row);
        return new(rows.OrderBy(r => r.Y).Select(r => r.Row).ToArray(), corrupted, unidentified);
    }

    // A row of text: what each reading has of it, "" where it has nothing or not all of it.
    // Centred: it stands in the middle of the tooltip, as its own text does. Ends: one of the lines
    // that stand below the mods.
    private sealed record Row(double Y, Box Box, string[] Texts, string Any, bool Centred, bool Ends)
    {
        public Row With(Row next) => this with { Box = Box.Union(next.Box), Texts = Texts.Zip(next.Texts, (a, b) => a.Length > 0 && b.Length > 0 ? $"{a} {b}" : "").ToArray(), Any = $"{Any} {next.Any}" };
    }

    // The words between the two columns at the edges, as rows from top to bottom. A row counts as
    // read by a reading only when all of it is there: the tooltip's text is centred, and between two
    // words is a space. The recognition loses words ("+3 to Level of all Cold Spell Skills" without
    // "Cold" is another mod, in every reading alike), and that leaves a gap or takes the row off the
    // middle.
    // What it loses most is the number with its range, "175(170-179)%", at the start of a row: that
    // is looked for in the hole it leaves.
    private static List<Row> Found(IReadOnlyList<IReadOnlyList<OcrLine>> readings, Box tooltip, double middle, double popup, Func<Box, string?>? number, string language)
    {
        double Px(double reference) => reference * popup;
        double left = Px(Tune.SideColumn) - 2, right = 2 * middle - Px(Tune.SideColumn);
        var pieces = readings.SelectMany((r, i) => r.Select(line =>
            (Reading: i, Words: line.Words.Where(w => w.Box.X - tooltip.X >= left && w.Box.X - tooltip.X < right && (w.Box.Height >= Px(Tune.LetterHeight) || !w.Text.Any(char.IsLetterOrDigit))).ToArray())))
            .Where(p => p.Words.Any(w => w.Text.Any(char.IsLetterOrDigit)))
            .Select(p => (p.Reading, p.Words, Y: (p.Words.Min(w => w.Box.Top) + p.Words.Max(w => w.Box.Bottom)) / 2.0 - tooltip.Y))
            .OrderBy(p => p.Y);
        var rows = new List<List<(int Reading, OcrWord[] Words, double Y)>>();
        foreach (var piece in pieces)
            if (rows.Count > 0 && piece.Y - rows[^1].Average(p => p.Y) < Px(Tune.Pitch) * .4)
                rows[^1].Add(piece);
            else
                rows.Add([piece]);
        return rows.Select(row =>
        {
            var read = Enumerable.Range(0, readings.Count).Select(i => row.Where(p => p.Reading == i).SelectMany(p => p.Words).OrderBy(w => w.Box.X).ToArray()).ToArray();
            string Text(OcrWord[] words) => string.Join(' ', words.Select(w => w.Text));
            bool Middled(OcrWord[] words) => words.Length > 0 && Math.Abs((words[0].Box.Left + words.Max(w => w.Box.Right)) / 2.0 - tooltip.X - middle) <= Px(Tune.OffMiddle);
            double Gap(OcrWord before, OcrWord after) =>
                Px(Tune.WordGap + (language == GameLanguage.French && before.Text.Any(char.IsAsciiDigit) && after.Text.Any(char.IsAsciiDigit) ? Tune.LostLetter : 0));
            bool Whole(OcrWord[] words) => Middled(words) && !words.Zip(words.Skip(1)).Any(p => p.Second.Box.Left - p.First.Box.Right > Gap(p.First, p.Second));
            for (int i = 0; i < read.Length; i++)
                if (read[i].Length > 0 && !Whole(read[i]) && number is not null)
                    read[i] = Filled(read[i], tooltip, middle, popup, number);
            // From the readings that have all of the row, if there is one: the mark goes around it.
            var all = read.Where(Whole).DefaultIfEmpty(read.SelectMany(w => w).ToArray()).SelectMany(w => w).ToArray();
            int x = all.Min(w => w.Box.Left), top = all.Min(w => w.Box.Top);
            return new Row(row.Average(p => p.Y), new(x - tooltip.X, top - tooltip.Y, all.Max(w => w.Box.Right) - x, all.Max(w => w.Box.Bottom) - top),
                read.Select(w => Whole(w) ? Text(w) : "").ToArray(), read.Select(Text).MaxBy(t => t.Length)!, read.Any(Middled), read.Any(w => In(language, Below).Any(b => Near(GearMods.KeyOf(Text(w), language), b))));
        }).ToList();
    }

    // The words with the numbers that stand in the holes between them and at the start of the row,
    // which begins as far left of the middle as it ends right of it. Only a number that fills its
    // hole: beside a shorter one a word is lost too.
    private static OcrWord[] Filled(OcrWord[] words, Box tooltip, double middle, double popup, Func<Box, string?> number)
    {
        int gap = (int)(Tune.WordGap * popup), top = words.Min(w => w.Box.Top), bottom = words.Max(w => w.Box.Bottom), above = (int)(Tune.NumberAbove * popup);
        var filled = new List<OcrWord>();
        int from = (int)(2 * (middle + tooltip.X) - words.Max(w => w.Box.Right));
        foreach (var word in words)
        {
            int width = word.Box.Left - from;
            if (width > gap)
            {
                // Nothing stands before a row, and its first digit may begin a little further left.
                int edge = (int)((filled.Count == 0 ? 2 : 1) * Tune.NumberBeside * popup);
                var hole = new Box(from - tooltip.X - edge, top - tooltip.Y - above, width + edge, bottom - top + 2 * above);
                if (number(hole) is { } text && Math.Abs(text.Sum(WidthOf) * popup - width) <= gap)
                    filled.Add(new(text, new OpenCvSharp.Rect(from, top, Math.Max(1, width - (int)(Tune.LetterHeight * popup / 2)), bottom - top)));
            }
            filled.Add(word);
            from = word.Box.Right;
        }
        return filled.ToArray();
    }

    // About how wide the game writes a character of a number, with the space after it.
    private static double WidthOf(char c) => c switch { '1' => 8.5, '(' or ')' => 7.5, '-' => 8.5, '%' => 19.5, _ => 12 };

    private static readonly (string[], string[]) Prefix = (["prefix"], ["prefixe"]), Suffix = (["suffix"], ["suffixe"]);

    // What may stand below the mods.
    private static readonly (string[], string[]) Below = (["corrupted", "askingprice", "fractureditem", "mirrored", "unidentified", "sanctified"],
        ["corrompu", "prixdemande", "objetfissure", "reflete", "nonidentifie", "sanctifie"]);

    private static bool Near(string key, string word) => key == word || Math.Abs(key.Length - word.Length) <= 1 && TitleReader.Distance(key, word) <= 1;

    private readonly record struct Printed(decimal Value, decimal? Low, decimal? High)
    {
        // The range next to the value is this roll and holds the value; a number that does not
        // roll stands alone.
        public bool Is(GearRoll roll) => Low is { } low && High is { } high ? !roll.Fixed && roll.Low == low && roll.High == high && roll.Holds(Value) : roll.Fixed && roll.Low == Value;
    }

    // What the readings make of a row. With a range in the line one reading is enough: range,
    // value and words vouch for each other. Without one two must agree, since a misread digit
    // would be another tier and nothing would show it. Two that contradict each other: not certain.
    private static GearRow Named(GearClass itemClass, Row row, string language)
    {
        var could = new HashSet<GearMod>();
        bool known = false;
        var votes = new List<(GearMod Mod, int Tier, bool Range, decimal[] Values, string Line)>();
        foreach (string text in row.Texts)
        {
            if (text.Length == 0 || Words(itemClass, GearMods.KeyOf(text, language), language) is not { } found)
                continue;
            known = true;
            could.UnionWith(found.Select(f => f.Mod));
            var numbers = Numbers(text);
            var tiers = found.SelectMany(f => f.Mod.Tiers.Select((t, i) => (f.Mod, Tier: i + 1, Rolls: t.Rolls.AsSpan(f.Line.FirstRoll, f.Line.Rolls).ToArray())))
                .Where(t => t.Rolls.Length > 0 && t.Rolls.Length == numbers.Length && t.Rolls.Zip(numbers).All(p => p.Second.Is(p.First))).ToArray();
            if (tiers.Length == 1)
                votes.Add((tiers[0].Mod, tiers[0].Tier, tiers[0].Rolls.Any(r => !r.Fixed), numbers.Select(n => n.Value).ToArray(), text));
        }
        var ranged = votes.Where(v => v.Range).ToArray();
        var groups = (ranged.Length > 0 ? ranged : [.. votes]).GroupBy(v => (v.Mod, v.Tier)).OrderByDescending(g => g.Count()).ToArray();
        bool certain = ranged.Length > 0 ? groups.Length == 1 : groups.Length > 0 && groups[0].Count() >= 2 && (groups.Length == 1 || groups[1].Count() < groups[0].Count());
        return certain
            ? new(row.Box, groups[0].First().Line, groups[0].Key.Mod, groups[0].Key.Tier, groups[0].First().Values, [], true)
            : new(row.Box, row.Texts.FirstOrDefault(t => t.Length > 0) ?? row.Any, null, null, [], could.ToArray(), known);
    }

    // The lines of the item type's mods with these words; empty: words of a mod it cannot roll
    // now; null: no mod's words. A letter in six may be misread, as on waystones, if one text
    // is nearer than every other.
    private static (GearMod Mod, GearLine Line)[]? Words(GearClass itemClass, string key, string language)
    {
        var own = itemClass.Mods.SelectMany(m => m.LinesIn(language).Select(l => (Mod: m, Line: l))).ToArray();
        if (own.Any(o => o.Line.Key == key))
            return own.Where(o => o.Line.Key == key).ToArray();
        var known = GearMods.KnownIn(language);
        if (known.Contains(key))
            return [];
        if (key.Length < WaystoneMods.MinimumKey)
            return null;
        string? best = null;
        int bestDistance = int.MaxValue, next = int.MaxValue;
        foreach (string text in own.Select(o => o.Line.Key).Concat(known).Distinct())
        {
            if (Math.Abs(text.Length - key.Length) > WaystoneMods.Tolerance(text.Length))
                continue;
            int distance = TitleReader.Distance(key, text);
            if (distance < bestDistance)
                (best, bestDistance, next) = (text, distance, bestDistance);
            else if (distance < next)
                next = distance;
        }
        return best is null || bestDistance > WaystoneMods.Tolerance(best.Length) || next == bestDistance ? null : own.Where(o => o.Line.Key == best).ToArray();
    }

    private static Printed[] Numbers(string text) => Number().Matches(text).Select(m =>
    {
        decimal Of(string group) => decimal.TryParse(m.Groups[group].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) ? value : -1;
        if (!m.Groups["lo"].Success)
            return new Printed(Of("v"), null, null);
        decimal lo = Of("lo"), hi = Of("hi");
        return new Printed(Of("v"), Math.Min(lo, hi), Math.Max(lo, hi));
    }).ToArray();

    // A number with its range, or alone; a digit inside or at the end of a word is a letter misread
    // ("INCREA5ED").
    [GeneratedRegex(@"(?<![\d.,])(?<v>\d+(?:[.,]\d+)?)\s*\(\s*-?(?<lo>\d+(?:[.,]\d+)?)\s*[-–—]\s*-?(?<hi>\d+(?:[.,]\d+)?)\s*\)|(?<![\d.,A-Za-z])(?<v>\d+(?:[.,]\d+)?)(?![\dA-Za-z])")]
    private static partial Regex Number();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
