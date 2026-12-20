using System.Threading.Tasks;

namespace JobAggregator.BusinessLogic.Services.Interfaces
{
    public interface IS3StorageService
    {
        // Hàm lưu dữ liệu thô lên Amazon S3 và trả về Object Key (địa chỉ file)
        Task<string> UploadJsonAsync(string json);
        Task<string> DownloadJsonAsync(string key);
        Task<string> UploadRawDataAsync(string keyword, string rawText, string? imageUrl);

        /// <summary>Stores a prepared JPEG of a post image under <c>raw-images/{run}/{id}.jpg</c> and returns its key.</summary>
        Task<string> UploadImageAsync(Guid runId, byte[] jpeg) => throw new NotSupportedException();

        /// <summary>Reads an image stored by <see cref="UploadImageAsync"/>. Only keys of that exact shape are accepted.</summary>
        Task<byte[]> DownloadImageAsync(string key) => throw new NotSupportedException();
    }
}
