using AzureCinemaHub.Data;
using AzureCinemaHub.Models;
using AzureCinemaHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AzureCinemaHub.Controllers;

public sealed class MoviesController(CinemaDb db, IBlobService blobs, TimeProvider clock, ILogger<MoviesController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        var search = (q ?? "").Trim();
        if (search.Length > 120) search = search[..120];
        ViewBag.Query = search;
        var query = db.Movies.AsNoTracking();
        if (search.Length != 0) query = query.Where(x => x.Title.Contains(search));
        return View(await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var movie = await FindMovie(id, ct);
        return movie is null ? Missing(id) : View(movie);
    }

    [Authorize, HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Watch(int id, CancellationToken ct)
    {
        var movie = await FindMovie(id, ct);
        if (movie is null) return Missing(id);
        try { ViewBag.VideoUrl = (await blobs.GenerateSasToken(movie.BlobFileName)).AbsoluteUri; }
        catch (CinemaStorageException)
        {
            return StatusCode(503, "Відео тимчасово недоступне. Спробуйте пізніше.");
        }
        return View(movie);
    }

    [Authorize(Roles = "Admin"), HttpGet]
    public async Task<IActionResult> Manage(CancellationToken ct)
        => View(await db.Movies.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct));

    [Authorize(Roles = "Admin"), HttpGet]
    public IActionResult Create() => View(new MovieUpload());

    [Authorize(Roles = "Admin"), HttpPost]
    [RequestSizeLimit(VideoValidation.MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = VideoValidation.MaxRequestBytes)]
    public async Task<IActionResult> Create(MovieUpload input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        if (!await VideoValidation.IsMp4Async(input.Video!, ct))
        {
            ModelState.AddModelError(nameof(MovieUpload.Video), "Потрібен коректний файл MP4 розміром до 50 МіБ.");
            return View(input);
        }
        await using var stream = input.Video!.OpenReadStream();
        string name;
        try { name = await blobs.UploadVideoAsync(stream, ct); }
        catch (CinemaStorageException)
        {
            ModelState.AddModelError("", "Не вдалося завантажити відео. Спробуйте пізніше.");
            return View(input);
        }

        var movie = new Movie { Title = input.Title.Trim(), Description = input.Description.Trim(),
            BlobFileName = name, CreatedAt = clock.GetUtcNow() };
        db.Movies.Add(movie);
        // Complete SQL write independently of request disconnect after confirmed upload.
        using var finalize = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try { await db.SaveChangesAsync(finalize.Token); }
        catch (Exception e) when (e is DbUpdateException or OperationCanceledException)
        {
            // A failed write response can be ambiguous. Queue cleanup only after SQL confirms
            // the filename is unreferenced. If SQL is down, reconcile manually (see README).
            db.ChangeTracker.Clear();
            try
            {
                using var reconcile = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                if (!await db.Movies.AnyAsync(m => m.BlobFileName == name, reconcile.Token))
                {
                    db.BlobCleanups.Add(new BlobCleanup { BlobFileName = name, QueuedAt = clock.GetUtcNow() });
                    await db.SaveChangesAsync(reconcile.Token);
                }
            }
            catch (Exception cleanup)
            {
                logger.LogError("Потрібно звірити непідтверджене завантаження: {ErrorType}", cleanup.GetType().Name);
            }
            logger.LogError("Не отримано підтвердження запису фільму в SQL: {ErrorType}", e.GetType().Name);
            return StatusCode(503, "Не вдалося підтвердити збереження. Перевірте каталог перед повтором.");
        }

        var safeTitle = new string(movie.Title.Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());
        logger.LogInformation("Завантажено новий фільм: {Title}", safeTitle);
        return RedirectToAction(nameof(Details), new { id = movie.Id });
    }

    [Authorize(Roles = "Admin"), HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var movie = await FindMovie(id, ct);
        return movie is null ? Missing(id) : View(new MovieEdit { Id = id, Title = movie.Title, Description = movie.Description });
    }

    [Authorize(Roles = "Admin"), HttpPost]
    public async Task<IActionResult> Edit(int id, MovieEdit input, CancellationToken ct)
    {
        if (input.Id != 0 && id != input.Id) return BadRequest();
        input.Id = id;
        if (!ModelState.IsValid) return View(input);
        var movie = await db.Movies.FindAsync([id], ct);
        if (movie is null) return Missing(id);
        movie.Title = input.Title.Trim();
        movie.Description = input.Description.Trim();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Missing(id); }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = "Admin"), HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var movie = await FindMovie(id, ct);
        return movie is null ? Missing(id) : View(movie);
    }

    [Authorize(Roles = "Admin"), HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
    {
        var movie = await db.Movies.FindAsync([id], ct);
        if (movie is null) return Missing(id);
        db.Movies.Remove(movie);
        db.BlobCleanups.Add(new BlobCleanup { BlobFileName = movie.BlobFileName, QueuedAt = clock.GetUtcNow() });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Missing(id); }
        try
        {
            if (!await CleanupWorker.TryCleanAsync(db, blobs, movie.BlobFileName, ct))
                TempData["Notice"] = "Фільм прибрано з каталогу. Видалення відео буде повторено.";
            else TempData["Notice"] = "Фільм і відео видалено.";
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError("Запис очищення залишився в черзі: {ErrorType}", e.GetType().Name);
            TempData["Notice"] = "Фільм прибрано з каталогу. Видалення відео буде повторено.";
        }
        return RedirectToAction(nameof(Manage));
    }

    private Task<Movie?> FindMovie(int id, CancellationToken ct)
        => db.Movies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

    private IActionResult Missing(int id)
    {
        logger.LogWarning("Спроба відкрити відсутній фільм: {MovieId}", id);
        return NotFound("Фільм не знайдено.");
    }
}
