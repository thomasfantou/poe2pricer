using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;

namespace Poe2Pricer.Tests;

// What the lines of a gear tooltip say with Alt held. The lines of the boots and the wand are those
// the text recognition gave for the user's screenshots (3.6. and 18.11.2026, 3440x1440), in its
// three readings.
public sealed class GearReadingTests
{
    // "y left-right height text": a line as the recognition gives it, its words spread over it.
    internal static OcrLine Line(string line)
    {
        var parts = line.Split(' ', 4);
        int y = int.Parse(parts[0]), left = int.Parse(parts[1].Split('-')[0]), right = int.Parse(parts[1].Split('-')[1]), height = int.Parse(parts[2]);
        double each = (right - left) / (double)parts[3].Length;
        var words = new List<OcrWord>();
        int at = 0;
        foreach (string word in parts[3].Split(' '))
        {
            words.Add(new(word, new Rect(left + (int)(at * each), y - height / 2, Math.Max(1, (int)(word.Length * each)), height)));
            at += word.Length + 1;
        }
        return new(parts[3], words);
    }

    private static GearReading Read(string itemClass, double width, params string[][] readings) =>
        GearReading.Of(GearMods.Class(itemClass)!, readings.Select(r => (IReadOnlyList<OcrLine>)r.Select(Line).ToArray()).ToArray(), new Box(0, 0, (int)width, 700), width / 2, 1);

    // Rows below "PREFIX", one under the other, all readings alike unless said otherwise ("a | b | c").
    private static GearReading Rows(string itemClass, params string[] rows)
    {
        string[] Reading(int i) => ["299 6-52 12 PREFIX", .. rows.Select((r, n) => (Text: r.Split(" | ") is { Length: 3 } each ? each[i] : r, Y: 305 + (int)(n * 29.5))).Where(r => r.Text != "-").Select(r => $"{r.Y} 150-650 18 {r.Text}")];
        return Read(itemClass, 800, Reading(0), Reading(1), Reading(2));
    }

    private static string Of(GearRow row) => row.Tier is { } tier ? $"T{tier} {row.Mod}" : row.Could.Length > 0 ? "? " + string.Join(" or ", row.Could.Select(m => m.ToString())) : row.Known ? "known" : "unknown";

    private static string[] Of(GearReading reading) => reading.Rows.Select(Of).ToArray();

    private static string Marks(string itemClass, bool rare, GearReading reading)
    {
        var rules = new GearSettings().RulesOf(itemClass);
        var marks = reading.Marks(rules, rare);
        return marks.Length > 0 ? string.Join(", ", marks.Select(m => $"{m.Mark} T{m.Tier} {m.Mod}")) : reading.Hides(rules, rare) ? "?" : "✗";
    }

    [Theory]
    [InlineData("WAND: ITEM LEVEL 82", true, 82)]
    [InlineData("BOOTS: ITEM LEVEL 84", true, 84)]
    [InlineData("WAND: ITEM LEVE1 8Z", true, 8)]
    [InlineData("WAND", false, null)]
    // Two letters from "item level": stands where the item level does on an item without quality.
    [InlineData("REQUIRES: LEVEL 64, 23 INT", false, null)]
    [InlineData("BODY ARMOUR", false, null)]
    public void The_type_line_names_the_item_level_only_with_Alt(string line, bool alt, int? level) =>
        Assert.Equal((alt, level), GearReading.TypeLine([line]));

    private static readonly string[] Wand =
    [
        "22 275-523 22 EMPYREAN BRANCH", "53 280-518 22 SIPHONING WAND", "102 284-514 18 WAND: ITEM LEVEL 82", "133 327-471 20 QUALITY: +3%",
        "174 259-541 21 REQUIRES: LEVEL 64, 23 INT", "216 222-578 18 FORGED BY THE BREATH OF ALDUR", "260 213-628 18 GRANTS SKILL: LEVEL 18 POWER SIPHON",
        "299 6-52 12 PREFIX", "305 169-627 23 89(74-89)% INCREASED ELEMENTAL DAMAGE", "335 115-681 23 GAIN 25(25-27)% OF DAMAGE AS EXTRA COLD DAMAGE",
        "364 214-583 23 +151(142-188) TO MAXIMUM MANA", "368 986-1040 12 INSPECT", "393 231-565 18 +1 TO LEVEL OF ALL SPELL SKILLS", "418 6-52 13 SUFFIX",
        "423 192-604 23 54(51-60)% INCREASED FREEZE BUILDUP", "452 200-597 18 +5 TO LEVEL OF ALL COLD SPELL SKILLS", "481 774-792 14 T7", "482 230-565 23 9(9-12)% INCREASED CAST SPEED",
    ];

    [Fact]
    public void The_users_wand()
    {
        var reading = Read("Wand", 798, Wand, Wand, Wand);
        // The tiers the game shows are 1, 5, 2, 3 and 7; elemental damage, extra cold damage and freeze
        // buildup were changed or crafted since, +5 to cold spells was a suffix then.
        Assert.Equal(7, reading.Rows.Length);
        Assert.Equal("T3 +# to Level of all Spell Skills", Of(reading.Rows[3]));
        Assert.EndsWith("#% increased Cast Speed", Of(reading.Rows[6]));
        Assert.DoesNotContain("unknown", Of(reading));
        Assert.False(reading.Corrupted);
        // +5 to cold spells is beyond the four tiers of today: a mod on the list, no tier.
        Assert.Equal("?", Marks("Wand", true, reading));
    }

    private static readonly string[][] Boots =
    [
        [
            "22 320-462 22 WOE TRAIL", "53 264-520 22 DAGGERFOOT SHOES", "102 280-507 19 BOOTS: ITEM LEVEL 84", "272 100-686 21 18% INCREASED ARMOUR, EVASION AND ENERGY SHIELD",
            "306 8-54 12 PREFIX", "313 116-499 23 45(43-55)% INCREASED AND", "340 212-572 19 35% INCREASED MOVEMENT SPEED", "370 230-554 24 +71(65-78) TO RATING", "394 88-142 12 INSPECT",
            "400 178-435 23 +23(22-25) TO MAXIMUM", "422 87-153 12 COMPARE", "429 222-382 24 +38(36-40)% TO", "448 91-132 10 AIT _g", "454 144-439 23 PR E TO .CQkQ", "457 759-776 14 13",
            "487 184-344 23 +16(16-20)% TO", "567 312-462 18 ASKING PRICE:", "609 295-487 18 7X - DIVINE ORB",
        ],
        [
            "102 280-508 20 BOOTS: ITEM LEVEL 84", "307 7-53 13 PREFIX", "313 240-468 28 1 NSREASEP Ey.4SIQN", "340 211-572 22 35% INCREASED MOVEMENT SPEED", "371 230-553 24 +71(65-78) TO RATING",
            "399 178-526 25 +23(22-25) TO' MAXIMUM _EtsLRgey", "422 87-153 12 COMPARE", "429 356-382 15 TO", "487 318-344 15 TO", "526 331-453 18 CORRUPTED", "567 311-462 18 ASKING PRICE:",
            "590 574-776 16 STEAMING SPRINGS", "608 295-487 38 7xe DIVINE ORB",
        ],
        [
            "307 8-54 13 PREFIX", "312 240-499 15 INCREASED AND", "341 211-572 20 35% INCREASED MOVEMENT SPEED", "371 230-553 24 +71(65-78) TO RATING", "400 178-435 23 +23(22-25) TO MAXIMUM",
            "429 356-382 15 TO", "450 144-180 12 PRICE", "458 240-376 24 4(21-25)% TO", "486 318-344 14 TO", "526 331-453 18 CORRUPTED", "567 311-462 18 ASKING PRICE:",
        ],
    ];

    [Fact]
    public void The_users_boots_with_words_the_recognition_loses()
    {
        var reading = Read("Boots", 783, Boots);
        Assert.Equal(["unknown", "T1 #% increased Movement Speed", "unknown", "unknown", "unknown", "unknown", "unknown"], Of(reading));
        Assert.True(reading.Corrupted);
        // Rare: marked although corrupted. Magic: nothing to craft on.
        Assert.Equal("S T1 #% increased Movement Speed", Marks("Boots", true, reading));
        Assert.Equal("✗", Marks("Boots", false, reading));
        // The number of a mod without a range from one reading alone is not enough.
        Assert.Equal("?", Marks("Boots", true, Read("Boots", 783, Boots[0])));
    }

    [Theory]
    // The market check of 2026-12-22 in tiers.
    [InlineData("Bow", false, "175(170-179)% INCREASED PHYSICAL DAMAGE", "S T1 #% increased Physical Damage")]
    [InlineData("Bow", false, "162(155-169)% INCREASED PHYSICAL DAMAGE", "S T2 #% increased Physical Damage")]
    [InlineData("Bow", false, "140(135-154)% INCREASED PHYSICAL DAMAGE", "A T3 #% increased Physical Damage")]
    [InlineData("Bow", true, "175(170-179)% INCREASED PHYSICAL DAMAGE", "S T1 #% increased Physical Damage")]
    [InlineData("Bow", true, "162(155-169)% INCREASED PHYSICAL DAMAGE", "✗")]
    // Two numbers.
    [InlineData("Bow", true, "ADDS 30(26-39) TO 51(44-66) PHYSICAL DAMAGE", "S T1 Adds # to # Physical Damage")]
    [InlineData("Dagger", false, "ADDS 25(21-31) TO 40(36-53) PHYSICAL DAMAGE", "S T2 Adds # to # Physical Damage")]
    [InlineData("Bow", true, "ADDS 30(26-39) TO 51 PHYSICAL DAMAGE", "?")]
    // The value is outside its range, or the table has no such range: something was misread.
    [InlineData("Bow", true, "115(170-179)% INCREASED PHYSICAL DAMAGE", "?")]
    [InlineData("Bow", true, "175(170-119)% INCREASED PHYSICAL DAMAGE", "?")]
    // One reading in three found the range; one is enough.
    [InlineData("Bow", true, "175 INCREASED PHYSICAL DAMAGE | - | 175(170-179)% INCREASED PHYSICAL DAMAGE", "S T1 #% increased Physical Damage")]
    // Two readings with a range that contradict each other.
    [InlineData("Bow", false, "155(155-169)% INCREASED PHYSICAL DAMAGE | - | 135(135-154)% INCREASED PHYSICAL DAMAGE", "?")]
    // Without a range: two agree, or nothing.
    [InlineData("Amulet", true, "+3 TO LEVEL OF ALL PROJECTILE SKILLS | +8 TO LEVEL OF ALL PROJECTILE SKILLS | +3 TO LEVEL OF ALL PROJECTILE SKILLS", "S T1 +# to Level of all Projectile Skills")]
    [InlineData("Amulet", true, "+3 TO LEVEL OF ALL PROJECTILE SKILLS | +2 TO LEVEL OF ALL PROJECTILE SKILLS | -", "?")]
    [InlineData("Amulet", false, "+1 TO LEVEL OF ALL SPELL SKILLS", "✗")]
    // A letter or two wrong, a mod that is on no list, a crafted roll of such a mod, no mod at all.
    [InlineData("Bow", true, "175(170-179)% INCREA5ED PHY5ICAL DAMAGE", "S T1 #% increased Physical Damage")]
    [InlineData("Bow", true, "18(17-19)% INCREASED ATTACK SPEED", "✗")]
    [InlineData("Bow", true, "18(1-99)% INCREASED ATTACK SPEED", "✗")]
    [InlineData("Bow", true, "SHAKES THE EARTH OF WRAECLAST", "?")]
    public void One_mod_on_an_item(string itemClass, bool rare, string line, string expected) =>
        Assert.Equal(expected, Marks(itemClass, rare, Rows(itemClass, line)));

    [Fact]
    public void The_plain_mod_and_the_hybrid_of_the_same_words()
    {
        var reading = Rows("Bow", "140(135-154)% INCREASED PHYSICAL DAMAGE", "77(75-79)% INCREASED PHYSICAL DAMAGE", "+180(175-200) TO ACCURACY RATING", "9.85(9-9.9)% LEECHES OF PHYSICAL DAMAGE");
        Assert.Equal("A T3 #% increased Physical Damage, A T1 #% increased Physical Damage / +# to Accuracy Rating", Marks("Bow", false, reading));
        Assert.Equal("A T1 #% increased Physical Damage / +# to Accuracy Rating", Marks("Bow", true, reading));
        Assert.Equal([9.85m], Rows("Bow", "LEECHES 9.85(9-9.9)% OF PHYSICAL DAMAGE AS LIFE").Rows[0].Values);
    }

    [Fact]
    public void A_mod_on_two_rows()
    {
        var reading = Rows("Bow", "162(155-169)% INCREASED PHYSICAL DAMAGE", "BOW ATTACKS HAVE +180(175-200)% SURPASSING CHANCE TO", "FIRE AN ADDITIONAL PROJECTILE", "18(17-19)% INCREASED ATTACK SPEED");
        Assert.Equal(["T2 #% increased Physical Damage", "T1 Bow Attacks have +#% Surpassing chance to fire an additional Projectile", "T1 #% increased Attack Speed"], Of(reading));
    }

    // Nobody read the second row, and the third is a mod nobody asks for: "✗" would be a promise.
    [Fact]
    public void A_row_nobody_read_may_hide_something()
    {
        Assert.Equal(["T1 #% increased Attack Speed", "unknown", "T1 +# to Dexterity"], Of(Rows("Bow", "18(17-19)% INCREASED ATTACK SPEED", "-", "+32(31-33) TO DEXTERITY")));
        Assert.Equal("?", Marks("Bow", true, Rows("Bow", "18(17-19)% INCREASED ATTACK SPEED", "-", "+32(31-33) TO DEXTERITY")));
        // The first and the last one.
        Assert.Equal("?", Marks("Bow", true, Rows("Bow", "-", "+32(31-33) TO DEXTERITY")));
        string[] last = ["299 6-52 12 PREFIX", "305 150-650 18 18(17-19)% INCREASED ATTACK SPEED", "374 331-453 18 CORRUPTED"];
        Assert.Equal("?", Marks("Bow", true, Read("Bow", 800, last)));
        string[] none = ["299 6-52 12 PREFIX", "305 150-650 18 18(17-19)% INCREASED ATTACK SPEED", "344 331-453 18 CORRUPTED"];
        Assert.Equal("✗", Marks("Bow", true, Read("Bow", 800, none)));
    }

    // The recognition loses a word in every reading alike, and what is left is another mod: "Cold"
    // from "+3 to Level of all Cold Spell Skills" would make a T2 the T1 of all spells. It shows by
    // the gap, or by the row being off the middle.
    [Theory]
    [InlineData("Wand", "305 150-420 18 +3 TO LEVEL OF ALL", "305 480-650 18 SPELL SKILLS")]
    [InlineData("Bow", "305 150-430 18 175(170-179)% INCREASED", "305 550-650 18 DAMAGE")]
    [InlineData("Bow", "305 260-650 18 INCREASED ATTACK SPEED")]
    public void A_row_with_a_word_lost_is_not_read(string itemClass, params string[] row)
    {
        string[] lines = ["299 6-52 12 PREFIX", .. row];
        var reading = Read(itemClass, 800, lines, lines, lines);
        Assert.Equal(["unknown"], Of(reading));
        Assert.Equal("?", Marks(itemClass, true, reading));
    }

    // Names of the world show through a tooltip, and a key hint lies over it.
    [Theory]
    [InlineData("350 560-640 18 ANGE")]
    [InlineData("320 90-170 18 DORYANI")]
    public void Text_that_is_none_of_the_tooltips_ends_nothing(string stray)
    {
        string[] lines = ["299 6-52 12 PREFIX", "305 150-650 18 18(17-19)% INCREASED ATTACK SPEED", "335 150-650 18 +32(31-33) TO DEXTERITY", stray, "364 150-650 18 175(170-179)% INCREASED PHYSICAL DAMAGE"];
        Assert.Equal("S T1 #% increased Physical Damage", Marks("Bow", true, Read("Bow", 800, lines, lines, lines)));
    }

    [Fact]
    public void Suffix_alone_does_not_hide_the_prefixes()
    {
        const string physical = "305 150-650 18 175(170-179)% INCREASED PHYSICAL DAMAGE", speed = "335 150-650 18 18(17-19)% INCREASED ATTACK SPEED", mark = "329 6-52 12 SUFFIX", above = "264 150-650 18 REQUIRES: LEVEL 64";
        Assert.Equal("S T1 #% increased Physical Damage", Marks("Bow", true, Read("Bow", 800, [above, physical, mark, speed])));
        // Nobody read the prefix either; and an item that has none.
        Assert.Equal("?", Marks("Bow", true, Read("Bow", 800, [above, mark, speed])));
        Assert.Equal("✗", Marks("Bow", true, Read("Bow", 800, ["294 150-650 18 REQUIRES: LEVEL 64", mark, speed])));
    }

    [Fact]
    public void A_last_row_nobody_read_is_noticed()
    {
        string[] lines = ["299 6-52 12 PREFIX", "305 150-650 18 +32(31-33) TO DEXTERITY"];
        Assert.Equal("✗", Marks("Bow", false, Read("Bow", 800, lines)));
        // By its mark, by its colour, and by the end of the picture.
        Assert.Equal("?", Marks("Bow", false, Read("Bow", 800, [.. lines, "329 6-52 12 SUFFIX"])));
        var bow = GearMods.Class("Bow")!;
        GearReading Of(int height, Func<Box, bool>? written) => GearReading.Of(bow, [lines.Select(Line).ToArray()], new Box(0, 0, 800, height), 400, 1, written);
        Assert.Equal("?", Marks("Bow", false, Of(700, b => b.Y < 334 && b.Bottom > 334)));
        Assert.Equal("✗", Marks("Bow", false, Of(700, b => b.Y > 345 || b.Bottom < 325)));
        Assert.Equal("?", Marks("Bow", false, Of(330, null)));
    }

    [Fact]
    public void What_stands_above_the_mods_is_no_mod()
    {
        // An implicit with the words of a mod on the list.
        string[] lines = ["272 100-686 18 175(170-179)% INCREASED PHYSICAL DAMAGE", "306 8-54 12 PREFIX", "312 212-572 19 18(17-19)% INCREASED ATTACK SPEED"];
        Assert.Equal("✗", Marks("Bow", true, Read("Bow", 783, lines)));
        // Neither "PREFIX" nor "SUFFIX" read: nothing is known about the item.
        Assert.Equal("?", Marks("Bow", true, Read("Bow", 783, [lines[0], lines[2]])));
        // Not identified: no mods to mark and none to miss.
        Assert.Equal("✗", Marks("Bow", true, Read("Bow", 783, ["300 212-572 19 UNIDENTIFIED"])));
    }
}
