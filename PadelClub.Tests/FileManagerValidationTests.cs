using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

// آزمون واحد FileManager واقعی: فایل قلابی با پسوند تصویری باید با اعتبارسنجی بایت‌های ابتدایی رد شود
public class FileManagerValidationTests
{
    private sealed class TempEnv : IWebHostEnvironment
    {
        public TempEnv(string root)
        {
            ContentRootPath = root;
            WebRootPath = Path.Combine(root, "wwwroot");
            ApplicationName = "PadelClub.Tests";
            EnvironmentName = "Development";
            ContentRootFileProvider = new NullFileProvider();
            WebRootFileProvider = new NullFileProvider();
        }

        public string ApplicationName { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IFormFile FormFile(byte[] bytes, string name, string contentType)
        => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "Image", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };

    [Fact]
    public async Task UploadAsync_rejects_plain_text_disguised_as_jpg()
    {
        var root = Path.Combine(Path.GetTempPath(), "fixeh-fm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            var fm = new FileManager(new TempEnv(root), new ConfigurationBuilder().Build());

            var disguised = FormFile(
                "this is a plain text file, not an image at all"u8.ToArray(),
                "photo.jpg",
                "image/jpeg");

            await Assert.ThrowsAsync<ArgumentException>(() => fm.UploadAsync(disguised, "posts"));

            // هیچ فایلی روی دیسک نوشته نشده باشد
            var dir = Path.Combine(root, "wwwroot", "uploads", "posts");
            Assert.False(Directory.Exists(dir) && Directory.GetFiles(dir).Length > 0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task UploadAsync_accepts_real_png_bytes()
    {
        var root = Path.Combine(Path.GetTempPath(), "fixeh-fm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            var fm = new FileManager(new TempEnv(root), new ConfigurationBuilder().Build());

            // امضای PNG واقعی
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
            var real = FormFile(png, "real.png", "image/png");

            var url = await fm.UploadAsync(real, "posts");

            Assert.StartsWith("/uploads/posts/", url);
            var written = Path.Combine(root, "wwwroot", url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(written));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
