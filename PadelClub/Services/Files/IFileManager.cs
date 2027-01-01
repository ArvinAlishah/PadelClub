using Microsoft.AspNetCore.Http;

namespace PadelClub.Services
{
    public interface IFileManager
    {
        Task<string> UploadAsync(IFormFile file, string folder);

        Task<bool> DeleteAsync(string fileUrl);

        Task<string> UpdateAsync(
            IFormFile newFile,
            string oldFileUrl,
            string folder
        );

        Task<string> SaveAvatarAsync(IFormFile file, CancellationToken ct = default)
            => UploadAsync(file, "avatars");

        Task<bool> DeleteAvatarAsync(string? avatarUrl)
            => Task.FromResult(false);

        Task<string> SaveIconAsync(IFormFile file, CancellationToken ct = default)
            => UploadAsync(file, "icons");
    }
}
