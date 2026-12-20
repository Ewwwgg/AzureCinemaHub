using AzureCinemaHub.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AzureCinemaHub.Controllers;

public sealed class HomeController(CinemaDb db) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
        => View(await db.Movies.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(6).ToListAsync(ct));
}
