using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.Views;

namespace Poe2Pricer.Tests;

// This version has releases of its own. A copy that asked the original's page would offer the
// original as an update, and with it lose everything added here.
public sealed class OwnReleaseTests
{
    private const string Own = "https://github.com/thomasfantou/poe2pricer";

    [Fact]
    public async Task A_newer_version_is_looked_for_at_our_releases()
    {
        var site = new Releases("v99.0.0", Own + "/releases/tag/v99.0.0");
        using var check = new UpdateCheck(site);

        var found = await check.NewerAsync();

        Assert.Equal("https://api.github.com/repos/thomasfantou/poe2pricer/releases/latest", site.Asked);
        Assert.Equal(new UpdateCheck.Release("99.0.0", Own + "/releases/tag/v99.0.0"), found);
    }

    [Fact]
    public async Task The_running_version_is_not_offered_as_an_update()
    {
        using var check = new UpdateCheck(new Releases("v" + AppInfo.Version, Own + "/releases"));

        Assert.Null(await check.NewerAsync());
    }

    [Fact]
    public void What_the_program_opens_in_the_browser_is_ours()
    {
        Assert.StartsWith(Own + "/", UpdateCheck.ReleasesPage);
        Assert.StartsWith(Own + "/", AppInfo.ChangelogPage);
        Assert.StartsWith(Own + "#", MainWindow.OnlineGuide);
    }

    [Fact]
    public void The_guide_and_the_changelog_name_the_version_of_the_program()
    {
        Assert.Equal(AppInfo.Version, Regex.Match(Text("data", "guide", "README.html"), "<span id=\"version\">([^<]*)</span>").Groups[1].Value);
        Assert.Equal(AppInfo.Version, Regex.Match(Text("CHANGELOG.md"), @"^## (\S+)", RegexOptions.Multiline).Groups[1].Value);
    }

    private static string Text(params string[] path) => File.ReadAllText(Path.Combine([Here(), "..", "..", .. path]));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    // GitHub's answer for the newest release, and what it was asked.
    private sealed class Releases(string tag, string page) : HttpMessageHandler
    {
        public string? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Asked = request.RequestUri!.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"tag_name":"{{tag}}","html_url":"{{page}}"}""") });
        }
    }
}
