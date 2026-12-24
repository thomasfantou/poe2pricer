using System.Text;
using System.Text.Json.Nodes;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Runes;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.Tests;

// The game read in French. There are no screenshots of the French client: the lines are the game's
// published texts, so these tests say that the texts find their way through the program, not how
// well the game's picture is read.
public sealed class FrenchGameTests
{
    private const string Fr = GameLanguage.French;

    // As the English text recognition may give a French line: capitals, the accents gone.
    private static string Bare(string text) =>
        new(text.Replace("œ", "oe").Normalize(NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());

    private static string Read(string text) => Bare(text).ToUpperInvariant();

    private static PriceBook Book(params string[] names)
    {
        var book = new PriceBook("Test");
        var items = new JsonArray(names.Select((n, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = n, ["image"] = "/i.png" }).ToArray());
        var lines = new JsonArray(names.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = 1m + i }).ToArray());
        book.AddExchange(new JsonObject
        {
            ["core"] = new JsonObject { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m, ["chaos"] = 10m } },
            ["items"] = items,
            ["lines"] = lines,
        }, "Currency");
        return book;
    }

    // ---- Names --------------------------------------------------------------------------

    [Theory]
    [InlineData("Orbe exalté", "Exalted Orb")]
    [InlineData("ORBE EXALTE", "Exalted Orb")]
    [InlineData("Orbe divin", "Divine Orb")]
    [InlineData("Présage d'Amenuisement", "Omen of Whittling")]
    [InlineData("PRESAGE D’AMENUISEMENT", "Omen of Whittling")]
    [InlineData("Orbe du chaos", "Chaos Orb")]
    // An English game under a French window.
    [InlineData("Exalted Orb", "Exalted Orb")]
    public void A_reward_is_priced_by_its_French_name(string read, string name) =>
        Assert.Equal(name, Book("Exalted Orb", "Divine Orb", "Omen of Whittling", "Chaos Orb").Match(read, Fr)?.Name);

    [Fact]
    public void A_French_name_means_nothing_to_the_English_client() =>
        Assert.Null(Book("Exalted Orb", "Divine Orb").Match("Orbe exalté"));

    [Fact]
    public void A_level_in_a_French_name_is_not_that_of_a_neighbour()
    {
        var book = Book("Uncut Skill Gem (Level 19)", "Uncut Skill Gem (Level 20)");
        Assert.Equal("Uncut Skill Gem (Level 20)", book.Match("Uncut Skill Gem (Level 20)", Fr)?.Name);
        Assert.Null(book.Match("Uncut Skill Gem (Level 18)", Fr));
    }

    [Fact]
    public void Nearly_every_item_of_the_catalogue_has_a_French_name_of_its_own()
    {
        var items = Items();
        var french = items.Where(GameNames.Of(Fr).ContainsKey).ToArray();
        // The file leaves out what reads the same in both ("Astramentis"); 21 have no French at all.
        Assert.True(french.Length >= 1250, $"{french.Length} of {items.Length}");
        var shared = french.GroupBy(n => Bare(GameNames.In(Fr, n)).ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => string.Join(" = ", g)).ToArray();
        Assert.Empty(shared);
    }

    private static string[] Items() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "data", "catalog", "catalog.json")))!["items"]!.AsArray().Select(i => (string)i!["nameEn"]!).Distinct().ToArray();

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));

    [Theory]
    [InlineData("Ceinture unique", "fr", "Chasseur de têtes !")]
    [InlineData("5x Objet monétaire aléatoire", "fr", "5 Miroirs")]
    [InlineData("OBJET MONETAIRE ALEATOIRE", "fr", "5 Miroirs")]
    [InlineData("Unique Belt", "fr", "Chasseur de têtes !")]
    [InlineData("Unique Belt", "en", "Headhunter!")]
    [InlineData("Einzigartiger Gürtel", "de", "Kopfjäger!")]
    [InlineData("Ceinture unique", "en", null)]
    public void Rewards_without_a_market_have_their_note(string row, string language, string? note) => Assert.Equal(note, Labels.Fixed(row, language));

    [Fact]
    public void The_runes_are_French()
    {
        using var runes = new RuneBook(Path.Combine(Root(), "data", "runes"));
        Assert.All(runes.Runes, r =>
        {
            Assert.StartsWith("Rune ", r.Name(Fr));
            Assert.NotEqual(r.Effect("en"), r.Effect(Fr));
        });
    }

    // ---- Waystones ----------------------------------------------------------------------

    private static readonly string[] French =
    [
        "Cachette lugubre", "Pierre de téléportation (Palier 15)", "Niveau des monstres : 79", "Résurrections disponibles: 0", "Rareté des objets: +45%", "Taille des Groupes: +12%",
        "Rareté des Monstres: +38%", "Efficacité des Monstres: +21%", "Chances de trouver des Pierres de téléportation: +95%",
        "24% d'Augmentation des Dégâts des Monstres", "Les Monstres sont Évasifs", "-10% aux Résistances maximales des joueurs", "Corrompu",
        "À utiliser dans un Dispositif cartographique pour accéder à une Carte.",
    ];

    private static readonly string[] English =
    [
        "Grim Hideout", "Waystone (Tier 15)", "Monster Level: 79", "Revives Available: 0", "Item Rarity: +45%", "Pack Size: +12%",
        "Monster Rarity: +38%", "Monster Effectiveness: +21%", "Waystone Drop Chance: +95%",
        "24% increased Monster Damage", "Monsters are Evasive", "-10% maximum Player Resistances", "Corrupted",
        "Can be used in a Map Device, allowing you to enter a Map. Waystones can only be used once.",
    ];

    private static void Same(WaystoneReading? expected, WaystoneReading? read)
    {
        Assert.NotNull(expected);
        Assert.NotNull(read);
        Assert.True(expected.SameValues(read), $"{read}");
        Assert.Empty(read.Unread);
        Assert.True(read.Ended);
        Assert.Equal((expected.Mods.Count, expected.Unidentified), (read.Mods.Count, read.Unidentified));
    }

    [Fact]
    public void A_French_waystone_says_what_the_English_one_says()
    {
        var english = WaystoneTooltip.Parse(English);
        Assert.Equal(3, english!.Mods.Count);
        Assert.Equal(-10, -english.Mods[2].Value);
        Same(english, WaystoneTooltip.Parse(French, Fr));
        Same(english, WaystoneTooltip.Parse(French.Select(Read).ToArray(), Fr));
        Assert.Equal("Cachette lugubre", WaystoneTooltip.Parse(French, Fr)!.Name);
    }

    // With Alt held the title is English in every client, the rest is not.
    [Fact]
    public void With_Alt_held_the_title_is_English_and_the_rest_French()
    {
        string[] lines = ["Grim Hideout", "Waystone (Tier 15)", .. French[2..9], "PRÉFIXE 24(20-24)% d'Augmentation des Dégâts des Monstres", "Les Monstres sont Évasifs", "SUFFIXE", "-10% aux Résistances maximales des joueurs", .. French[^2..]];
        Same(WaystoneTooltip.Parse(English), WaystoneTooltip.Parse(lines, Fr));
    }

    [Fact]
    public void An_English_waystone_is_still_read_under_a_French_window() => Same(WaystoneTooltip.Parse(English), WaystoneTooltip.Parse(English, Fr));

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Without_French_a_French_waystone_is_none(string language) => Assert.Null(WaystoneTooltip.Parse(French, language));

    [Fact]
    public void An_unidentified_French_waystone_is_told() =>
        Assert.True(WaystoneTooltip.Parse(["Pierre de téléportation (Palier 15)", "Non identifié"], Fr)!.Unidentified);

    [Fact]
    public void A_magic_French_waystone_has_its_whole_title_as_name() =>
        Assert.Equal("Pierre de téléportation (Palier 14) pénétrante de Grésil", WaystoneTooltip.Parse(["Pierre de téléportation (Palier 14) pénétrante de Grésil"], Fr)!.Name);

    private static string Rolled(string text, int? value) => text.Replace("#", (value ?? 1).ToString());

    public static TheoryData<string> WaystoneLines => new(WaystoneMods.All.Select(m => m.Text));

    [Theory]
    [MemberData(nameof(WaystoneLines))]
    public void A_French_waystone_line_names_its_own_mod(string text)
    {
        var mod = WaystoneMods.All.Single(m => m.Text == text);
        Assert.NotNull(mod.Fr);
        string line = Rolled(mod.Fr, mod.Max);
        Assert.Equal(text, WaystoneMods.Match(line, Fr)?.Mod.Text);
        Assert.Equal(text, WaystoneMods.Match(Read(line), Fr)?.Mod.Text);
        Assert.Equal(text, WaystoneMods.Match(Rolled(text, mod.Max), Fr)?.Mod.Text);
        if (mod.HasValue)
            Assert.Equal(mod.Max, Math.Abs(WaystoneMods.ValueOf(line)!.Value));
    }

    // ---- Tablets ------------------------------------------------------------------------

    [Theory]
    [InlineData("Tablette d'Abysse", "Abyss Tablet")]
    [InlineData("TABLETTE D’ABYSSE", "Abyss Tablet")]
    [InlineData("TABLETTE DABYSSE", "Abyss Tablet")]
    [InlineData("Tablette de Brèche", "Breach Tablet")]
    [InlineData("TABLETTE DE BRÉCHE", "Breach Tablet")]
    [InlineData("Tablette de Délire", "Delirium Tablet")]
    [InlineData("Tablette d'Expédition", "Expedition Tablet")]
    [InlineData("Tablette irradiée", "Irradiated Tablet")]
    [InlineData("Tablette du Superviseur", "Overseer Tablet")]
    [InlineData("Tablette de Rituel", "Ritual Tablet")]
    [InlineData("Tablette du Temple", "Temple Tablet")]
    [InlineData("Tablette de Rituel abondante des Autels", "Ritual Tablet")]
    [InlineData("Abounding Irradiated Tablet of Shrines", "Irradiated Tablet")]
    [InlineData("Tablette", null)]
    [InlineData("Tablette: Niveau de l'objet 81", null)]
    [InlineData("Orbe divin", null)]
    public void The_title_of_a_French_tablet_names_its_kind(string title, string? kind) => Assert.Equal(kind, TabletMods.KindOf(title, Fr)?.Name);

    [Fact]
    public void Without_French_a_French_tablet_is_none() => Assert.Null(TabletMods.KindOf("Tablette de Rituel"));

    public static TheoryData<string> Kinds => new(TabletMods.Kinds.Select(k => k.Name));

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_French_tablet_says_what_the_English_one_says(string name)
    {
        var kind = TabletMods.KindNamed(name)!;
        Assert.NotNull(kind.Fr);
        Assert.NotNull(kind.ImplicitFr);
        foreach (var mod in TabletMods.For(kind))
        {
            Assert.NotNull(mod.Fr);
            string[] french = ["Tablette perdue", kind.Fr, "Tablette: Niveau de l'objet 81", kind.ImplicitFr[0], "7 utilisations restantes", Rolled(mod.Fr, mod.Max), "À utiliser dans votre Dispositif cartographique pour ajouter des modificateurs à une Carte."];
            foreach (var lines in new[] { french, french.Select(Read).ToArray() })
            {
                var read = TabletTooltip.Parse(lines, Fr);
                Assert.NotNull(read);
                Assert.Equal((name, 7, 81, true), (read.Kind.Name, read.Uses, read.ItemLevel, read.Ended));
                Assert.Empty(read.Unread);
                Assert.Equal((mod.Text, mod.HasValue ? mod.Max : null), (Assert.Single(read.Mods).Mod.Text, read.Mods[0].Mod.HasValue ? read.Mods[0].Value : null));
            }
        }
    }

    [Fact]
    public void The_last_use_is_read() => Assert.Equal(1, TabletTooltip.Parse(["Tablette de Rituel", "1 utilisation restante"], Fr)!.Uses);

    // A mod that counts from 1 writes the 1 as a word; a plural without its number has lost it.
    [Theory]
    [InlineData("Tablette du Superviseur", "La Carte contient un Autel supplémentaire", 1)]
    [InlineData("Tablette de Brèche", "Dans la Carte, les Brèches instables génèrent un Monstre Rare supplémentaire une fois Stabilisées", 1)]
    [InlineData("Tablette de Brèche", "Dans la Carte, les Brèches instables génèrent Monstres Rares supplémentaires une fois Stabilisées", null)]
    public void One_more_is_1_in_French(string kind, string line, int? value) =>
        Assert.Equal(value, Assert.Single(TabletTooltip.Parse([kind, line], Fr)!.Mods).Value);

    // ---- Search text --------------------------------------------------------------------

    private static string[] WaystoneItem(string line) => ["Cachette lugubre", "Pierre de téléportation (Palier 15)", "Résurrections disponibles: 0", "Rareté des objets: +45%", line, "À utiliser dans un Dispositif cartographique pour accéder à une Carte."];

    [Fact]
    public void The_French_search_text_finds_a_waystone_with_the_mod_and_no_other()
    {
        foreach (var mod in WaystoneMods.All)
        {
            string search = SearchRegex.Build(new WaystoneProfile { Name = "p", Groups = [new(GroupKind.And, [new WaystoneModRule(mod.Text, mod.HasValue ? mod.Max : null)])] }, Fr);
            Assert.True(search.Length <= SearchRegex.Limit, search);
            Assert.True(SearchRegex.Holds(search, WaystoneItem(Rolled(mod.Fr!, mod.Max))), $"{search} | {mod.Fr}");
            Assert.All(WaystoneMods.All.Where(o => o != mod && o.Fr != mod.Fr), other => Assert.False(SearchRegex.Holds(search, WaystoneItem(Rolled(other.Fr!, other.Max))), $"{search} | {other.Fr}"));
        }
    }

    [Fact]
    public void The_French_search_text_takes_the_values_of_a_waystone()
    {
        string search = SearchRegex.Build(new WaystoneProfile { Name = "p", TierMin = 15, ItemRarity = 40, Corrupted = CorruptedChoice.No }, Fr);
        Assert.True(SearchRegex.Holds(search, French.Where(l => l != "Corrompu")), search);
        Assert.False(SearchRegex.Holds(search, French), search);
        Assert.False(SearchRegex.Holds(search, French.Where(l => l != "Corrompu").Select(l => l.Replace("+45%", "+39%"))), search);
        Assert.False(SearchRegex.Holds(search, French.Where(l => l != "Corrompu").Select(l => l.Replace("Palier 15", "Palier 14"))), search);
    }

    [Fact]
    public void The_French_search_text_finds_a_tablet_of_the_kind_with_the_uses()
    {
        foreach (var kind in TabletMods.Kinds)
        {
            string search = TabletSearch.Build(new TabletProfile { Kind = kind.Name, UsesMin = 8 }, Fr);
            string[] Item(TabletKind of, int uses) => ["Tablette perdue", of.Fr!, "Tablette", of.ImplicitFr![0], $"{uses} utilisations restantes"];
            Assert.True(SearchRegex.Holds(search, Item(kind, 9)), search);
            Assert.False(SearchRegex.Holds(search, Item(kind, 7)), search);
            Assert.All(TabletMods.Kinds.Where(k => k != kind), other => Assert.False(SearchRegex.Holds(search, Item(other, 9)), search));
        }
    }

    // ---- The lists of the tabs ----------------------------------------------------------

    [Fact]
    public void The_tabs_list_the_mods_in_French()
    {
        Assert.Contains(ModChoice.ForWaystones(Fr), c => c.ModText == "Monsters are Evasive" && c.Line == "Les Monstres sont Évasifs");
        Assert.Contains(ModChoice.Tablets(TabletMods.KindNamed("Ritual Tablet")!, Fr), c => c.ModText == "Map contains an additional Shrine" && c.Line == "La Carte contient un Autel supplémentaire");
    }
}
