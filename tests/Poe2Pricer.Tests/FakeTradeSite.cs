using System.Net;
using System.Text.Json.Nodes;

namespace Poe2Pricer.Tests;

// The trade site as the program's own client (TradeClient) sees it, without the network: every
// search finds three listings at 2, 3 and 4 divine. Every request is counted, of whatever kind.
internal sealed class FakeTradeSite : HttpMessageHandler
{
    private int requests;

    public int Requests => requests;

    // Set: a request whose path holds this is refused, for ten minutes.
    public string? Refuses { get; set; }

    // The last search as it was sent; null: none was.
    public JsonNode? Search { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Interlocked.Increment(ref requests);
        string path = request.RequestUri!.AbsolutePath;
        if (Refuses is { } refused && path.Contains(refused))
            return new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromMinutes(10)) } };
        string answer;
        if (path.Contains("/search/"))
        {
            Search = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token));
            answer = """{"id":"q","total":3,"result":["a","b","c"]}""";
        }
        else if (path.Contains("/fetch/"))
            answer = """{"result":[{"listing":{"price":{"amount":2,"currency":"divine"}}},{"listing":{"price":{"amount":3,"currency":"divine"}}},{"listing":{"price":{"amount":4,"currency":"divine"}}}]}""";
        else
            answer = """{"result":[]}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") };
    }
}
