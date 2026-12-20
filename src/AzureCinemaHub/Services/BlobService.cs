using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace AzureCinemaHub.Services;

public interface IBlobService
{
    Task<string> UploadVideoAsync(Stream content, CancellationToken cancellationToken = default);
    Task<Uri> GenerateSasToken(string fileName);
    Task DeleteVideoAsync(string fileName, CancellationToken cancellationToken = default);
}

public sealed class BlobService(BlobServiceClient client, TimeProvider clock, ILogger<BlobService> logger) : IBlobService
{
    public const string ContainerName = "movies";
    private readonly BlobContainerClient _container = client.GetBlobContainerClient(ContainerName);

    public Task<string> UploadVideoAsync(Stream content, CancellationToken cancellationToken = default)
        => RunAsync("upload", async () =>
        {
            var name = $"{Guid.NewGuid():N}.mp4";
            await _container.GetBlobClient(name).UploadAsync(content, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = "video/mp4", CacheControl = "private, no-store" },
                Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
            }, cancellationToken);
            return name;
        });

    public Task<Uri> GenerateSasToken(string fileName) => RunAsync("sas", async () =>
    {
        var blob = GetOwnBlob(fileName);
        var now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var sas = new BlobSasBuilder
        {
            BlobContainerName = ContainerName, BlobName = fileName, Resource = "b",
            StartsOn = now, ExpiresOn = now.AddMinutes(120),
            Protocol = blob.Uri.IsLoopback ? SasProtocol.HttpsAndHttp : SasProtocol.Https
        };
        sas.SetPermissions(BlobSasPermissions.Read);

        // Azurite uses its development account. Azure uses Entra user delegation.
        if (blob.CanGenerateSasUri)
        {
            if (!blob.Uri.IsLoopback)
                throw new InvalidOperationException("Shared key signing is allowed only on loopback.");
            return blob.GenerateSasUri(sas);
        }

        var key = await client.GetUserDelegationKeyAsync(new BlobGetUserDelegationKeyOptions(now.AddHours(3)) { StartsOn = now.AddMinutes(-5) });
        var result = new BlobUriBuilder(blob.Uri) { Sas = sas.ToSasQueryParameters(key.Value, client.AccountName) };
        return result.ToUri();
    });

    public Task DeleteVideoAsync(string fileName, CancellationToken cancellationToken = default)
        => RunAsync("delete", async () =>
            await GetOwnBlob(fileName).DeleteIfExistsAsync(cancellationToken: cancellationToken));

    private BlobClient GetOwnBlob(string name)
    {
        if (name.Length != 36 || !name.EndsWith(".mp4", StringComparison.Ordinal) ||
            !Guid.TryParseExact(name[..32], "N", out _))
            throw new ArgumentException("Invalid system video name.");
        return _container.GetBlobClient(name);
    }

    private async Task<T> RunAsync<T>(string operation, Func<Task<T>> work)
    {
        try { return await work(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // No exception object, remote error body, connection string or URI is logged.
            logger.LogError("Помилка Blob Storage: {Operation}; HTTP {Status}; тип {ErrorType}",
                operation, ex is RequestFailedException error ? error.Status : 0, ex.GetType().Name);
            throw new CinemaStorageException();
        }
    }
}

public sealed class CinemaStorageException() : Exception("Сховище відео тимчасово недоступне.");
