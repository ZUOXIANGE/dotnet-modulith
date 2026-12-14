using System.Text;
using DotNetModulith.IntegrationTests.Fixtures;
using DotNetModulith.Modules.Storage;
using DotNetModulith.Modules.Storage.Application;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DotNetModulith.IntegrationTests.Storage;

public sealed class StorageUploadTests : IClassFixture<S3CompatibleStorageFixture>, IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IObjectStorageService _storageService;

    public StorageUploadTests(S3CompatibleStorageFixture storageFixture)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:modulithdb"] = "Host=localhost;Port=5432;Database=modulith_test;Username=postgres;Password=postgres",
                ["Storage:Endpoint"] = storageFixture.Endpoint,
                ["Storage:AccessKey"] = S3CompatibleStorageFixture.AccessKey,
                ["Storage:SecretKey"] = S3CompatibleStorageFixture.SecretKey,
                ["Storage:BucketName"] = S3CompatibleStorageFixture.BucketName,
                ["Storage:ForcePathStyle"] = "true",
                ["Storage:UseSsl"] = "false",
                ["Storage:PresignedUrlExpireSeconds"] = "600"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        var module = new StorageModule();
        module.AddModuleServices(services, configuration);

        _serviceProvider = services.BuildServiceProvider();
        _storageService = _serviceProvider.GetRequiredService<IObjectStorageService>();
    }

    [Fact]
    public async Task UploadDirect_ShouldPersistObjectToStorage()
    {
        var bytes = Encoding.UTF8.GetBytes("direct upload content");
        await using var stream = new MemoryStream(bytes);
        IFormFile file = new FormFile(stream, 0, bytes.Length, "file", "direct.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var uploadResult = await _storageService.UploadDirectAsync(file, null, TestContext.Current.CancellationToken);
        var readBytes = await _storageService.GetObjectBytesAsync(uploadResult.ObjectKey, TestContext.Current.CancellationToken);

        readBytes.Should().Equal(bytes);
    }

    [Fact]
    public async Task CreatePresignedUpload_ShouldAllowClientDirectPut()
    {
        var presignResult = await _storageService.CreatePresignedUploadAsync("signed.txt", null, TestContext.Current.CancellationToken);

        var uploadBytes = Encoding.UTF8.GetBytes("signed upload content");
        using var putClient = new HttpClient();
        using var putRequest = new HttpRequestMessage(HttpMethod.Put, presignResult.UploadUrl)
        {
            Content = new ByteArrayContent(uploadBytes)
        };
        var putResponse = await putClient.SendAsync(putRequest, TestContext.Current.CancellationToken);
        putResponse.IsSuccessStatusCode.Should().BeTrue();

        var readBytes = await _storageService.GetObjectBytesAsync(presignResult.ObjectKey, TestContext.Current.CancellationToken);
        readBytes.Should().Equal(uploadBytes);
    }

    [Fact]
    public async Task PresignedUpload_ShouldPassBrowserCorsPreflight()
    {
        // 对象存储默认不返回 CORS 头，浏览器直传预签名 PUT 会被预检拦截，
        // 导致图书封面与用户头像上传在前端表现为 "Failed to fetch"
        var presignResult = await _storageService.CreatePresignedUploadAsync("cors.png", null, TestContext.Current.CancellationToken);

        using var client = new HttpClient();
        using var preflight = new HttpRequestMessage(HttpMethod.Options, presignResult.UploadUrl);
        preflight.Headers.TryAddWithoutValidation("Origin", "http://localhost:5173");
        preflight.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "PUT");
        preflight.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", "content-type");

        var response = await client.SendAsync(preflight, TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.Should().BeTrue();
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowOrigin).Should().BeTrue();
        allowOrigin.Should().NotBeNullOrEmpty();
        response.Headers.TryGetValues("Access-Control-Allow-Methods", out var allowMethods).Should().BeTrue();
        string.Join(",", allowMethods!).Should().Contain("PUT");
    }

    [Fact]
    public async Task PresignedRead_ShouldBeLoadableAsImage()
    {
        var presignResult = await _storageService.CreatePresignedUploadAsync("image.png", null, TestContext.Current.CancellationToken);

        var pngBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        using var putClient = new HttpClient();
        using var putRequest = new HttpRequestMessage(HttpMethod.Put, presignResult.UploadUrl)
        {
            Content = new ByteArrayContent(pngBytes)
        };
        putRequest.Content.Headers.TryAddWithoutValidation("Content-Type", "image/png");
        var putResponse = await putClient.SendAsync(putRequest, TestContext.Current.CancellationToken);
        putResponse.IsSuccessStatusCode.Should().BeTrue();

        var readResult = await _storageService.CreatePresignedReadAsync(presignResult.ObjectKey, TestContext.Current.CancellationToken);

        using var getClient = new HttpClient();
        var getResponse = await getClient.GetAsync(readResult.AccessUrl, TestContext.Current.CancellationToken);

        getResponse.IsSuccessStatusCode.Should().BeTrue();
        getResponse.Content.Headers.ContentType?.MediaType.Should().Be("image/png");
        (await getResponse.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).Should().Equal(pngBytes);
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }
}
