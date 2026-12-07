using System.Windows;
using System.Windows.Media.Imaging;

namespace CommandOrbit.UI;

internal sealed record DecodedImage(BitmapSource Preview, int Width, int Height, string Format, byte[] Data);

internal static class ImageData
{
    private const long MaxPixels = 64_000_000;

    private const int PreviewWidth = 1280;

    public static DecodedImage? TryDecode(byte[] data)
    {
        try
        {
            var (decoder, frame) = Open(data, BitmapCacheOption.None);
            int width = frame.PixelWidth, height = frame.PixelHeight;

            if(width <= 0 || height <= 0 || (long)width * height > MaxPixels) return null;

            var preview = new BitmapImage();
            preview.BeginInit();
            preview.StreamSource = new MemoryStream(data, writable: false);
            preview.CacheOption = BitmapCacheOption.OnLoad;
            preview.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;

            if(width > PreviewWidth) preview.DecodePixelWidth = PreviewWidth;

            preview.EndInit();
            preview.Freeze();

            return new DecodedImage(preview, width, height, FormatName(decoder), data);
        }
        catch(Exception ex) when(ex is NotSupportedException or FileFormatException or ArgumentException
                                       or InvalidOperationException or IOException or OverflowException
                                       or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public static DataObject? TryCreateClipboardData(byte[] data)
    {
        try
        {
            var (decoder, frame) = Open(data, BitmapCacheOption.OnLoad);

            if((long)frame.PixelWidth * frame.PixelHeight > MaxPixels) return null;

            frame.Freeze();

            byte[] png = FormatName(decoder) == "PNG" ? data : EncodePng(frame);
            var obj = new DataObject();

            obj.SetData(DataFormats.Dib, CreateDib(frame), autoConvert: false);
            obj.SetData("PNG", new MemoryStream(png, writable: false), autoConvert: false);
            return obj;
        }
        catch(Exception ex) when(ex is NotSupportedException or FileFormatException or ArgumentException
                                       or InvalidOperationException or IOException or OverflowException
                                       or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static (BitmapDecoder, BitmapFrame) Open(byte[] data, BitmapCacheOption cache)
    {
        var decoder = BitmapDecoder.Create(new MemoryStream(data, writable: false),
            BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, cache);

        if(decoder.Frames.Count == 0) throw new NotSupportedException("No frames.");

        return (decoder, decoder.Frames[0]);
    }

    private static string FormatName(BitmapDecoder decoder) => decoder switch
    {
        PngBitmapDecoder => "PNG",
        JpegBitmapDecoder => "JPEG",
        GifBitmapDecoder => "GIF",
        BmpBitmapDecoder => "BMP",
        TiffBitmapDecoder => "TIFF",
        IconBitmapDecoder => "ICO",
        _ => decoder.CodecInfo?.FileExtensions?.Split(',')[0].TrimStart('.').ToUpperInvariant() is { Length: > 0 } ext
            ? ext : "image",
    };

    private static MemoryStream CreateDib(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        bgra.CopyPixels(pixels, stride, 0);

        for(int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];

            if(a == 255) continue;

            for(int c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * a + 255 * (255 - a) + 127) / 255);

            pixels[i + 3] = 255;
        }

        var ms = new MemoryStream(40 + pixels.Length);

        using(var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            w.Write(40);
            w.Write(width);
            w.Write(height);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(0);
            w.Write(pixels.Length);
            w.Write(3780); w.Write(3780);
            w.Write(0); w.Write(0);

            for(int y = height - 1; y >= 0; y--) w.Write(pixels, y * stride, stride);
        }

        ms.Position = 0;
        return ms;
    }

    private static byte[] EncodePng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    internal static string SelfTest()
    {
        var fails = new List<string>();

        var pixels = new byte[3 * 2 * 4];

        for(int i = 0; i < pixels.Length; i += 4) { pixels[i] = 200; pixels[i + 3] = (byte)(i * 10); }

        var source = BitmapSource.Create(3, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 3 * 4);
        byte[] png = EncodePng(source);

        var img = TryDecode(png);

        if(img is not { Width: 3, Height: 2, Format: "PNG" } || !img.Preview.IsFrozen)
            fails.Add($"png gave {img?.Width}x{img?.Height} {img?.Format}");

        var bmpEncoder = new BmpBitmapEncoder();
        bmpEncoder.Frames.Add(BitmapFrame.Create(source));

        using(var ms = new MemoryStream())
        {
            bmpEncoder.Save(ms);
            var bmp = TryDecode(ms.ToArray());

            if(bmp is not { Format: "BMP" }) fails.Add($"bmp gave {bmp?.Format}");

            var clip = TryCreateClipboardData(ms.ToArray());

            if(clip?.GetData("PNG") is not MemoryStream { Length: > 8 }
                || clip.GetData(DataFormats.Dib) is not MemoryStream { Length: 40 + 3 * 2 * 4 })
                fails.Add("bmp clipboard data incomplete");
        }

        if(TryDecode("Hello, not an image"u8.ToArray()) is not null) fails.Add("text decoded as an image");

        if(TryDecode([]) is not null) fails.Add("empty decoded as an image");

        byte[] huge = (byte[])png.Clone();
        WriteBigEndian(huge, 16, 100_000);
        WriteBigEndian(huge, 20, 100_000);
        WriteBigEndian(huge, 29, (int)Crc32(huge.AsSpan(12, 17)));

        if(TryDecode(huge) is not null) fails.Add("oversized image accepted");

        if(TryCreateClipboardData(png)?.GetData("PNG") is not MemoryStream { Length: var len } || len != png.Length)
            fails.Add("png clipboard data isn't the original bytes");

        return fails.Count == 0
            ? "PASS  Images (decode, formats, size limit, clipboard data)\n"
            : $"FAIL  Images: {string.Join("; ", fails)}\n";
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;

        foreach(byte b in bytes)
        {
            crc ^= b;

            for(int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320 & (uint)-(int)(crc & 1));
        }

        return ~crc;
    }

    private static void WriteBigEndian(byte[] b, int at, int value)
    {
        b[at] = (byte)(value >> 24); b[at + 1] = (byte)(value >> 16); b[at + 2] = (byte)(value >> 8); b[at + 3] = (byte)value;
    }
}
