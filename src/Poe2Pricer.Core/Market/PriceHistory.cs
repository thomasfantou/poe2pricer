using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Core.Market;

// A mod as it was read, and the tier it was in at that moment; null: in none.
public sealed record PricedMod(string Text, int? Value, ModTier? Tier);

// Reached: the minimum the total reached; null: it did not, or there is none.
public sealed record PricedTotal(WaystoneTotal Total, int Value, int? Reached);

// One line of the history. Item: "tablet" or "waystone". Kind: a tablet's; Tier: a waystone's.
// Exact: asked with the force key, as the item is. Divine null: no listing was found. What is
// null is left out of the line.
public sealed record PricedItem(
    DateTimeOffset At, string League, string Item, string? Kind, int? Tier, string Name, int? Uses, bool? Corrupted,
    PricedMod[] Mods, PricedTotal[]? Totals, bool Exact, decimal? Divine, decimal? ExaltedPerDivine, int? Listings);

// A mod of a piece of gear: its numbers as printed, its tier in the game (1 is the best; null: not
// certain) and its mark.
public sealed record MarkedMod(string Text, decimal[] Values, int? Tier, ModTier? Mark);

// A line for a piece of gear with a mark. Item: "gear"; it has no price.
public sealed record MarkedItem(DateTimeOffset At, string Item, string Type, string Base, string Name, string Rarity, int? Level, bool Corrupted, MarkedMod[] Mods);

// %LOCALAPPDATA%\poe2pricer\history.jsonl: a line of JSON for every tablet and waystone the
// trade site answered for, to see after some sessions which tiers keep finding cheap items
// (ModTiers). An item is asked for with all its mods in a tier together, so the price is that
// of all of them. The file stays on this PC and is only written, never read, by the program.
// Gear with a mark is written too, without a price: nobody is asked for one.
// The same item is written once per run: hovered again it says nothing new.
public sealed class PriceHistory(string folder, Action<string>? log = null, TimeProvider? clock = null)
{
    // Past this the file is put aside at the first line of a run (LogFile): some 20,000 items.
    public const long Limit = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // "+" and "'" as they are: the file is for reading.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Lock gate = new();
    // The items written in this run, and whether with a price.
    private readonly Dictionary<string, bool> written = [];
    private bool begun, failed;

    public string Place { get; } = Path.Combine(folder, "history.jsonl");

    public void Add(TabletReading tablet, TabletSettings settings, bool exact, string league, decimal exaltedPerDivine, TradeAnswer answer) =>
        Add(new(default, league, "tablet", tablet.Kind.Name, null, tablet.Name, tablet.Uses, null,
            tablet.Mods.Select(m => new PricedMod(m.Mod.Text, m.Value, settings.TierOf(tablet.Kind, m)?.Tier)).ToArray(), null, exact, null, null, null), exaltedPerDivine, answer);

    public void Add(WaystoneReading waystone, WaystoneSettings settings, bool exact, string league, decimal exaltedPerDivine, TradeAnswer answer) =>
        Add(new(default, league, "waystone", null, waystone.Tier, waystone.Name, null, waystone.Corrupted,
            waystone.Mods.Select(m => new PricedMod(m.Mod.Text, m.Value, settings.TierOf(m)?.Tier)).ToArray(),
            Enum.GetValues<WaystoneTotal>().Where(t => waystone.Of(t) is not null).Select(t => new PricedTotal(t, waystone.Of(t)!.Value, settings.Reached(waystone, t))).ToArray(),
            exact, null, null, null), exaltedPerDivine, answer);

    // A piece of gear with its marks, once all its readings are done.
    public void Add(Gear.GearClass itemClass, string baseName, string name, bool rare, int? level, Gear.GearReading said, Gear.GearMark[] marks)
    {
        var item = new MarkedItem(default, "gear", itemClass.Id, baseName, name, rare ? "rare" : "magic", level, said.Corrupted,
            said.Rows.Select(r => new MarkedMod(r.Mod?.ToString() ?? r.Line, r.Values, r.Tier, marks.FirstOrDefault(m => m.Row == r)?.Mark)).ToArray());
        // By its marked mods: another reading may lose or find a line of the rest.
        string key = JsonSerializer.Serialize(item with { Name = "", Level = null, Corrupted = false, Mods = item.Mods.Where(m => m.Mark is not null).ToArray() }, Options);
        lock (gate)
            if (!written.ContainsKey(key))
                Write(key, JsonSerializer.Serialize(item with { At = clock.GetLocalNow() }, Options), true);
    }

    private void Add(PricedItem item, decimal exaltedPerDivine, TradeAnswer answer)
    {
        // Without the name, which the text recognition may read a letter off the next time, and
        // whatever the order the mods were read in.
        string key = JsonSerializer.Serialize(item with { Name = "", Mods = item.Mods.OrderBy(m => m.Text, StringComparer.Ordinal).ToArray() }, Options);
        lock (gate)
        {
            // No listing at first and a price later is news, the other way round is not.
            if (written.TryGetValue(key, out bool priced) && (priced || answer.Price is null))
                return;
            var line = item with { At = clock.GetLocalNow(), Divine = answer.Price?.Divine, ExaltedPerDivine = exaltedPerDivine > 0 ? exaltedPerDivine : null, Listings = answer.Price?.Listings };
            Write(key, JsonSerializer.Serialize(line, Options), answer.Price is not null);
        }
    }

    private void Write(string key, string line, bool priced)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Place)!);
            if (!begun)
                LogFile.PutAside(Place, Limit);
            begun = true;
            File.AppendAllText(Place, line + "\n");
            written[key] = priced;
        }
        // The price stands on the screen all the same.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!failed)
                log?.Invoke("Price history not written: " + e.Message);
            failed = true;
        }
    }
}
