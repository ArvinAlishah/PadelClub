using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using PadelClub.Common;

namespace PadelClub.Services
{
    public class FileManager : IFileManager
    {
        private readonly string _rootPath;
        private readonly long _maxIconBytes;

        private const long MaxFileSize = 5 * 1024 * 1024;
        private const long MaxAvatarOutputSize = 2 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        [
            ".jpg",
            ".jpeg",
            ".png",
            ".webp"
        ];

        private static readonly string[] AllowedIconExtensions =
        [
            ".svg",
            ".png",
            ".webp"
        ];

        private static readonly Dictionary<string, string[]> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = ["image/jpeg", "image/jpg", "image/pjpeg"],
            [".png"] = ["image/png"],
            [".webp"] = ["image/webp"],
            [".svg"] = ["image/svg+xml"]
        };

        public FileManager(IWebHostEnvironment environment, IConfiguration? configuration = null)
        {
            _rootPath = Path.Combine(
                environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"),
                "uploads"
            );
            _maxIconBytes = configuration?.GetValue<long?>("Uploads:MaxIconBytes") ?? 512 * 1024;
        }

        public async Task<string> UploadAsync(
            IFormFile file,
            string folder)
        {
            ValidateFile(file);
            ValidateFolder(folder);

            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            string fileName = $"{Guid.NewGuid():N}{extension}";

            string folderPath = Path.Combine(_rootPath, folder);

            Directory.CreateDirectory(folderPath);

            string filePath = Path.Combine(folderPath, fileName);

            await using (var stream = new FileStream(
                filePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                await file.CopyToAsync(stream);
            }

            return $"/uploads/{folder}/{fileName}";
        }

        public async Task<bool> DeleteAsync(string fileUrl)
        {
            if (string.IsNullOrWhiteSpace(fileUrl))
                return false;

            string prefix = "/uploads/";

            string sanitizedUrl = AvatarUrls.StripVersion(fileUrl) ?? fileUrl;

            if (!sanitizedUrl.StartsWith(prefix, StringComparison.Ordinal))
                return false;

            string relativePath = sanitizedUrl[prefix.Length..];

            if (relativePath.Contains("..") || relativePath.Contains('\\'))
                return false;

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

        public async Task<string> SaveAvatarAsync(IFormFile file, CancellationToken ct = default)
        {
            if (file is null || file.Length == 0)
                throw new ArgumentException("فایلی انتخاب نشده است");

            if (file.Length > MaxFileSize)
                throw new ArgumentException("حجم تصویر نباید بیشتر از ۵ مگابایت باشد");

            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension))
                throw new ArgumentException("فرمت تصویر باید JPG، PNG یا WebP باشد");

            if (extension == ".jpeg")
                extension = ".jpg";

            ValidateMime(file.ContentType, extension, "نوع فایل تصویر معتبر نیست");

            byte[] bytes = await ReadBytesAsync(file, MaxFileSize, ct);
            string? detected = ImageProcessingService.DetectImageExtension(bytes);
            if (detected is null || detected != extension)
                throw new ArgumentException("محتوای فایل با فرمت تصویر هم‌خوانی ندارد");

            ProcessedAvatar processed;
            try
            {
                using var input = new MemoryStream(bytes, writable: false);
                processed = ImageProcessingService.ProcessAvatar(input, extension);
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception)
            {
                throw new ArgumentException("فایل تصویر معتبر نیست یا آسیب‌دیده است");
            }

            if (processed.Bytes.Length > MaxAvatarOutputSize)
                throw new ArgumentException("حجم تصویر پردازش‌شده بیش از حد مجاز است");

            string folderPath = Path.Combine(_rootPath, "avatars");
            Directory.CreateDirectory(folderPath);

            string fileName = $"{Guid.NewGuid():N}{processed.Extension}";
            string filePath = Path.Combine(folderPath, fileName);
            await File.WriteAllBytesAsync(filePath, processed.Bytes, ct);

            return $"/uploads/avatars/{fileName}";
        }

        public Task<bool> DeleteAvatarAsync(string? avatarUrl)
        {
            if (string.IsNullOrWhiteSpace(avatarUrl))
                return Task.FromResult(false);

            string? sanitizedUrl = AvatarUrls.StripVersion(avatarUrl);
            const string prefix = "/uploads/avatars/";
            if (sanitizedUrl is null || !sanitizedUrl.StartsWith(prefix, StringComparison.Ordinal))
                return Task.FromResult(false);

            string fileName = sanitizedUrl[prefix.Length..];
            if (string.IsNullOrWhiteSpace(fileName) ||
                fileName != Path.GetFileName(fileName) ||
                fileName.Contains("..") ||
                fileName.IndexOfAny(['/', '\\', '\0']) >= 0)
                return Task.FromResult(false);

            string avatarsRoot = Path.GetFullPath(Path.Combine(_rootPath, "avatars"));
            string fullPath = Path.GetFullPath(Path.Combine(avatarsRoot, fileName));
            string rootPrefix = avatarsRoot + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(false);

            if (!File.Exists(fullPath))
                return Task.FromResult(false);

            var attributes = File.GetAttributes(fullPath);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                return Task.FromResult(false);

            File.Delete(fullPath);
            return Task.FromResult(true);
        }

        public async Task<string> SaveIconAsync(IFormFile file, CancellationToken ct = default)
        {
            if (file is null || file.Length == 0)
                throw new ArgumentException("فایلی انتخاب نشده است");

            if (file.Length > _maxIconBytes)
                throw new ArgumentException("حجم فایل آیکون نباید بیشتر از ۵۱۲ کیلوبایت باشد");

            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedIconExtensions.Contains(extension))
                throw new ArgumentException("فرمت آیکون باید SVG، PNG یا WebP باشد");

            ValidateMime(file.ContentType, extension, "نوع فایل آیکون معتبر نیست");

            byte[] bytes = await ReadBytesAsync(file, _maxIconBytes, ct);
            byte[] output;

            if (extension == ".svg")
            {
                if (bytes.Any(b => b == 0))
                    throw new ArgumentException("فایل SVG معتبر نیست");

                string svgText;
                try
                {
                    svgText = new UTF8Encoding(false, true).GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    throw new ArgumentException("فایل SVG معتبر نیست");
                }

                output = SvgSanitizer.Sanitize(svgText, (int)_maxIconBytes);
            }
            else
            {
                string? detected = ImageProcessingService.DetectImageExtension(bytes);
                if (detected != extension)
                    throw new ArgumentException("محتوای فایل با فرمت آیکون هم‌خوانی ندارد");

                output = bytes;
            }

            string folderPath = Path.Combine(_rootPath, "icons");
            Directory.CreateDirectory(folderPath);

            string fileName = $"{Guid.NewGuid():N}{extension}";
            string filePath = Path.Combine(folderPath, fileName);
            await File.WriteAllBytesAsync(filePath, output, ct);

            return $"/uploads/icons/{fileName}";
        }

        private static async Task<byte[]> ReadBytesAsync(IFormFile file, long maxBytes, CancellationToken ct)
        {
            using var stream = new MemoryStream(file.Length > 0 ? (int)Math.Min(file.Length, int.MaxValue) : 0);
            await file.CopyToAsync(stream, ct);
            if (stream.Length > maxBytes)
                throw new ArgumentException("حجم فایل بیش از حد مجاز است");
            return stream.ToArray();
        }

        private static void ValidateMime(string? contentType, string extension, string errorMessage)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                throw new ArgumentException(errorMessage);

            var mime = contentType.Split(';', 2)[0].Trim();
            if (!MimeTypes.TryGetValue(extension, out var allowed) ||
                !allowed.Contains(mime, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException(errorMessage);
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

            return ImageProcessingService.DetectImageExtension(header[..length]);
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
