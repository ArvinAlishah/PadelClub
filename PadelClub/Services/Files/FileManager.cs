using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SkiaSharp;
using System.Security.Cryptography;
using System.Xml.Linq;
using static System.Net.Mime.MediaTypeNames;

namespace PadelClub.Services
{
    public class FileManager : IFileManager
    {
        private readonly string _rootPath;

        private const long MaxFileSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        [
            ".jpg",
            ".jpeg",
            ".png",
            ".webp"
        ];

        public FileManager(IWebHostEnvironment environment)
        {
            _rootPath = Path.Combine(
                environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"),
                "uploads"
            );
        }

        public async Task<string> UploadAsync(
            IFormFile file,
            string folder)
        {
            ValidateFile(file);
            ValidateFolder(folder);

            // همه‌ی عکس‌ها WebP ذخیره می‌شوند: کوچک‌تر، با جهت درست و بدون اطلاعات مخفی (مثل موقعیت مکانی)
            byte[] webp = ConvertToWebp(file);

            string fileName = $"{Guid.NewGuid():N}.webp";

            string folderPath = Path.Combine(_rootPath, folder);

            Directory.CreateDirectory(folderPath);

            await File.WriteAllBytesAsync(Path.Combine(folderPath, fileName), webp);

            return $"/uploads/{folder}/{fileName}";
        }

        public async Task<bool> DeleteAsync(string fileUrl)
        {
            if (string.IsNullOrWhiteSpace(fileUrl))
                return false;

            string prefix = "/uploads/";

            if (!fileUrl.StartsWith(prefix, StringComparison.Ordinal))
                return false;

            string relativePath = fileUrl[prefix.Length..];

            string fullPath = Path.GetFullPath(
                Path.Combine(_rootPath, relativePath.Replace('/', Path.DirectorySeparatorChar))
            );

            string root = Path.GetFullPath(_rootPath) + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!File.Exists(fullPath))
                return false;

            await Task.Run(() => File.Delete(fullPath));

            return true;
        }

        public async Task<string> UpdateAsync(
            IFormFile newFile,
            string oldFileUrl,
            string folder)
        {
            // ابتدا فایل جدید را ذخیره می‌کنیم.
            string newFileUrl = await UploadAsync(newFile, folder);

            try
            {
                // بعد از ذخیره موفق فایل جدید، فایل قبلی حذف می‌شود.
                if (!string.IsNullOrWhiteSpace(oldFileUrl))
                    await DeleteAsync(oldFileUrl);

                return newFileUrl;
            }
            catch
            {
                // اگر حذف فایل قبلی با خطا مواجه شد،
                // فایل جدید را هم پاک می‌کنیم.
                await DeleteAsync(newFileUrl);
                throw;
            }
        }

        private const int MaxSide = 2000;
        private const long MaxPixels = 40_000_000;

        private static byte[] ConvertToWebp(IFormFile file)
        {
            using var input = file.OpenReadStream();
            using var data = SKData.Create(input);
            using var codec = SKCodec.Create(data) ?? throw new ArgumentException("Invalid image file.");

            // ابعاد قبل از باز کردن کامل بررسی می‌شود تا عکس بسیار بزرگ حافظه را پر نکند
            if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
                throw new ArgumentException("Image dimensions are too large.");

            using var bitmap = SKBitmap.Decode(codec) ?? throw new ArgumentException("Invalid image file.");
            using var image = SKImage.FromBitmap(bitmap);

            float w = bitmap.Width, h = bitmap.Height;

            // عکس موبایل معمولاً جهت را جداگانه (EXIF) نگه می‌دارد
            var origin = codec.EncodedOrigin;
            var orient = origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
                _ => SKMatrix.CreateIdentity()
            };
            bool rotated = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

            float scale = Math.Min(1f, MaxSide / Math.Max(w, h));
            int width = Math.Max(1, (int)((rotated ? h : w) * scale));
            int height = Math.Max(1, (int)((rotated ? w : h) * scale));

            using var surface = SKSurface.Create(new SKImageInfo(width, height))
                ?? throw new ArgumentException("Invalid image file.");
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.SetMatrix(SKMatrix.Concat(SKMatrix.CreateScale(scale, scale), orient));
            surface.Canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            using var snapshot = surface.Snapshot();
            using var encoded = snapshot.Encode(SKEncodedImageFormat.Webp, 82);
            return encoded.ToArray();
        }

        private static void ValidateFile(IFormFile file)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("File is empty.");

            if (file.Length > MaxFileSize)
                throw new ArgumentException("Maximum file size is 5 MB.");

            string extension = Path.GetExtension(file.FileName)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
                throw new ArgumentException("File extension is not allowed.");

            // بررسی محتوای واقعی تصویر از روی امضای فایل (magic bytes)
            using var stream = file.OpenReadStream();

            string detectedExtension = DetectImageExtension(stream)
                ?? throw new ArgumentException("Invalid image file.");

            if (extension == ".jpeg")
                extension = ".jpg";

            if (extension != detectedExtension)
                throw new ArgumentException("File content does not match extension.");
        }

        private static string? DetectImageExtension(Stream stream)
        {
            Span<byte> header = stackalloc byte[12];
            int length = 0;
            while (length < header.Length)
            {
                int read = stream.Read(header[length..]);
                if (read == 0)
                    break;
                length += read;
            }

            ReadOnlySpan<byte> bytes = header[..length];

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

        private static void ValidateFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                throw new ArgumentException("Folder is required.");

            if (folder.Contains("..") ||
                folder.Contains('/') ||
                folder.Contains('\\') ||
                folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException("Invalid folder name.");
            }
        }
    }
}