using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;

namespace Poe2Pricer.Tests;

// How often the program's trade client asks: 25 requests in any five minutes, searches and
// fetches together, and none at all while the site refuses.
public sealed class TradeLimitTests : IDisposable
{
    // A wait passes at once: the time jumps to its end.
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Now += dueTime;
            return System.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    // When each request was sent.
    private sealed class Sent(HttpMessageHandler site, Clock clock) : DelegatingHandler(site)
    {
        public List<DateTimeOffset> At { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            At.Add(clock.Now);
            return base.SendAsync(request, token);
        }
    }

    private readonly Clock clock = new();
    private readonly FakeTradeSite site = new();
    private readonly Sent sent;
    private readonly TradeClient client;

    public TradeLimitTests()
    {
        sent = new Sent(site, clock);
        client = new TradeClient(() => new PriceBook("Standard"), handler: sent, clock: clock);
    }

    public void Dispose()
    {
        client.Dispose();
        sent.Dispose();
    }

    // A new question each time (a repeated one is answered from the cache), after some seconds.
    private Task<TradeAnswer> Ask(int item, int after)
    {
        clock.Now += TimeSpan.FromSeconds(after);
        return client.PriceAsync(new JsonObject { ["query"] = new JsonObject { ["type"] = $"item {item}" } }, "Standard");
    }

    [Fact]
    public async Task At_most_25_requests_in_five_minutes()
    {
        int priced = 0, put = 0;
        var end = clock.Now + TimeSpan.FromHours(1);
        // An hour of a new item every three seconds.
        for (int i = 0; clock.Now < end; i++)
        {
            var answer = await Ask(i, after: 3);
            if (answer.Price is not null)
                priced++;
            else
            {
                put++;
                Assert.Equal(NotAsked.Limit, answer.Why);
                Assert.InRange(answer.RetryIn, TradeClient.MaxWait, TradeClient.TotalPeriod);
            }
        }
        Assert.All(sent.At, last => Assert.InRange(sent.At.Count(t => t <= last && last - t < TradeClient.TotalPeriod), 1, TradeClient.TotalMax));
        // The room there is gets used: twelve items in five minutes, a search and a fetch each.
        Assert.InRange(priced, 12 * 11, 12 * 13);
        Assert.True(put > 0);
    }

    [Theory]
    [InlineData("/search/", 1)]
    [InlineData("/fetch/", 2)]
    public async Task Once_refused_nothing_is_sent_until_the_wait_is_over(string kind, int requests)
    {
        site.Refuses = kind;
        Assert.Equal(NotAsked.Refused, (await Ask(0, after: 0)).Why);
        Assert.Equal(requests, site.Requests);
        for (int i = 1; i < 40; i++)
            Assert.Equal(NotAsked.Limit, (await Ask(i, after: 14)).Why);
        Assert.Equal(requests, site.Requests);

        site.Refuses = null;
        Assert.NotNull((await Ask(99, after: 60)).Price);
    }

    // The site lists tablets with more Gold under this id only (22.12.2026): with the other one
    // of the same words every search came back empty.
    [Fact]
    public void Gold_is_searched_under_the_id_the_site_lists_it_by() =>
        Assert.Equal("explicit.stat_1276056105", TabletMods.All.Single(m => m.Text == "#% increased Gold found in Map").Trade);
}
