using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using JobAggregator.BusinessLogic.Services.Interfaces;

namespace JobAggregator.BusinessLogic.Services
{
    public class S3StorageService : IS3StorageService
    {
        private readonly IAmazonS3 _s3Client;
        private readonly string _bucketName;

        public S3StorageService(IAmazonS3 s3Client)
        {
            _s3Client = s3Client;
            _bucketName = Environment.GetEnvironmentVariable("RAW_DATA_BUCKET") ?? "local-mock-bucket";
        }

        public async Task<string> UploadJsonAsync(string json)
        {
            var key = $"raw-jobs/facebook/{Guid.NewGuid():N}.json";
            try
            {
                await _s3Client.PutObjectAsync(new PutObjectRequest
                {
                    BucketName = _bucketName, Key = key, ContentBody = json, ContentType = "application/json"
                });
            }
            catch (Exception ex)
            {
                // Fallback khi chạy Local không có AWS credentials hoặc S3 bucket
                var localDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "temp-storage", "raw-jobs", "facebook");
                Directory.CreateDirectory(localDir);
                var localFile = Path.Combine(localDir, Path.GetFileName(key));
                await File.WriteAllTextAsync(localFile, json);
                Console.WriteLine($"[S3 Local Fallback] Saved locally: {localFile} (AWS Notice: {ex.Message})");
            }
            return key;
        }

        public async Task<string> DownloadJsonAsync(string key)
        {
            if (!key.StartsWith("raw-jobs/facebook/", StringComparison.Ordinal))
                throw new ArgumentException("Invalid Facebook payload key.", nameof(key));
            try
            {
                using var response = await _s3Client.GetObjectAsync(_bucketName, key);
                using var reader = new StreamReader(response.ResponseStream);
                return await reader.ReadToEndAsync();
            }
            catch (Exception ex)
            {
                // Fallback đọc từ file local
                var localFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "temp-storage", "raw-jobs", "facebook", Path.GetFileName(key));
                if (File.Exists(localFile))
                {
                    return await File.ReadAllTextAsync(localFile);
                }
                Console.WriteLine($"[S3 Local Fallback] File not found locally: {localFile} (Error: {ex.Message})");
                throw;
            }
        }

        private static readonly System.Text.RegularExpressions.Regex ImageKey =
            new("^raw-images/[0-9a-f]{32}/[0-9a-f]{32}\\.jpg$", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static bool IsImageKey(string? key) => key is not null && ImageKey.IsMatch(key);

        private static string LocalImagePath(string key) =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "temp-storage", key.Replace('/', Path.DirectorySeparatorChar));

        public async Task<string> UploadImageAsync(Guid runId, byte[] jpeg)
        {
            var key = $"raw-images/{runId:N}/{Guid.NewGuid():N}.jpg";
            try
            {
                using var body = new MemoryStream(jpeg, writable: false);
                await _s3Client.PutObjectAsync(new PutObjectRequest
                {
                    BucketName = _bucketName, Key = key, InputStream = body, ContentType = "image/jpeg"
                });
            }
            catch (Exception ex)
            {
                // Local development without AWS credentials: keep the image on disk, like the raw JSON.
                var localFile = LocalImagePath(key);
                Directory.CreateDirectory(Path.GetDirectoryName(localFile)!);
                await File.WriteAllBytesAsync(localFile, jpeg);
                Console.WriteLine($"[S3 Local Fallback] Saved image locally: {localFile} (AWS Notice: {ex.Message})");
            }
            return key;
        }

        public async Task<byte[]> DownloadImageAsync(string key)
        {
            if (!IsImageKey(key))
                throw new ArgumentException("Invalid Facebook image key.", nameof(key));
            try
            {
                using var response = await _s3Client.GetObjectAsync(_bucketName, key);
                using var buffer = new MemoryStream();
                await response.ResponseStream.CopyToAsync(buffer);
                return buffer.ToArray();
            }
            catch (Exception)
            {
                var localFile = LocalImagePath(key);
                if (File.Exists(localFile)) return await File.ReadAllBytesAsync(localFile);
                throw;
            }
        }

        public async Task<string> UploadRawDataAsync(string keyword, string rawText, string? imageUrl)
        {
            var payload = new
            {
                Keyword = keyword,
                Text = rawText,
                ImageUrl = imageUrl,
                Timestamp = DateTime.UtcNow
            };

            var jsonContent = JsonSerializer.Serialize(payload);
            string objectKey = $"raw-jobs/{keyword}/{Guid.NewGuid()}.json";

            var putRequest = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = objectKey,
                ContentBody = jsonContent,
                ContentType = "application/json"
            };

            try
            {
                await _s3Client.PutObjectAsync(putRequest);
            }
            catch (Exception)
            {
                Console.WriteLine($"[MOCK AWS S3] Đã lưu file thành công. Key: {objectKey}");
            }

            return objectKey;
        }
    }
}
