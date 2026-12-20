using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

var service = new BlobServiceClient(
    Environment.GetEnvironmentVariable("AZURE_STORAGE_CONNECTION_STRING") ?? "UseDevelopmentStorage=true");
if (!service.Uri.IsLoopback) throw new InvalidOperationException("Only run against a local emulator.");
var container = service.GetBlobContainerClient("movies");
var props = await container.GetPropertiesAsync();
if (props.Value.PublicAccess != PublicAccessType.None) throw new Exception("Container is not private.");
var blob = container.GetBlobClient($"{Guid.NewGuid():N}.mp4");
await blob.UploadAsync(BinaryData.FromString("disposable expiry probe"), overwrite: false);
try
{
    var now = DateTimeOffset.UtcNow;
    var sas = new BlobSasBuilder
    {
        BlobContainerName = container.Name, BlobName = blob.Name, Resource = "b",
        StartsOn = now.AddMinutes(-121), ExpiresOn = now.AddMinutes(-1), Protocol = SasProtocol.HttpsAndHttp
    };
    sas.SetPermissions(BlobSasPermissions.Read);
    using var http = new HttpClient();
    using var expired = await http.GetAsync(blob.GenerateSasUri(sas));
    if ((int)expired.StatusCode != 403) throw new Exception($"Expected 403, got {(int)expired.StatusCode}.");
    Console.WriteLine("PASS: private container verified; signed read-only SAS already expired -> HTTP 403");
}
finally
{
    await blob.DeleteIfExistsAsync();
}
