using System.Buffers.Binary;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Poe2Pricer.Core.Market;

// Item art as poe.ninja serves it since December 2026: WebP, where it was PNG before. Each file is
// made a PNG once, when it arrives (IconStore), and only that is kept: Windows takes some 25 ms to
// read a WebP picture and less than half of one for a PNG, and all of them (666 on 22.12.2026) are
// read when the first stash tab opens — 17 s in every run against 0.24 s.
//
// Decoded by Windows, like the PNG files and for the same reason (IconStore.Decode). Its WebP
// decoder is Microsoft's "WebP Image Extension", which Windows 10 and 11 bring along; without it
// the decoder throws, and the item stays without a picture.
public static class WebPicture
{
    private const byte Alpha = 0x10;
    private const byte Animation = 0x02;

    // Where a file in the extended format has its flags and its size (each edge less one, three
    // bytes); the first chunk of the picture itself follows.
    private const int FlagsAt = 20,
        WidthAt = 24,
        HeightAt = 27,
        HeaderLength = 30;

    public static bool Is(ReadOnlySpan<byte> file) => file.Length >= 12 && file[..4].SequenceEqual("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8);

    // null: not a picture of the kind — cut off, moving, without transparency, or larger than
    // IconMaxEdge a side by its own header, which is looked at before any decoder. The kind is the
    // extended format ("VP8X"), the only one of the art and the only one that can have
    // transparency beside the usual lossy compression.
    public static byte[]? ToPng(byte[] file)
    {
        if (!Is(file) || file.Length < HeaderLength || !file.AsSpan(12, 4).SequenceEqual("VP8X"u8))
            return null;
        if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)) + 8L != file.Length)
            return null;
        if ((file[FlagsAt] & (Alpha | Animation)) != Alpha)
            return null;
        int width = Edge(file, WidthAt),
            height = Edge(file, HeightAt);
        if (width > Tuning.Control.IconMaxEdge || height > Tuning.Control.IconMaxEdge)
            return null;
        using var stream = new MemoryStream(file, writable: false);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (frame.PixelWidth != width || frame.PixelHeight != height)
            return null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0)));
        using var png = new MemoryStream();
        encoder.Save(png);
        return png.ToArray();
    }

    private static int Edge(byte[] file, int at) => (file[at] | file[at + 1] << 8 | file[at + 2] << 16) + 1;
}
