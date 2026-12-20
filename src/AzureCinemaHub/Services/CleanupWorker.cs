using AzureCinemaHub.Data;
using Microsoft.EntityFrameworkCore;

namespace AzureCinemaHub.Services;

public sealed class CleanupWorker(IServiceScopeFactory scopes, ILogger<CleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CinemaDb>();
                var blobs = scope.ServiceProvider.GetRequiredService<IBlobService>();
                var pending = await db.BlobCleanups.AsNoTracking().OrderBy(x => x.QueuedAt).Take(25).ToListAsync(ct);
                foreach (var entry in pending)
                    await TryCleanAsync(db, blobs, entry.BlobFileName, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception error)
            {
                logger.LogError("Не вдалося перевірити чергу очищення: {ErrorType}", error.GetType().Name);
            }
        }
    }

    public static async Task<bool> TryCleanAsync(CinemaDb db, IBlobService blobs, string name, CancellationToken ct)
    {
        try { await blobs.DeleteVideoAsync(name, ct); }
        catch (CinemaStorageException) { return false; }
        await db.BlobCleanups.Where(x => x.BlobFileName == name).ExecuteDeleteAsync(ct);
        return true;
    }
}
