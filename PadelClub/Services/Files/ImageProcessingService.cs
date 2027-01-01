using SkiaSharp;

namespace PadelClub.Services;

public sealed record ProcessedAvatar(byte[] Bytes, string Extension);

public static class ImageProcessingService
{
    public const int AvatarSize = 512;
    public const int MaxSourceDimension = 6000;
    public const long MaxSourcePixels = 25_000_000;
    public const long MaxOutputBytes = 2 * 1024 * 1024;

    public static string? DetectImageExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";

        ReadOnlySpan<byte> pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (bytes.Length >= pngSignature.Length && bytes[..pngSignature.Length].SequenceEqual(pngSignature))
            return ".png";

        if (bytes.Length >= 12 &&
            bytes[..4].SequenceEqual("RIFF"u8) &&
            bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
            return ".webp";

        return null;
    }

    public static ProcessedAvatar ProcessAvatar(Stream source, string detectedExtension)
    {
        if (!source.CanSeek)
            throw new ArgumentException("فایل تصویر قابل خواندن نیست");

        source.Position = 0;
        using var codec = SKCodec.Create(source);
        if (codec is null)
            throw new ArgumentException("فایل تصویر معتبر نیست یا آسیب‌دیده است");

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0)
            throw new ArgumentException("فایل تصویر معتبر نیست");

        if (info.Width > MaxSourceDimension || info.Height > MaxSourceDimension ||
            (long)info.Width * info.Height > MaxSourcePixels)
            throw new ArgumentException("ابعاد تصویر بسیار بزرگ است");

        if (codec.FrameCount > 1)
            throw new ArgumentException("تصاویر متحرک مجاز نیستند");

        var origin = codec.EncodedOrigin;

        source.Position = 0;
        using var decoded = SKBitmap.Decode(source);
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0)
            throw new ArgumentException("فایل تصویر معتبر نیست یا آسیب‌دیده است");

        if (decoded.Width > MaxSourceDimension || decoded.Height > MaxSourceDimension ||
            (long)decoded.Width * decoded.Height > MaxSourcePixels)
            throw new ArgumentException("ابعاد تصویر بسیار بزرگ است");

        using var oriented = ApplyOrientation(decoded, origin);
        return CropAndEncode(oriented);
    }

    public static SKBitmap ApplyOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        int width = source.Width;
        int height = source.Height;

        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        int destWidth = swap ? height : width;
        int destHeight = swap ? width : height;

        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
            _ => SKMatrix.Identity
        };

        var target = new SKBitmap(new SKImageInfo(destWidth, destHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.White);
        canvas.SetMatrix(matrix);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawBitmap(
            source,
            0,
            0,
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
            paint);
        canvas.Flush();
        return target;
    }

    private static ProcessedAvatar CropAndEncode(SKBitmap oriented)
    {
        int side = Math.Min(oriented.Width, oriented.Height);
        if (side <= 0)
            throw new ArgumentException("فایل تصویر معتبر نیست");

        float sourceX = (oriented.Width - side) / 2f;
        float sourceY = (oriented.Height - side) / 2f;

        using var target = new SKBitmap(new SKImageInfo(AvatarSize, AvatarSize, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(target))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.DrawBitmap(
                oriented,
                new SKRect(sourceX, sourceY, sourceX + side, sourceY + side),
                new SKRect(0, 0, AvatarSize, AvatarSize),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
                paint);
            canvas.Flush();
        }

        using var image = SKImage.FromBitmap(target);
        using var webp = image.Encode(SKEncodedImageFormat.Webp, 85);
        if (webp is not null && webp.Size <= MaxOutputBytes)
            return new ProcessedAvatar(webp.ToArray(), ".webp");

        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        if (jpeg is not null && jpeg.Size <= MaxOutputBytes)
            return new ProcessedAvatar(jpeg.ToArray(), ".jpg");

        throw new ArgumentException("حجم تصویر پردازش‌شده بیش از حد مجاز است");
    }
}
