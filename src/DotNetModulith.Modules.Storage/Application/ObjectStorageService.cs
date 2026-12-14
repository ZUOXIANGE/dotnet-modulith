using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using DotNetModulith.Abstractions.Exceptions;
using DotNetModulith.Abstractions.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DotNetModulith.Modules.Storage.Application;

internal sealed class ObjectStorageService : IObjectStorageService
{
    private readonly IAmazonS3 _s3Client;
    private readonly StorageOptions _options;
    private readonly ILogger<ObjectStorageService> _logger;
    private readonly SemaphoreSlim _bucketInitializationLock = new(1, 1);
    private volatile bool _bucketReady;

    public ObjectStorageService(
        IAmazonS3 s3Client,
        IOptions<StorageOptions> options,
        ILogger<ObjectStorageService> logger)
    {
        _s3Client = s3Client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<StorageObjectResult> UploadDirectAsync(IFormFile file, string? objectKey, CancellationToken ct)
    {
        if (file.Length <= 0)
        {
            throw new BusinessException("file is empty", ApiCodes.Common.ValidationFailed);
        }

        await EnsureBucketExistsAsync(ct);

        var finalKey = BuildObjectKey(file.FileName, objectKey);
        await using var stream = file.OpenReadStream();
        await _s3Client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _options.BucketName,
            Key = finalKey,
            InputStream = stream,
            ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType
        }, ct);

        return new StorageObjectResult(finalKey, BuildObjectUrl(finalKey), file.Length);
    }

    public async Task<PresignedUploadResult> CreatePresignedUploadAsync(string fileName, string? objectKey, CancellationToken ct)
    {
        await EnsureBucketExistsAsync(ct);

        var finalKey = BuildObjectKey(fileName, objectKey);
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(_options.PresignedUrlExpireSeconds);
        var url = _s3Client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _options.BucketName,
            Key = finalKey,
            Verb = HttpVerb.PUT,
            Protocol = _options.UseSsl ? Protocol.HTTPS : Protocol.HTTP,
            Expires = expiresAt.UtcDateTime
        });

        return new PresignedUploadResult(finalKey, url, expiresAt);
    }

    public async Task<PresignedReadResult> CreatePresignedReadAsync(string objectIdentifier, CancellationToken ct)
    {
        await EnsureBucketExistsAsync(ct);

        var objectKey = ResolveObjectKey(objectIdentifier);
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(_options.PresignedUrlExpireSeconds);
        var url = _s3Client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _options.BucketName,
            Key = objectKey,
            Verb = HttpVerb.GET,
            Protocol = _options.UseSsl ? Protocol.HTTPS : Protocol.HTTP,
            Expires = expiresAt.UtcDateTime
        });

        return new PresignedReadResult(objectKey, url, expiresAt);
    }

    public async Task<StorageObjectInfo?> GetObjectInfoAsync(string objectKey, CancellationToken ct)
    {
        await EnsureBucketExistsAsync(ct);

        try
        {
            var response = await _s3Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey
            }, ct);

            return new StorageObjectInfo(
                objectKey,
                string.IsNullOrWhiteSpace(response.Headers.ContentType) ? "application/octet-stream" : response.Headers.ContentType,
                response.Headers.ContentLength);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<byte[]> GetObjectBytesAsync(string objectKey, CancellationToken ct)
    {
        await EnsureBucketExistsAsync(ct);

        try
        {
            var response = await _s3Client.GetObjectAsync(_options.BucketName, objectKey, ct);
            await using var memory = new MemoryStream();
            await response.ResponseStream.CopyToAsync(memory, ct);
            return memory.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new BusinessException("object not found", ApiCodes.Common.NotFound);
        }
    }

    private async Task EnsureBucketExistsAsync(CancellationToken ct)
    {
        if (_bucketReady)
        {
            return;
        }

        await _bucketInitializationLock.WaitAsync(ct);
        try
        {
            if (_bucketReady)
            {
                return;
            }

            var exists = await AmazonS3Util.DoesS3BucketExistV2Async(_s3Client, _options.BucketName);
            if (!exists)
            {
                await _s3Client.PutBucketAsync(_options.BucketName, ct);
            }

            if (_options.ConfigureCors)
            {
                await EnsureCorsConfigurationAsync(ct);
            }

            _bucketReady = true;
        }
        finally
        {
            _bucketInitializationLock.Release();
        }
    }

    /// <summary>
    /// 配置桶 CORS 策略
    /// 对象存储默认不返回 Access-Control-Allow-Origin，浏览器直传预签名 PUT 会被预检拦截，
    /// 因此必须显式放行前端来源
    /// </summary>
    private async Task EnsureCorsConfigurationAsync(CancellationToken ct)
    {
        var origins = _options.AllowedOrigins.Length > 0 ? _options.AllowedOrigins : ["*"];

        var configuration = new CORSConfiguration
        {
            Rules =
            [
                new CORSRule
                {
                    Id = "modulith-direct-upload",
                    AllowedHeaders = ["*"],
                    AllowedMethods = ["GET", "PUT", "POST", "HEAD"],
                    AllowedOrigins = [.. origins],
                    ExposeHeaders = ["ETag"],
                    MaxAgeSeconds = 3600
                }
            ]
        };

        try
        {
            await _s3Client.PutCORSConfigurationAsync(new PutCORSConfigurationRequest
            {
                BucketName = _options.BucketName,
                Configuration = configuration
            }, ct);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden
            || ex.StatusCode == System.Net.HttpStatusCode.NotImplemented)
        {
            // 部分对象存储实现不支持 PutBucketCors，保留日志但不让启动失败
            _logger.LogWarning(ex, "无法配置桶 {Bucket} 的 CORS 策略，浏览器直传可能失败", _options.BucketName);
        }
    }

    private string BuildObjectKey(string fileName, string? objectKey)
    {
        if (!string.IsNullOrWhiteSpace(objectKey))
        {
            return objectKey.Trim().TrimStart('/');
        }

        var safeFileName = string.Join("-", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries))
            .Replace(' ', '-');
        if (string.IsNullOrWhiteSpace(safeFileName))
        {
            safeFileName = "file.bin";
        }

        return $"uploads/{DateTime.UtcNow:yyyyMMdd}/{Guid.NewGuid():N}-{safeFileName}";
    }

    public string BuildObjectUrl(string objectKey)
    {
        var endpoint = _options.Endpoint.TrimEnd('/');
        return $"{endpoint}/{_options.BucketName}/{objectKey}";
    }

    private string ResolveObjectKey(string objectIdentifier)
    {
        if (string.IsNullOrWhiteSpace(objectIdentifier))
        {
            throw new BusinessException("object key is required", ApiCodes.Common.ValidationFailed);
        }

        var trimmed = objectIdentifier.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return trimmed.TrimStart('/');
        }

        var path = uri.AbsolutePath.Trim('/');
        var bucketPrefix = $"{_options.BucketName}/";
        if (path.StartsWith(bucketPrefix, StringComparison.OrdinalIgnoreCase))
        {
            path = path[bucketPrefix.Length..];
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new BusinessException("object key is required", ApiCodes.Common.ValidationFailed);
        }

        return path;
    }
}
