using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Security.Cryptography;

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