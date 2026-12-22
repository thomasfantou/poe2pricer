using System.Text.Json.Nodes;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// history.jsonl: a line for every item the trade site answered for, to see later which tiers
// keep finding cheap items. In a folder of its own, never the player's.
public sealed class PriceHistoryTests : IDisposable
{
    private const string Pack = "#% increased Pack Size in Map", Gold = "#% increased Gold found in Map", Pits = "Abyss Pits in Map are twice as likely to have Rewards";

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 22, 21, 14, 3, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private readonly string folder = Path.Combine(Path.GetTempPath(), "poe2pricer-tests-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> log = [];
    private readonly PriceHistory history;
    private readonly Hovering hovering;

    public PriceHistoryTests()
    {
        history = new(folder, log.Add, new Clock());
        hovering = new(history);
    }

    public void Dispose()
    {
        hovering.Dispose();
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        else
            File.Delete(folder);
    }

    private string[] Lines => File.Exists(history.Place) ? File.ReadAllLines(history.Place) : [];

    private static TabletReading Tablet(params string[] mods) => Written.Tablet("Abyss Tablet", mods);

    private static Settings Tiers(params TieredMod[] tiers) => new() { LiveTradePrice = true, Tablets = new() { Tiers = [new("Abyss Tablet", tiers)] } };

    private static readonly Settings PackIsS = Tiers(new TieredMod(Pack, ModTier.S));

    [Fact]
    public async Task A_tablet_with_the_tier_of_each_mod_and_the_price()
    {
        await hovering.Over(Tablet("6% increased Pack Size in Map", "30% increased Gold found in Map", Pits), Tiers(new(Pack, ModTier.S), new(Gold, ModTier.S, 40), new(Gold, ModTier.A, 20)));
        Assert.Equal(
            """{"at":"2026-12-22T21:14:03+00:00","league":"Standard","item":"tablet","kind":"Abyss Tablet","name":"Some Name","uses":10,"mods":[{"text":"#% increased Pack Size in Map","value":6,"tier":"S"},{"text":"#% increased Gold found in Map","value":30,"tier":"A"},{"text":"Abyss Pits in Map are twice as likely to have Rewards"}],"exact":false,"divine":2,"listings":3}""",
            Assert.Single(Lines));
    }

    [Fact]
    public async Task A_waystone_with_its_totals_and_which_reached_their_minimum()
    {
        await hovering.Over(Written.Waystone("Item Rarity: +15%", "Monster Effectiveness: +40%", "Monsters are Armoured"), new Settings { LiveTradePrice = true });
        var line = JsonNode.Parse(Assert.Single(Lines))!;
        Assert.Equal(("waystone", 15, false), ((string)line["item"]!, (int)line["tier"]!, (bool)line["corrupted"]!));
        Assert.Equal("""[{"total":"ItemRarity","value":15},{"total":"Effectiveness","value":40,"reached":29}]""", line["totals"]!.ToJsonString());
        Assert.Equal("""[{"text":"Monsters are Armoured"}]""", line["mods"]!.ToJsonString());
    }

    [Fact]
    public async Task Nothing_asked_nothing_written()
    {
        Assert.Equal("✗", (await hovering.Over(Tablet("30% increased Gold found in Map"), PackIsS)).Mark);
        hovering.Site.Refuses = "/search/";
        Assert.Equal("⏳", (await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS)).Mark);
        Assert.Empty(Lines);
    }

    [Fact]
    public async Task An_item_left_before_the_answer_is_not_written()
    {
        await hovering.Leaves(Tablet("6% increased Pack Size in Map"), PackIsS, new LatePrices());
        Assert.Empty(Lines);
    }

    // The only price an item without a mod in a tier gets: dear, it shows what the tiers miss.
    [Fact]
    public async Task The_force_key_is_written_as_such()
    {
        await hovering.Over(Tablet("30% increased Gold found in Map"), PackIsS with { LiveTradePrice = false }, exact: true);
        var line = JsonNode.Parse(Assert.Single(Lines))!;
        Assert.True((bool)line["exact"]!);
        Assert.Null(line["mods"]![0]!["tier"]);
        Assert.Equal(2, (int)line["divine"]!);
    }

    [Fact]
    public async Task The_same_item_once_another_value_tier_or_question_anew()
    {
        await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS);
        await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS);
        Assert.Single(Lines);
        await hovering.Over(Tablet("5% increased Pack Size in Map"), PackIsS);
        Assert.Equal(2, Lines.Length);
        await hovering.Over(Tablet("6% increased Pack Size in Map"), Tiers(new TieredMod(Pack, ModTier.A)));
        Assert.Equal(3, Lines.Length);
        await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS, exact: true);
        Assert.Equal(4, Lines.Length);
    }

    // Asked again after a while without a listing (TooltipGameWindow, AskAgainAfter).
    [Fact]
    public void No_listing_is_written_and_a_price_found_later_too()
    {
        void Answered(TradeAnswer answer) => history.Add(Tablet("6% increased Pack Size in Map"), PackIsS.Tablets, false, "Standard", 298.6m, answer);
        Answered(TradeAnswer.NoListing);
        Answered(TradeAnswer.NoListing);
        Answered(new(new TradePrice(0.2m, 54, default, "")));
        Answered(TradeAnswer.NoListing);
        Assert.Equal(2, Lines.Length);
        Assert.EndsWith("\"exact\":false,\"exaltedPerDivine\":298.6}", Lines[0]);
        Assert.EndsWith("\"exact\":false,\"divine\":0.2,\"exaltedPerDivine\":298.6,\"listings\":54}", Lines[1]);
    }

    [Fact]
    public async Task The_next_run_adds_to_the_file()
    {
        await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS);
        using var next = new Hovering(new PriceHistory(folder, log.Add, new Clock()));
        await next.Over(Tablet("6% increased Pack Size in Map"), PackIsS);
        Assert.Equal(2, Lines.Length);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_put_aside()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(history.Place, new byte[PriceHistory.Limit + 1]);
        await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS);
        Assert.Single(Lines);
        Assert.Equal(PriceHistory.Limit + 1, new FileInfo(Path.Combine(folder, "history-previous.jsonl")).Length);
    }

    // A file stands where the folder should be.
    [Fact]
    public async Task What_cannot_be_written_costs_no_price_and_is_said_once()
    {
        File.WriteAllText(folder, "");
        Assert.NotNull((await hovering.Over(Tablet("6% increased Pack Size in Map"), PackIsS)).Price);
        Assert.NotNull((await hovering.Over(Tablet("5% increased Pack Size in Map"), PackIsS)).Price);
        Assert.StartsWith("Price history not written: ", Assert.Single(log));
    }
}
