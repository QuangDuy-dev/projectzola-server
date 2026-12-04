using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySocialApp.Application.Interfaces;
using MySocialApp.Application.Options;

namespace MySocialApp.Infrastructure.Services;

public class S3MediaStorageService : IMediaStorageService, IDisposable
{
    private readonly MediaStorageOptions _options;
    private readonly ILogger<S3MediaStorageService> _logger;
    private readonly AmazonS3Client _s3Client;
    private readonly string _bucketName;
    private readonly string _publicBaseUrl;

    public S3MediaStorageService(IOptions<MediaStorageOptions> options, ILogger<S3MediaStorageService> logger)
    {
        _options = options.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.Endpoint))
            throw new InvalidOperationException("MediaStorage:Endpoint is required when using R2/S3 storage.");
        if (string.IsNullOrWhiteSpace(_options.BucketName))
            throw new InvalidOperationException("MediaStorage:BucketName is required when using R2/S3 storage.");
        if (string.IsNullOrWhiteSpace(_options.AccessKey) || string.IsNullOrWhiteSpace(_options.SecretKey))
            throw new InvalidOperationException("MediaStorage:AccessKey and MediaStorage:SecretKey are required when using R2/S3 storage.");

        _bucketName = _options.BucketName.Trim();
        _publicBaseUrl = (string.IsNullOrWhiteSpace(_options.PublicBaseUrl)
            ? _options.BaseUrl
            : _options.PublicBaseUrl).TrimEnd('/');

        var credentials = new BasicAWSCredentials(_options.AccessKey.Trim(), _options.SecretKey.Trim());
        var config = new AmazonS3Config
        {
            ServiceURL = _options.Endpoint.Trim(),
            ForcePathStyle = true,
            AuthenticationRegion = string.IsNullOrWhiteSpace(_options.Region) ? "auto" : _options.Region.Trim(),
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
        };

        _s3Client = new AmazonS3Client(credentials, config);
    }

    public async Task<string> UploadAsync(Stream fileStream, string storageKey, string contentType, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeKey(storageKey);

        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = normalizedKey,
            InputStream = fileStream,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            AutoCloseStream = false,
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true
        };

        await _s3Client.PutObjectAsync(request, cancellationToken);
        _logger.LogInformation("Uploaded media object to S3/R2: {Bucket}/{Key}", _bucketName, normalizedKey);

        return normalizedKey;
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return;

        var normalizedKey = NormalizeKey(storageKey);

        try
        {
            await _s3Client.DeleteObjectAsync(new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = normalizedKey
            }, cancellationToken);

            _logger.LogInformation("Deleted media object from S3/R2: {Bucket}/{Key}", _bucketName, normalizedKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete media object from S3/R2: {Bucket}/{Key}", _bucketName, normalizedKey);
        }
    }

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return false;

        var normalizedKey = NormalizeKey(storageKey);

        try
        {
            await _s3Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _bucketName,
                Key = normalizedKey
            }, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to check existence of S3/R2 object: {Bucket}/{Key}", _bucketName, normalizedKey);
            return false;
        }
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeKey(storageKey);

        try
        {
            var response = await _s3Client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _bucketName,
                Key = normalizedKey
            }, cancellationToken);

            return new S3ResponseStream(response);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException($"Media file not found in S3/R2: {normalizedKey}", ex);
        }
    }

    public string GetUrl(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return string.Empty;

        var normalizedKey = NormalizeKey(storageKey);
        return $"{_publicBaseUrl}/{normalizedKey}";
    }

    public string? GetKeyFromUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        if (!string.IsNullOrEmpty(_publicBaseUrl) &&
            url.StartsWith(_publicBaseUrl, StringComparison.OrdinalIgnoreCase))
        {
            return url.Substring(_publicBaseUrl.Length).TrimStart('/');
        }

        var fallbackBase = _options.BaseUrl.TrimEnd('/');
        if (!string.IsNullOrEmpty(fallbackBase) &&
            url.StartsWith(fallbackBase, StringComparison.OrdinalIgnoreCase))
        {
            return url.Substring(fallbackBase.Length).TrimStart('/');
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return uri.AbsolutePath.TrimStart('/');
        }

        return url.TrimStart('/');
    }

    private static string NormalizeKey(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            throw new ArgumentException("Storage key cannot be null or empty.", nameof(storageKey));

        var normalized = storageKey.Replace('\\', '/').TrimStart('/');
        if (normalized.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException($"Invalid storage key '{storageKey}'.", nameof(storageKey));

        return normalized;
    }

    public void Dispose()
    {
        _s3Client.Dispose();
    }

    private sealed class S3ResponseStream : Stream
    {
        private readonly GetObjectResponse _response;
        private readonly Stream _inner;

        public S3ResponseStream(GetObjectResponse response)
        {
            _response = response;
            _inner = response.ResponseStream;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                _response.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            _response.Dispose();
            await base.DisposeAsync();
        }
    }
}
