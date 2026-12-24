using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// The language of the window is one for the whole process (Texts.Language): these tests run apart
// from all others and put it back.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WindowLanguage
{
    public const string Name = "WindowLanguage";
}

// The program window in French, and the game read in French along with it.
[Collection(WindowLanguage.Name)]
public sealed class FrenchWindowTests : IDisposable
{
    private readonly string before = Texts.Language;
    private readonly string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-french-{Guid.NewGuid():N}.ini");

    public void Dispose()
    {
        Texts.Language = before;
        File.Delete(file);
    }

    private static Dictionary<string, string> TextsOf(CultureInfo culture)
    {
        var set = new ResourceManager("Poe2Pricer.Core.Languages.Strings", typeof(Texts).Assembly).GetResourceSet(culture, true, false);
        return set is null ? [] : set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void The_window_can_be_French()
    {
        Texts.Language = "fr";
        Assert.Equal("fr", Texts.Language);
        Assert.Equal("Enregistrer", Texts.Get("Save"));
        Assert.Equal(",", Texts.DecimalSeparator);
    }

    [Fact]
    public void Every_text_is_there_in_French_with_the_same_values_put_in()
    {
        var english = TextsOf(CultureInfo.InvariantCulture);
        var french = TextsOf(CultureInfo.GetCultureInfo("fr"));
        Assert.Equal(english.Keys.Order(), french.Keys.Order());
        static string[] Values(string text) => Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Distinct().Order().ToArray();
        Assert.All(english, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(french[e.Key]), e.Key);
            Assert.True(Values(e.Value).SequenceEqual(Values(french[e.Key])), e.Key);
            _ = string.Format(CultureInfo.GetCultureInfo("fr"), french[e.Key], Enumerable.Repeat<object>(1, 6).ToArray());
        });
    }

    [Theory]
    [InlineData(0, "0 objet")]
    [InlineData(1, "1 objet")]
    [InlineData(2, "2 objets")]
    public void None_is_singular_in_French(int count, string shown)
    {
        Texts.Language = "fr";
        Assert.Equal(shown, Texts.Count("Items", count));
    }

    [Fact]
    public void None_stays_plural_in_English() => Assert.Equal("0 items", Texts.CountIn("en", "Items", 0));

    [Theory]
    [InlineData("[LANGUAGE]\nlanguage=en")]
    [InlineData("[LANGUAGE]\nlanguage=de")]
    [InlineData("[UI]\npopup_size_scale=1")]
    [InlineData(null)]
    public void A_French_window_reads_the_game_in_French_whatever_the_file_says(string? settings)
    {
        if (settings is not null)
            File.WriteAllText(file, settings);
        var config = new GameConfig(file);
        Texts.Language = "fr";
        Assert.Equal("fr", config.Language);
        Assert.Equal((settings is not null, "fr"), config.FoundAndClientLanguage);
        Assert.True(config.LanguageSupported);
    }

    [Theory]
    [InlineData("en", "de", "de")]
    [InlineData("de", "en", "en")]
    [InlineData("ru", "de", "de")]
    [InlineData("en", "fr", "fr")]
    [InlineData("en", "ru", "en")]
    public void Any_other_window_goes_by_the_file(string window, string inFile, string read)
    {
        File.WriteAllText(file, $"[LANGUAGE]\nlanguage={inFile}");
        Texts.Language = window;
        Assert.Equal(read, new GameConfig(file).Language);
    }

    [Fact]
    public void Leaving_French_goes_back_to_the_file()
    {
        File.WriteAllText(file, "[LANGUAGE]\nlanguage=de");
        var config = new GameConfig(file);
        Texts.Language = "fr";
        Assert.Equal("fr", config.Language);
        Texts.Language = "en";
        Assert.Equal("de", config.Language);
    }
}
