using System.Collections.Concurrent;
using System.Net;
using OpenCvSharp;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The item pictures as poe.ninja names them: since December 2026 WebP files with whole addresses
// at assets.poe.ninja, before that paths of PNG files below web.poecdn.com. The pictures here are
// made up, the server is a stand-in, nothing goes over the network.
public sealed class IconStoreTests : IDisposable
{
    private const string New = "https://assets.poe.ninja/poe2/items/stackablecurrency/currencymodvalues.webp";
    private const string Old = "/gen/image/abc/0123456789/CurrencyModValues.png";

    private readonly string folder = Directory.CreateTempSubdirectory("poe2pricer-icons-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class PictureServer(byte[] answer) : HttpMessageHandler
    {
        public ConcurrentBag<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(answer) });
        }
    }

    // An orange disc on nothing, 108 × 108 as poe.ninja's. WebP with the lossy compression, as
    // poe.ninja's: without a quality OpenCV writes the other kind.
    private static byte[] Picture(string format, bool alpha = true)
    {
        using var m = new Mat(108, 108, MatType.CV_8UC4, new Scalar(0, 0, 0, 0));
        Cv2.Circle(m, new Point(54, 54), 40, new Scalar(40, 120, 220, 255), -1);
        if (alpha)
            return m.ImEncode(format, Quality);
        using var opaque = m.CvtColor(ColorConversionCodes.BGRA2BGR);
        return opaque.ImEncode(format, Quality);
    }

    private static readonly ImageEncodingParam Quality = new(ImwriteFlags.WebPQuality, 95);

    [Fact]
    public void The_made_up_picture_is_of_the_kind_poe_ninja_serves()
    {
        var file = Picture(".webp");

        Assert.Equal("VP8X", System.Text.Encoding.ASCII.GetString(file, 12, 4));
        Assert.Equal((0x10, 107, 107), (file[20], file[24], file[27]));
    }

    private async Task<PictureServer> Fetch(byte[] answer, string address)
    {
        var server = new PictureServer(answer);
        using var store = new IconStore(folder, handler: server);
        await store.EnsureAsync([("Divine Orb", address)]);
        return server;
    }

    // What the next start of the program finds on disk.
    private void Kept(Action<Mat?> check)
    {
        using var store = new IconStore(folder, fetch: false);
        check(store.Get("Divine Orb"));
    }

    [Theory]
    [InlineData(".webp", New)]
    [InlineData(".png", New)]
    [InlineData(".png", Old)]
    [InlineData(".png", "https://web.poecdn.com" + Old)]
    public async Task A_picture_is_fetched_with_its_colours_and_its_transparency(string format, string address)
    {
        await Fetch(Picture(format), address);

        Kept(m =>
        {
            Assert.NotNull(m);
            Assert.Equal((108, 108, MatType.CV_8UC4), (m.Width, m.Height, m.Type()));
            Assert.Equal(0, m.At<Vec4b>(2, 2).Item3);
            var middle = m.At<Vec4b>(54, 54);
            Assert.Equal(255, middle.Item3);
            Assert.InRange(middle.Item0, 30, 50);
            Assert.InRange(middle.Item1, 110, 130);
            Assert.InRange(middle.Item2, 210, 230);
        });
    }

    // Windows takes some 25 ms to read a WebP picture and less than half of one for a PNG: with
    // 666 of them read when the first stash tab opens, 17 s in every run.
    [Fact]
    public async Task A_WebP_picture_is_kept_as_PNG()
    {
        await Fetch(Picture(".webp"), New);

        Assert.Equal([0x89, 0x50, 0x4E, 0x47], File.ReadAllBytes(Path.Combine(folder, "Divine_Orb.png"))[..4]);
    }

    [Theory]
    [InlineData("https://example.com/poe2/items/a.webp")]
    [InlineData("https://assets.poe.ninja.example.com/a.webp")]
    [InlineData("http://assets.poe.ninja/a.webp")]
    [InlineData("//example.com/a.png")]
    public async Task No_other_server_is_asked(string address)
    {
        var server = await Fetch(Picture(".webp"), address);

        Assert.Empty(server.Asked);
        Kept(Assert.Null);
    }

    public static TheoryData<string, byte[]> Unfit()
    {
        var whole = Picture(".webp");
        byte[] With(int at, byte value)
        {
            var b = whole.ToArray();
            b[at] = value;
            return b;
        }
        return new()
        {
            { "cut off", whole[..^20] },
            { "cut off in the header", whole[..18] },
            { "without transparency", Picture(".webp", alpha: false) },
            { "moving", With(20, (byte)(whole[20] | 0x02)) },
            { "said to be 65644 px wide", With(26, 1) },
            { "no picture", "<html>Not found</html>"u8.ToArray() },
            { "nothing", [] },
        };
    }

    [Theory]
    [MemberData(nameof(Unfit), DisableDiscoveryEnumeration = true)]
    public async Task What_is_no_such_picture_is_not_kept(string what, byte[] answer)
    {
        var server = await Fetch(answer, New);

        Assert.True(server.Asked.Count == 1, what);
        Kept(Assert.Null);
    }
}
