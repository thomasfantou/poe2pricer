using OpenCvSharp;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Market;
using Tune = Poe2Pricer.Core.Tuning.Gear;

namespace Poe2Pricer.Core;

// The tooltip of a magic or rare piece of gear: with Alt held, a mark beside each mod whose tier
// is worth it (GearSettings). No price and no question to the trade site, ever.
// Part of the tooltip window (TooltipGameWindow), which finds the title bar and hands a title
// that names a base over. Without Alt the tooltip has no ranges and there is nothing to mark: it
// is held all the same, silent (Open.Silent), so that the glance sees Alt go down by the look of
// the line below the title and has it read at once.
internal sealed class GearTooltip(Pipeline pipeline, PriceHistory? history)
{
    // The item by its title. Rare: else magic. Middle: where the tooltip's text is centred, from
    // its left edge; the right end of the title bar is not always found. Language: that the game is
    // read in (GameConfig).
    internal sealed record Item(GearClass Class, string Base, string Name, bool Rare, double Middle, string Language = GameLanguage.English)
    {
        public int TitleHeight => Rare ? Tuning.Titles.TwoLines : Tuning.Titles.OneLine;
    }

    private static int Px(double reference, double popup) => (int)Math.Round(reference * popup);

    // null: no base of the table is in the title, or the item is neither magic nor rare.
    internal static Item? ItemOf(Mat bgr, string style, Box tooltip, IReadOnlyList<OcrLine> title, double popup, string language = GameLanguage.English)
    {
        if (style is not ("magic" or "rare"))
            return null;
        bool rare = style == "rare";
        int height = Px(rare ? Tuning.Titles.TwoLines : Tuning.Titles.OneLine, popup);
        var lines = title.Where(l => l.CenterY - tooltip.Y < height).OrderBy(l => l.CenterY).ThenBy(l => l.Left).ToArray();
        if (lines.Length == 0 || GearMods.OfTitle(lines.Select(l => l.Text).ToArray(), language) is not { } named)
            return null;
        // The line with the base, with the pieces of the same row.
        var line = lines.MinBy(l => Waystones.WaystoneMods.PartDistance(GearMods.KeyOf(named.Shown, language), GearMods.KeyOf(l.Text, language)))!;
        var words = lines.Where(l => Math.Abs(l.CenterY - line.CenterY) < Px(Tune.LetterHeight, popup) / 2.0).SelectMany(l => l.Words).Where(w => w.Box.Height >= Px(Tune.LetterHeight, popup)).ToArray();
        if (words.Length == 0 || IsMagic(bgr, words) == rare)
            return null;
        double middle = (words.Min(w => w.Box.Left) + words.Max(w => w.Box.Right)) / 2.0 - tooltip.X;
        // The bar's own width where its right end was found.
        if (Math.Abs(tooltip.Width / 2.0 - middle) < Px(Tune.SideColumn, popup) / 2.0)
            middle = tooltip.Width / 2.0;
        return new(named.Class, named.Base, string.Join(' ', lines.Select(l => l.Text)), rare, middle, language);
    }

    // The title of a magic item is blue, that of a rare one yellow: the ends of the two bars are
    // of much the same shape, and a rare item taken for a magic one would be marked too easily.
    private static bool IsMagic(Mat bgr, IEnumerable<OcrWord> words)
    {
        double blue = 0, red = 0;
        foreach (var word in words)
        {
            using var crop = new Mat(bgr, word.Box.Intersect(new Rect(0, 0, bgr.Width, bgr.Height)));
            using var bright = new Mat();
            Cv2.InRange(crop, new Scalar(0, 0, 0), new Scalar(TextFloor, TextFloor, TextFloor), bright);
            Cv2.BitwiseNot(bright, bright);
            var mean = Cv2.Mean(crop, bright);
            blue += mean.Val0;
            red += mean.Val2;
        }
        return blue > red;
    }

    // Text is brighter than this in one colour at least, what shows through a tooltip darker.
    private const int TextFloor = 90;

    internal static Rect TitleArea(Box tooltip, Item item, double popup) => new(tooltip.X, tooltip.Y, (int)(2 * item.Middle), Px(item.TitleHeight, popup));

    // The line below the title, "WAND" or "WAND: ITEM LEVEL 82": what of it the glance compares.
    internal static Rect TypeArea(Box tooltip, Item item, double popup) =>
        new(tooltip.X + (int)item.Middle - Px(Tune.TypeHalfWidth, popup), tooltip.Y + Px(item.TitleHeight + Tune.TypeBelow, popup), 2 * Px(Tune.TypeHalfWidth, popup), Px(Tune.TypeHeight, popup));

    // How alike two looks are; two places without any text are alike.
    private static double Alike(float[] a, float[] b) => a.Length == b.Length && a.All(v => v == 0) && b.All(v => v == 0) ? 1 : TooltipGameWindow.Same(a, b);

    internal static float[] TypeLook(Mat bgr, Box tooltip, Item item, double popup) => TooltipGameWindow.Look(bgr, TypeArea(tooltip, item, popup), TextFloor);

    private static float[] TitleLook(Mat bgr, Box tooltip, Item item, double popup) => TooltipGameWindow.Look(bgr, TitleArea(tooltip, item, popup));

    // Read: whether that very line was read, not only the one below it; without that "no Alt" would
    // be a guess.
    private async Task<(bool Read, bool Alt, int? Level)> TypeLineAsync(Mat bgr, Box tooltip, Item item, double popup)
    {
        var area = TypeArea(tooltip, item, popup);
        var around = new Rect(area.X - Px(Tune.SideColumn, popup), tooltip.Y + Px(item.TitleHeight, popup), area.Width + 2 * Px(Tune.SideColumn, popup), 2 * Px(Tune.TypeHeight, popup));
        var lines = await pipeline.Titles.ReadLinesAsync(bgr, around);
        var (alt, level) = GearReading.TypeLine(lines.Select(l => l.Text), item.Language);
        return (alt || lines.Any(l => l.CenterY >= area.Top && l.CenterY <= area.Bottom && l.Text.Count(char.IsLetter) >= 3), alt, level);
    }

    // The item last seen without Alt, for a look that holds nothing between two scans: neither its
    // title nor its type line is read again while both look the same.
    private sealed record Seen(Box Tooltip, Item Item, double Popup, float[] Title, float[]? Type);

    private volatile Seen? last;

    internal Item? Recall(Mat bgr, Box tooltip, double popup, string language) =>
        last is { } seen && seen.Item.Language == language && seen.Popup == popup && Math.Abs(seen.Tooltip.X - tooltip.X) <= Tuning.Waystones.GlanceSlack && Math.Abs(seen.Tooltip.Y - tooltip.Y) <= Tuning.Waystones.GlanceSlack
        && TooltipGameWindow.Same(seen.Title, TitleLook(bgr, tooltip, seen.Item, popup)) >= Tune.TitleMatch ? seen.Item : null;

    // hosted: held by the inventory or stash window, also while Alt is up. By itself (without
    // them) only with Alt: a window without anything to show would keep the others away.
    internal async Task<Open?> LookAsync(TooltipGameWindow kind, GameCapture.Frame frame, Box tooltip, Item item, LookContext context, bool hosted)
    {
        var title = TitleLook(frame.Image, tooltip, item, frame.Popup);
        var type = TypeLook(frame.Image, tooltip, item, frame.Popup);
        if (!hosted && last is { Type: { } before } seen && seen.Item == item && Alike(before, type) >= Tune.TypeMatch)
            return null;
        var (read, alt, level) = await TypeLineAsync(frame.Image, tooltip, item, frame.Popup);
        last = new(tooltip, item, frame.Popup, title, read && !alt ? type : null);
        if (!alt && !hosted)
            return null;
        var open = new Open(this, kind, tooltip, item, frame.Popup, title, type, hosted) { Due = !read };
        if (!alt)
            return open;
        open = open.Started(frame.Image, level, context);
        // A diagnosis looks once: what the readings say is to be in it.
        if (context.Observe)
            await open.Reading!.Task;
        return open;
    }

    // The readings of one tooltip, in the background like a price: they take up to two seconds
    // and must not hold the control. What they say so far is picked up by the glance.
    internal sealed class Readings(IReadOnlyList<OcrLine[]> before)
    {
        public readonly CancellationTokenSource Cancel = new();
        public Task Task = Task.CompletedTask;

        // What was read so far, this round's and those before it.
        public volatile IReadOnlyList<OcrLine[]> Lines = before;
        public volatile GearReading? Said;
        public volatile bool Done;

        // Writes the item with the marks shown last into the history: when it is read to the end, or
        // when it goes before that. Once, with all its marks.
        public Action? Note;

        public void Noted() => Interlocked.Exchange(ref Note, null)?.Invoke();

        // The rows as they looked, and the place below the last one.
        public volatile IReadOnlyList<(Rect Place, float[] Look)> Rows = [];
    }

    // Whether the follow was asked for; shared by the instances of one state of the window.
    private sealed class Asked
    {
        public bool Done;
    }

    private sealed class Counted
    {
        public int Title, Type;
    }

    // Title, Type: the look of the title and of the line below it at the last reading. Reading:
    // with Alt held, what is read; null: Alt is up. Said: what of it is drawn. Told: a round of
    // readings is through, so what was not found is not there. Anew: the item was crafted on; what
    // is drawn stays until the new round is through. Due: the follow has to look (Alt went down or
    // up, or it could not be told); Left: the item is gone.
    internal sealed record Open(GearTooltip Gear, TooltipGameWindow Kind, Box Tooltip, Item Item, double Popup, float[] Title, float[] Type, bool Hosted) : IOpenTooltip
    {
        public Readings? Reading { get; init; }
        public GearReading? Said { get; init; }
        public bool Told { get; init; }
        public bool Anew { get; init; }
        public int? Level { get; init; }
        public int Round { get; init; }
        public bool Due { get; init; }
        public bool Left { get; init; }

        private readonly Counted misses = new();
        private Asked asked = new();

        public IGameWindow Window => Kind;

        public void Drop()
        {
            Reading?.Cancel.Cancel();
            Reading?.Noted();
        }

        public int Misses => misses.Title;

        // Nothing to draw and nothing to say.
        public bool Silent => Reading is null || Due || Left;

        public Box? GlanceArea
        {
            get
            {
                var (title, type) = (TitleArea(Tooltip, Item, Popup), TypeArea(Tooltip, Item, Popup));
                return new Box(title.X, title.Y, title.Width, title.Height).Union(new Box(Math.Max(0, type.X), type.Y, type.Width, type.Height));
            }
        }

        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            // The follow is asked for once; until it came nothing is compared.
            if (Due || Left)
            {
                // Not before: the engine may have dropped the glance that saw it go.
                if (Left)
                    Drop();
                if (asked.Done)
                    return Core.Glance.Unchanged;
                asked.Done = true;
                return new Glance.Reread(this, ClearNow: false);
            }
            double same = TooltipGameWindow.Same(Title, TitleLook(frame, Tooltip, Item, Popup));
            if (same < Tune.TitleMatch)
            {
                if (++misses.Title < Tuning.Waystones.GoneAfterMisses)
                    return Core.Glance.Unchanged;
                if (!Hosted)
                    return new Glance.Gone($"gear tooltip gone ({misses.Title} glances, title row {same:0.00})");
                // The marks go now; the next item is looked for with the next glance, not only at
                // the next full second: the player goes from item to item with Alt held.
                return new Glance.Relabel(this with { Left = true, asked = new() });
            }
            misses.Title = 0;
            var type = TypeLook(frame, Tooltip, Item, Popup);
            if (Alike(Type, type) < Tune.TypeMatch)
            {
                // Alt went down: nothing is drawn yet, so the follow comes at once. It went up:
                // the marks go first, unless a single picture was off.
                if (Reading is null)
                    return new Glance.Reread(this with { Due = true, Type = type, asked = new() { Done = true } }, ClearNow: false);
                return ++misses.Type < Tune.AltAfterMisses ? Core.Glance.Unchanged : new Glance.Relabel(this with { Due = true, asked = new() });
            }
            misses.Type = 0;
            return Newest() is { } newer ? new Glance.Relabel(newer) : Core.Glance.Unchanged;
        }

        // With what the readings have said since; null: nothing new.
        private Open? Newest() =>
            Reading is { } reading && reading.Done is var done && reading.Said is { } said && (done || !Anew) && (done && (!Told || Anew) || !ReferenceEquals(said, Said))
                ? this with { Told = Told || done, Anew = Anew && !done, Said = said }
                : null;

        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            // The look finds the next item, or this one at its new place.
            if (Left || !context.Settings.HighlightTiers || frame.Popup != Popup || TooltipGameWindow.Same(Title, TitleLook(frame.Image, Tooltip, Item, Popup)) < Tune.TitleMatch)
            {
                Drop();
                if (!Hosted)
                    context.Log("hidden: gear tooltip gone");
                return null;
            }
            var type = TypeLook(frame.Image, Tooltip, Item, Popup);
            var rules = context.Settings.Gear.RulesOf(Item.Class.Id);
            if (!Due && Alike(Type, type) >= Tune.TypeMatch)
            {
                if (Reading is null)
                    return this;
                // Cut off by a glance that came to nothing.
                if (Reading.Cancel.IsCancellationRequested)
                    return (this with { Reading = null, Round = 0 }).Started(frame.Image, Level, context);
                if (!Reading.Done)
                    return this;
                // Crafted on with Alt held: the title stays, the rows do not.
                if (Reading.Rows.Any(r => Alike(r.Look, RowLook(frame.Image, r.Place with { X = r.Place.X + Tooltip.X, Y = r.Place.Y + Tooltip.Y })) < Tune.RowMatch))
                {
                    Reading.Noted();
                    return (this with { Reading = null, Round = 0, Anew = Told }).Started(frame.Image, Level, context);
                }
                // Something is not certain yet: read once more, off this picture.
                return Reading.Said?.Settled(rules, Item.Rare) != true && Round < Tune.Rounds ? Started(frame.Image, Level, context) : this;
            }
            var (read, alt, level) = await Gear.TypeLineAsync(frame.Image, Tooltip, Item, Popup);
            if (!read)
                return this with { Due = true, asked = new() { Done = true } };
            if (alt)
                return Reading is not null && (level is null || level == Level)
                    ? this with { Due = false, Type = type }
                    : (this with { Due = false, Type = type, Round = 0, Reading = null, Said = null, Told = false, Anew = false }).Started(frame.Image, level, context);
            Drop();
            return Hosted ? this with { Due = false, Type = type, Reading = null, Said = null, Told = false, Anew = false, Round = 0, Level = null } : null;
        }

        // A round of readings off this picture, beside those there are.
        internal Open Started(Mat bgr, int? level, LookContext context)
        {
            Reading?.Cancel.Cancel();
            var readings = new Readings(Reading?.Lines ?? []) { Note = Reading?.Note };
            var area = new Rect(Tooltip.X, Tooltip.Y, (int)(2 * Item.Middle), Px(Tune.BodyHeight, Popup)).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
            // The caller disposes the picture.
            using var part = new Mat(bgr, area);
            var body = part.Clone();
            var rules = context.Settings.Gear.RulesOf(Item.Class.Id);
            var log = context.Log;
            int round = Round + 1;
            readings.Task = Task.Run(async () =>
            {
                using (body)
                    await ReadAsync(readings, body, rules, level, round, log);
            });
            return this with { Reading = readings, Level = level, Round = round, Due = false };
        }

        private static float[] RowLook(Mat bgr, Rect place) => TooltipGameWindow.Look(bgr, place, Tune.Lit);

        // Where a picture is bright and blue like a mod.
        private static Mat Blue(Mat bgr)
        {
            var channels = bgr.Split();
            using var most = new Mat();
            Cv2.Max(channels[0], channels[1], most);
            Cv2.Max(most, channels[2], most);
            using var lit = new Mat();
            Cv2.Threshold(most, lit, Tune.Lit - 1, 255, ThresholdTypes.Binary);
            using var over = new Mat();
            Cv2.Subtract(channels[0], channels[2], over);
            var blue = new Mat();
            Cv2.Threshold(over, blue, ModBlue - 1, 255, ThresholdTypes.Binary);
            Cv2.BitwiseAnd(blue, lit, blue);
            foreach (var channel in channels)
                channel.Dispose();
            return blue;
        }

        // How the picture is prepared and enlarged for each reading of a round. At one and a half
        // times the size the recognition keeps some numbers it loses at twice ("175(170-179)%", in
        // all three preparations, in rows put together from the game's digits), and the other way
        // round.
        private static readonly (TextPrep Prep, double Size)[] Ways = [(TextPrep.Undimmed, 1.5), (TextPrep.Binarised, 2), (TextPrep.Plain, 1.5)];

        // So much more blue than red is a mod, and so many such pixels are more than a letter.
        private const int ModBlue = 60, ModPixels = 80;

        private async Task ReadAsync(Readings readings, Mat body, GearRule[] rules, int? level, int round, Action<string> log)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var place = new Box(0, 0, body.Width, body.Height);
            int read = 0;
            using var mods = Blue(body);
            bool Written(Box part)
            {
                var area = part.Rect().Intersect(new Rect(0, 0, mods.Width, mods.Height));
                if (area.Width <= 0 || area.Height <= 0)
                    return false;
                using var crop = new Mat(mods, area);
                return Cv2.CountNonZero(crop) >= ModPixels * Popup * Popup;
            }
            try
            {
                foreach (var (prep, size) in Ways)
                {
                    var lines = await Gear.Reader.ReadLinesAsync(body, place.Rect(), size, prep);
                    if (readings.Cancel.IsCancellationRequested)
                        return;
                    readings.Lines = [.. readings.Lines, lines];
                    read++;
                    readings.Said = GearReading.Of(Item.Class, readings.Lines, place, Item.Middle, Popup, Written, hole => hole.Rect().Intersect(place.Rect()) is { Width: > 0, Height: > 0 } there ? Gear.Glyphs.Read(body, there, Popup) : null, Item.Language);
                    // "Corrupted" takes the marks of a magic item away, and a single reading may lose it.
                    if (Item.Rare && readings.Lines.Count >= 2 && readings.Said.Settled(rules, Item.Rare))
                        break;
                }
            }
            catch (Exception e)
            {
                log("gear tooltip not read: " + e.Message);
            }
            var said = readings.Said;
            int half = Px(Tune.LetterHeight, Popup) * 3 / 4;
            var middles = (said?.Rows ?? []).Select(r => r.Box.Y + r.Box.Height / 2).ToArray();
            readings.Rows = middles.Concat(middles.TakeLast(1).Select(y => y + Px(Tune.Pitch, Popup)))
                .Select(y => new Rect(Px(Tune.SideColumn, Popup), y - half, body.Width - 2 * Px(Tune.SideColumn, Popup), 2 * half).Intersect(new Rect(0, 0, body.Width, body.Height)))
                .Where(r => r.Width > 0 && r.Height > 0).Select(r => (r, RowLook(body, r))).ToArray();
            readings.Done = true;
            log($"gear tooltip at {Tooltip.X},{Tooltip.Y}: {Item.Name} ({(Item.Rare ? "rare" : "magic")} {Item.Base}, level {level?.ToString() ?? "?"}), round {round}, {read} readings in {watch.ElapsedMilliseconds} ms: {Verdict(said, rules)}");
            // A range the table does not have: crafted, or changed by a patch.
            foreach (var row in said?.Rows ?? [])
                if (row.Tier is null && row.Known && row.Line.Contains('(') && Gear.unknown.TryAdd(row.Line, true))
                    log($"gear mod without a tier in the table (game {GearMods.Game}): {row.Line}");
        }

        private string Verdict(GearReading? said, GearRule[] rules)
        {
            if (said is null)
                return "nothing read";
            var marks = said.Marks(rules, Item.Rare);
            return $"{said.Rows.Length} lines, " + (said.Unidentified ? "unidentified" : marks.Length > 0 ? string.Join(", ", marks.Select(m => $"{m.Mark} for T{m.Tier} {m.Mod}")) : said.Hides(rules, Item.Rare) ? "not certain" : "nothing on the list");
        }

        public Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            // The engine drops a glance whose window a follow replaced meanwhile.
            var next = Newest() ?? this;
            return Task.FromResult(next.Labelled(context));
        }

        private Picture Labelled(LookContext context)
        {
            var rules = context.Settings.Gear.RulesOf(Item.Class.Id);
            var labels = new List<Label>();
            GearMark[] marks = [];
            bool hides = false;
            if (!Silent && context.Settings.HighlightTiers && Said is { } said && (Item.Rare || Told))
            {
                marks = said.Marks(rules, Item.Rare);
                hides = said.Hides(rules, Item.Rare);
                labels.AddRange(marks.Select(m => new Label(m.Row.Box with { X = Tooltip.X + m.Row.Box.X, Y = Tooltip.Y + m.Row.Box.Y }, null, null, "", Tier.Normal, false, Stat: m.Mark.ToString())));
                // Read, and nothing in it; or something could not be told.
                if (Told && marks.Length == 0 && !said.Unidentified)
                    labels.Add(new(TitleBar(), null, hides ? "?" : "✗", "ex", Tier.Low, false, Row: true, AlignRight: true));
                if (Reading is { } reading && Told && !Anew && marks.Length > 0 && !context.Observe && ReferenceEquals(said, reading.Said))
                {
                    reading.Note = () => Gear.Record(Item, Level, said, marks);
                    if (reading.Done && (Round >= Tune.Rounds || said.Settled(rules, Item.Rare)))
                        reading.Noted();
                }
            }
            string found = Silent ? "" : !Told && marks.Length == 0 ? Texts.Get("GearReading") : marks.Length > 0 ? string.Join(", ", marks.Select(m => $"{m.Mark}: {m.Mod}")) : Texts.Get(hides ? "GearNotCertain" : "GearNothing");
            return new Picture(
                this,
                labels.ToArray(),
                null,
                Texts.Get("GearStatus", Item.Base, found),
                $"gear {Item.Base}, {marks.Length} marks",
                new { Window = "gear", Tooltip, Item = new { Class = Item.Class.Id, Item.Base, Item.Name, Item.Rare }, Level, Reading = Said, Told, Labels = labels }
            );
        }

        // The right end of the title bar.
        private Box TitleBar() => new(Tooltip.X, Tooltip.Y, (int)(2 * Item.Middle) - Px(Tuning.Waystones.PriceInset, Popup), Px(Item.TitleHeight, Popup));
    }

    private TitleReader Reader => pipeline.Titles;
    private NumberGlyphs Glyphs => pipeline.Glyphs;

    // The lines with a range the table does not have, each said once.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> unknown = [];

    private void Record(Item item, int? level, GearReading said, GearMark[] marks) => history?.Add(item.Class, item.Base, item.Name, item.Rare, level, said, marks);
}

// A tooltip another window holds as its content (ITooltipHost): that of a waystone or tablet, or
// that of a piece of gear.
internal interface IOpenTooltip : IOpenWindow
{
    // The window that held it closes: what runs for it in the background goes with it.
    void Drop();

    // Glances in a row that did not find the title row.
    int Misses { get; }

    // It has nothing to draw now; the window that holds it speaks for itself.
    bool Silent => false;
}
