using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// The help guide is one page with every language in it, and shows one of them. A text that lacks a
// language is a hole in the page of that language, which nobody who reads another one sees.
public sealed class GuideTests
{
    private static readonly string Page = File.ReadAllText(Path.Combine(Folder(), "..", "..", "data", "guide", "README.html"));

    public static TheoryData<string> Languages => [.. Texts.Languages];

    [Theory, MemberData(nameof(Languages))]
    public void Every_text_of_the_guide_is_there_in_every_language_of_the_window(string language)
    {
        Assert.Equal(TextsIn("en"), TextsIn(language));
    }

    [Theory, MemberData(nameof(Languages))]
    public void Every_language_of_the_window_can_be_chosen_in_the_guide(string language)
    {
        Assert.Contains($"data-set=\"{language}\"", Page);
        Assert.Contains($"\"{language}\"", Regex.Match(Page, @"var languages = \[.*?\]").Value);
        Assert.Equal(language != "en", Page.Contains($"html:not([data-lang=\"{language}\"]) .{language} "));
        Assert.Equal(language != "en", Page.Contains($"html[data-lang=\"{language}\"] .en"));
    }

    // Not the German page: it has the English words there.
    [Theory, InlineData("fr"), InlineData("ru")]
    public void Every_picture_is_described(string language)
    {
        Assert.Equal(Regex.Count(Page, "data-alt-en="), Regex.Count(Page, $"data-alt-{language}="));
    }

    // The kinds of the texts in their order ("p", "table", …): the languages stand beside each other.
    private static string[] TextsIn(string language) =>
        [.. Regex.Matches(Page, $@"<(\w+)[^>]*\sclass=""(?:[^""]*\s)?{language}(?:\s[^""]*)?""").Select(m => m.Groups[1].Value)];

    private static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
