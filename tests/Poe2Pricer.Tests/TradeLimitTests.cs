using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;

namespace Poe2Pricer.Tests;

// How often the program's trade client asks: 25 requests at once and then 1.5 a minute, searches
// and fetches together, and none at all while the site refuses.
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
    public async Task At_most_25_requests_at_once_and_then_three_in_two_minutes()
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
                Assert.InRange(answer.RetryIn, TradeClient.MaxWait, TimeSpan.FromMinutes(2));
            }
        }
        // Whatever the stretch: from each request to each later one.
        for (int first = 0; first < sent.At.Count; first++)
            for (int last = first; last < sent.At.Count; last++)
                Assert.True(last - first + 1 <= 25 + 1.5 * (sent.At[last] - sent.At[first]).TotalMinutes + .001, $"{last - first + 1} requests in {(sent.At[last] - sent.At[first]).TotalMinutes:0.0} min");
        // The room there is gets used: twelve items, then one every 80 s, a search and a fetch each.
        Assert.InRange(priced, 12 + 43, 12 + 46);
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

    // The stretches the site refused on 22.12.2026, one request every so many seconds: the budget
    // stops before the site does.
    [Theory]
    [InlineData(27, 2)]
    [InlineData(31, 5)]
    [InlineData(37, 10)]
    public void The_budget_ends_before_the_site_refuses(int refusedAfter, int apart)
    {
        var budget = new RequestBudget(TradeClient.TotalAtOnce, TradeClient.TotalPerMinute);
        int sent = 0;
        for (int i = 0; i < refusedAfter; i++, clock.Now += TimeSpan.FromSeconds(apart))
            if (budget.Wait(clock.Now, 1) == TimeSpan.Zero)
            {
                budget.Sent(clock.Now);
                sent++;
            }
        Assert.InRange(sent, 25, refusedAfter - 1);
    }

    [Fact]
    public void After_a_pause_the_whole_budget_is_there_again_and_no_more()
    {
        var budget = new RequestBudget(TradeClient.TotalAtOnce, TradeClient.TotalPerMinute);
        for (int i = 0; i < 25; i++)
            budget.Sent(clock.Now);
        Assert.Equal(TimeSpan.FromSeconds(80), budget.Wait(clock.Now, 2));
        clock.Now += TimeSpan.FromHours(5);
        Assert.Equal(TimeSpan.Zero, budget.Wait(clock.Now, 25));
        Assert.NotEqual(TimeSpan.Zero, budget.Wait(clock.Now, 26));
    }

    // The site lists tablets with more Gold under this id only (22.12.2026): with the other one
    // of the same words every search came back empty.
    [Fact]
    public void Gold_is_searched_under_the_id_the_site_lists_it_by() =>
        Assert.Equal("explicit.stat_1276056105", TabletMods.All.Single(m => m.Text == "#% increased Gold found in Map").Trade);
}
