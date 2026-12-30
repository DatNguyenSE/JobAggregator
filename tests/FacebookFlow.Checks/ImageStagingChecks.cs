using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Scraping;
using JobAggregator.Infrastructure.Storage;
using JobAggregator.Infrastructure.Ai;

/// <summary>
/// Vision images are downloaded and stored when a Facebook group is read, and read back when the posts are processed.
/// Everything is faked (HTTP, S3, Bedrock); no network call is made and no database is needed.
/// </summary>
static class ImageStagingChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    const string Cdn = "https://scontent.xx.fbcdn.net/";
    static FacebookRawPost Post(string id, int images, string text = "Tuyển gấp, xem ảnh", string host = Cdn) => new()
    {
        ExternalId = id, SourceUrl = "https://www.facebook.com/groups/1/posts/" + id, Text = text, PostedDate = "2026-09-01T00:00:00Z",
        ImageUrls = Enumerable.Range(0, images).Select(i => $"{host}{id}-{i}.jpg").ToList(),
    };
    static string Raw(params FacebookRawPost[] posts) =>
        JsonSerializer.Serialize(new FacebookPostBatch { SourceItemCount = posts.Length, Posts = posts.ToList() });
    static FacebookPostBatch Read(string json) => JsonSerializer.Deserialize<FacebookPostBatch>(json)!;

    public static async Task RunAsync()
    {
        await StagingAsync();
        await ExtractionAsync();
        await StorageAsync();
        Console.WriteLine($"PASS: {checks} image staging checks; fake HTTP, S3 and Bedrock, no network.");
    }

    static async Task StagingAsync()
    {
        var run = Guid.NewGuid();
        var storage = new MemoryImageStorage();
        var handler = new CountingImageHandler();
        using var http = new HttpClient(handler);
        var rich = Post("rich", 1, new string('x', 160) + " lương và yêu cầu");
        var tooMany = Post("many", 21);
        var foreign = Post("foreign", 1, host: "https://example.com/");
        var staged = Read(await new FacebookImageStager(storage, http).StageAsync(
            Raw(Post("a", 2), rich, tooMany, foreign), run));
        var a = staged.Posts.Single(post => post.ExternalId == "a");
        Check(a.ImageKeys.Count == 2 && a.ImageKeys.All(S3StorageService.IsImageKey) && a.ImageKeys.All(key => key.Contains(run.ToString("N"))),
            "A vision post gets one storage key per image, under its run");
        Check(storage.Images.Count == 2 && handler.Requests == 2 && storage.Images.Values.All(bytes => bytes.Length > 100),
            "Only the vision post's images were downloaded and stored");
        Check(staged.Posts.Where(post => post.ExternalId != "a").All(post => post.ImageKeys.Count == 0),
            "Posts with enough text, more than 20 images or a non-Facebook host are left alone");
        Check(a.ImageUrls.Count == 2 && a.Text == "Tuyển gấp, xem ảnh" && staged.SourceItemCount == 4 && staged.Posts.Count == 4,
            "The rest of the batch (URLs, text, counts) is unchanged");

        var again = Read(await new FacebookImageStager(storage, http).StageAsync(JsonSerializer.Serialize(staged), run));
        Check(handler.Requests == 2 && again.Posts.Single(post => post.ExternalId == "a").ImageKeys.SequenceEqual(a.ImageKeys),
            "Staging twice does not download again");

        var mixedHandler = new CountingImageHandler { FailWhen = uri => uri.AbsoluteUri.Contains("bad") };
        using var mixedHttp = new HttpClient(mixedHandler);
        var mixedStorage = new MemoryImageStorage();
        var mixed = Read(await new FacebookImageStager(mixedStorage, mixedHttp).StageAsync(
            Raw(Post("bad", 2), Post("good", 1)), run));
        Check(mixed.Posts.Single(post => post.ExternalId == "bad").ImageKeys.Count == 0 &&
              mixed.Posts.Single(post => post.ExternalId == "good").ImageKeys.Count == 1,
            "A post whose image fails stays on URLs while other posts are staged");

        var failingStorage = new MemoryImageStorage { FailWrites = true };
        var notStored = Read(await new FacebookImageStager(failingStorage, http).StageAsync(Raw(Post("w", 1)), run));
        Check(notStored.Posts.Single().ImageKeys.Count == 0, "A storage failure never fails the fetch");

        var none = Read(await new FacebookImageStager(new MemoryImageStorage(), http, TimeSpan.Zero).StageAsync(Raw(Post("late", 1)), run));
        Check(none.Posts.Single().ImageKeys.Count == 0, "An exhausted time budget stages nothing");

        Check(await new FacebookImageStager(storage, http).StageAsync("not json", run) == "not json",
            "Unreadable raw data is passed through untouched");
    }

    static async Task ExtractionAsync()
    {
        var run = Guid.NewGuid();
        var storage = new MemoryImageStorage();
        var stagingHandler = new CountingImageHandler();
        using var stagingHttp = new HttpClient(stagingHandler);
        var batch = Read(await new FacebookImageStager(storage, stagingHttp).StageAsync(Raw(Post("one", 1)), run));
        var post = batch.Posts.Single();

        var offline = new CountingImageHandler { FailWhen = _ => true };
        using var offlineHttp = new HttpClient(offline);
        using var bedrock = new FakeBedrock { ExpectImage = true };
        var jobs = await new FacebookJobExtractor(new BedrockLanguageModel(bedrock), new FacebookImageLoader(offlineHttp), storage).ExtractAsync(new() { Posts = [post] }, new());
        Check(jobs.Count == 1 && offline.Requests == 0 && bedrock.Calls == 1,
            "Staged images reach the model without any internet request");

        var fallback = new CountingImageHandler();
        using var fallbackHttp = new HttpClient(fallback);
        using var bedrock2 = new FakeBedrock { ExpectImage = true };
        var unreadable = new MemoryImageStorage { FailReads = true };
        jobs = await new FacebookJobExtractor(new BedrockLanguageModel(bedrock2), new FacebookImageLoader(fallbackHttp), unreadable).ExtractAsync(new() { Posts = [post] }, new());
        Check(jobs.Count == 1 && fallback.Requests == 1, "Unreadable staged images fall back to the original URL");

        var oldHandler = new CountingImageHandler();
        using var oldHttp = new HttpClient(oldHandler);
        using var bedrock3 = new FakeBedrock { ExpectImage = true };
        var oldRaw = Read("{\"Kind\":\"facebook-group-posts\",\"Posts\":[{\"ExternalId\":\"old\",\"SourceUrl\":\"https://www.facebook.com/groups/1/posts/old\"," +
                          "\"Text\":\"Xem ảnh\",\"PostedDate\":\"2026-09-01T00:00:00Z\",\"ImageUrls\":[\"" + Cdn + "old.jpg\"]}]}").Posts.Single();
        Check(oldRaw.ImageKeys.Count == 0, "Raw data saved before this change still reads, with no image keys");
        jobs = await new FacebookJobExtractor(new BedrockLanguageModel(bedrock3), new FacebookImageLoader(oldHttp), storage).ExtractAsync(new() { Posts = [oldRaw] }, new());
        Check(jobs.Count == 1 && oldHandler.Requests == 1, "Older raw data keeps using the original URLs");

        var mismatch = Post("mismatch", 1);
        mismatch.ImageKeys = [post.ImageKeys[0], post.ImageKeys[0]];
        var mismatchHandler = new CountingImageHandler();
        using var mismatchHttp = new HttpClient(mismatchHandler);
        using var bedrock4 = new FakeBedrock { ExpectImage = true };
        jobs = await new FacebookJobExtractor(new BedrockLanguageModel(bedrock4), new FacebookImageLoader(mismatchHttp), storage).ExtractAsync(new() { Posts = [mismatch] }, new());
        Check(jobs.Count == 1 && mismatchHandler.Requests == 1, "Keys that do not match the URLs are ignored");
    }

    static async Task StorageAsync()
    {
        var s3 = new FakeS3();
        var storage = new S3StorageService(s3, "test-bucket");
        var run = Guid.NewGuid();
        var bytes = new byte[] { 1, 2, 3, 4, 5 };
        var key = await storage.UploadImageAsync(run, bytes);
        Check(S3StorageService.IsImageKey(key) && key.StartsWith($"raw-images/{run:N}/") && s3.Put.ContainsKey(key) && s3.ContentTypes[key] == "image/jpeg",
            "Images are stored as JPEG under raw-images/{run}/");
        Check((await storage.DownloadImageAsync(key)).SequenceEqual(bytes), "A stored image reads back unchanged");

        foreach (var bad in new[] { "raw-jobs/facebook/" + new string('a', 32) + ".json", "raw-images/../secrets.jpg",
                     "raw-images/" + new string('a', 32) + "/../x.jpg", "raw-images/" + new string('A', 32) + "/" + new string('b', 32) + ".jpg", "" })
        {
            var rejected = false;
            try { await storage.DownloadImageAsync(bad); } catch (ArgumentException) { rejected = true; }
            Check(rejected && !s3.Reads.Contains(bad), $"Image key '{bad}' is rejected before storage is touched");
        }

        // With a bucket, an S3 error reaches the caller: a deployed run must never continue on data that exists
        // only on the disk of one function instance.
        s3.Fail = true;
        var surfaced = false;
        try { await storage.UploadImageAsync(Guid.NewGuid(), [9, 8, 7]); } catch (AmazonS3Exception) { surfaced = true; }
        Check(surfaced, "With a bucket, a storage error reaches the caller instead of falling back to the local disk");

        // Without a bucket (a developer machine) the files are kept on disk and S3 is never called.
        var unused = new FakeS3 { Fail = true };
        var local = new S3StorageService(unused, bucket: null);
        var localRun = Guid.NewGuid();
        var localBytes = new byte[] { 9, 8, 7 };
        var localKey = await local.UploadImageAsync(localRun, localBytes);
        try
        {
            Check((await local.DownloadImageAsync(localKey)).SequenceEqual(localBytes) && unused.Reads.IsEmpty,
                "Without a bucket (local development) images are kept on disk and read back");
        }
        finally
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "temp-storage", "raw-images", localRun.ToString("N"));
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    sealed class MemoryImageStorage : IRawDataStorage
    {
        public readonly ConcurrentDictionary<string, byte[]> Images = new();
        public bool FailReads, FailWrites;
        public Task<string> UploadJsonAsync(string json) => throw new NotSupportedException();
        public Task<string> DownloadJsonAsync(string key) => throw new NotSupportedException();
        public Task<string> UploadImageAsync(Guid runId, byte[] jpeg)
        {
            if (FailWrites) throw new IOException("write failed");
            var key = $"raw-images/{runId:N}/{Guid.NewGuid():N}.jpg";
            Images[key] = jpeg;
            return Task.FromResult(key);
        }
        public Task<byte[]> DownloadImageAsync(string key)
        {
            if (FailReads || !Images.TryGetValue(key, out var bytes)) throw new IOException("read failed");
            return Task.FromResult(bytes);
        }
    }

    sealed class CountingImageHandler : HttpMessageHandler
    {
        static readonly byte[] Png = MakePng();
        int requests;
        public int Requests => requests;
        public Func<Uri, bool>? FailWhen;
        static byte[] MakePng()
        {
            using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(1500, 1100);
            using var buffer = new MemoryStream();
            image.Save(buffer, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
            return buffer.ToArray();
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(FailWhen?.Invoke(request.RequestUri!) == true
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) });
        }
    }

    sealed class FakeS3() : AmazonS3Client(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public readonly ConcurrentDictionary<string, byte[]> Put = new();
        public readonly ConcurrentDictionary<string, string> ContentTypes = new();
        public readonly ConcurrentBag<string> Reads = [];
        public bool Fail;
        public override async Task<PutObjectResponse> PutObjectAsync(PutObjectRequest request, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new AmazonS3Exception("simulated outage");
            using var copy = new MemoryStream();
            await request.InputStream.CopyToAsync(copy, cancellationToken);
            Put[request.Key] = copy.ToArray();
            ContentTypes[request.Key] = request.ContentType;
            return new PutObjectResponse();
        }
        public override Task<GetObjectResponse> GetObjectAsync(GetObjectRequest request, CancellationToken cancellationToken = default)
        {
            Reads.Add(request.Key);
            if (Fail || !Put.TryGetValue(request.Key, out var bytes)) throw new AmazonS3Exception("simulated miss");
            return Task.FromResult(new GetObjectResponse { ResponseStream = new MemoryStream(bytes) });
        }
    }
}
