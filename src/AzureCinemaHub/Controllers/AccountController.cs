using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AzureCinemaHub.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AzureCinemaHub.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(IConfiguration config) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl)
        => View(new LoginInput { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });

    [HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);
        string? role = null;
        var candidate = SHA256.HashData(Encoding.UTF8.GetBytes(input.Password));
        var isAdmin = IsMatch(candidate, config["Cinema:AdminPassword"]);
        var isViewer = IsMatch(candidate, config["Cinema:ViewerPassword"]);
        if (isAdmin) role = "Admin";
        else if (isViewer) role = "Viewer";
        if (role is null)
        {
            ModelState.AddModelError("", "Не вдалося ввійти. Перевірте пароль.");
            return View(input);
        }
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, role == "Admin" ? "Адміністратор" : "Глядач"),
            new Claim(ClaimTypes.Role, role) }, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        if (Url.IsLocalUrl(input.ReturnUrl)) return LocalRedirect(input.ReturnUrl!);
        return role == "Admin" ? RedirectToAction("Manage", "Movies") : RedirectToAction("Index", "Movies");
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Denied()
        => StatusCode(403, "Ця сторінка доступна лише адміністратору.");

    private static bool IsMatch(byte[] candidate, string? expected)
        => CryptographicOperations.FixedTimeEquals(candidate, SHA256.HashData(Encoding.UTF8.GetBytes(expected ?? "")))
           && !string.IsNullOrEmpty(expected);
}
