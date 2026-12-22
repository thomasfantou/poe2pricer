using System.Net;

namespace Poe2Pricer.Tests;

// The trade site as the program's own client (TradeClient) sees it, without the network: every
// search finds three listings at 2, 3 and 4 divine. Every request is counted, of whatever kind.
internal sealed class FakeTradeSite : HttpMessageHandler
{
    private int requests;

    public int Requests => requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Interlocked.Increment(ref requests);
        string path = request.RequestUri!.AbsolutePath;
        string answer;
        if (path.Contains("/search/"))
            answer = """{"id":"q","total":3,"result":["a","b","c"]}""";
        else if (path.Contains("/fetch/"))
            answer = """{"result":[{"listing":{"price":{"amount":2,"currency":"divine"}}},{"listing":{"price":{"amount":3,"currency":"divine"}}},{"listing":{"price":{"amount":4,"currency":"divine"}}}]}""";
        else
            answer = """{"result":[]}""";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") });
    }
}
