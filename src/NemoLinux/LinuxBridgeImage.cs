using NemoPc.Core.Ai;
using NemoPc.Core.Homework.Bridge;
using SkiaSharp;

namespace NemoLinux;

internal static class LinuxBridgeImage
{
    private static readonly (int Edge, int Quality)[] Steps = [(1568, 80), (1568, 65), (1280, 65), (1024, 60), (800, 55)];

    public static ImagePart? Shrink(ImagePart original)
    {
        try
        {
            using var input = new MemoryStream(Convert.FromBase64String(original.Base64));
            using var source = SKBitmap.Decode(input);
            if (source is null) return null;
            foreach (var (edge, quality) in Steps)
            {
                var scale = Math.Min(1d, (double)edge / Math.Max(source.Width, source.Height));
                var info = new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)), SKColorType.Rgb888x, SKAlphaType.Opaque);
                using var resized = source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                if (resized is null) continue;
                using var image = SKImage.FromBitmap(resized);
                using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (encoded is null) continue;
                var bytes = encoded.ToArray();
                var base64 = Convert.ToBase64String(bytes);
                if (base64.Length <= PcBridgeProtocol.MaxImageChars) return new ImagePart("image/jpeg", base64);
            }
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
