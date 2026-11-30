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
    }
}