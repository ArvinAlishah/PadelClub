using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace PadelClub.Services
{
    // هر عکس آپلودی دیکود و دوباره به WebP کدگذاری می‌شود:
    //  - محتوای واقعی عکس بررسی می‌شود (نه فقط پسوند)
    //  - EXIF/GPS و هر متادیتای دیگر حذف می‌شود
    //  - فایل‌های ترکیبی (عکس + کد) از بین می‌روند
    //  - ابعاد و حجم نهایی کوچک می‌شود
    public class FileManager : IFileManager
    {
        private readonly string _rootPath;

        private const long MaxFileSize = 5 * 1024 * 1024;

        // سقف تعداد پیکسل ورودی؛ جلوی «بمب تصویری» را می‌گیرد
        private const long MaxPixels = 40_000_000;

        private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];

        // پوشه‌های مجاز و حداکثر بُعد هر کدام (پیکسل)
        private static readonly Dictionary<string, int> FolderMaxSide = new(StringComparer.Ordinal)
        {
            ["Profiles"] = 512,
            ["Clubs"] = 1920,
            ["Courts"] = 1920,
            ["Listings"] = 1600,
            ["Products"] = 1000,
        };

        private const int WebpQuality = 80;

        public FileManager(IWebHostEnvironment environment)
        {
            _rootPath = Path.Combine(
                environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"),
                "uploads"
            );
        }

        public async Task<string> UploadAsync(IFormFile file, string folder)
        {
            ValidateFolder(folder);
            ValidateFile(file);

            // فایل کامل (حداکثر ۵ مگابایت) در حافظه خوانده می‌شود تا stream قابل بازگشت باشد
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer);
            buffer.Position = 0;

            try
            {
                var info = await Image.IdentifyAsync(buffer);
                if ((long)info.Width * info.Height > MaxPixels)
                    throw new ArgumentException("Image dimensions are too large.");

                buffer.Position = 0;

                // فقط فریم اول (جلوی GIF/WebP متحرک سنگین گرفته می‌شود)
                using var image = await Image.LoadAsync(new DecoderOptions { MaxFrames = 1 }, buffer);

                var maxSide = FolderMaxSide[folder];
                image.Mutate(x =>
                {
                    x.AutoOrient();
                    if (image.Width > maxSide || image.Height > maxSide)
                        x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(maxSide, maxSide) });
                });

                image.Metadata.ExifProfile = null;
                image.Metadata.IccProfile = null;
                image.Metadata.IptcProfile = null;
                image.Metadata.XmpProfile = null;

                var fileName = $"{Guid.NewGuid():N}.webp";
                var folderPath = Path.Combine(_rootPath, folder);
                Directory.CreateDirectory(folderPath);
                var filePath = Path.Combine(folderPath, fileName);

                await using var output = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await image.SaveAsWebpAsync(output, new WebpEncoder { Quality = WebpQuality });

                return $"/uploads/{folder}/{fileName}";
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or ImageFormatException or NotSupportedException)
            {
                throw new ArgumentException("Invalid image file.");
            }
        }

        public async Task<bool> DeleteAsync(string fileUrl)
        {
            if (string.IsNullOrWhiteSpace(fileUrl))
                return false;

            const string prefix = "/uploads/";

            if (!fileUrl.StartsWith(prefix, StringComparison.Ordinal))
                return false;

            var relativePath = fileUrl[prefix.Length..];

            var fullPath = Path.GetFullPath(
                Path.Combine(_rootPath, relativePath.Replace('/', Path.DirectorySeparatorChar))
            );

            var root = Path.GetFullPath(_rootPath) + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!File.Exists(fullPath))
                return false;

            await Task.Run(() => File.Delete(fullPath));

            return true;
        }

        public async Task<string> UpdateAsync(IFormFile newFile, string oldFileUrl, string folder)
        {
            // ابتدا فایل جدید ذخیره می‌شود؛ فقط در صورت موفقیت فایل قبلی حذف می‌شود
            var newFileUrl = await UploadAsync(newFile, folder);

            try
            {
                if (!string.IsNullOrWhiteSpace(oldFileUrl))
                    await DeleteAsync(oldFileUrl);

                return newFileUrl;
            }
            catch
            {
                await DeleteAsync(newFileUrl);
                throw;
            }
        }

        // فقط حجم و پسوند؛ محتوای واقعی هنگام دیکود در UploadAsync بررسی می‌شود
        private static void ValidateFile(IFormFile file)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("File is empty.");

            if (file.Length > MaxFileSize)
                throw new ArgumentException("Maximum file size is 5 MB.");

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
                throw new ArgumentException("File extension is not allowed.");
        }

        // فقط پوشه‌های فهرست سفید پذیرفته می‌شوند (جلوی Path Traversal)
        private static void ValidateFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !FolderMaxSide.ContainsKey(folder))
                throw new ArgumentException("Invalid folder name.");
        }
    }
}
