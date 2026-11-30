using D_Mendez_Empanadas.Web.Services;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace D_Mendez_Empanadas.Web.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(SalesSettings settings, IAntiforgery antiforgery) : ControllerBase
{
    public sealed record AdminLogin([Required, StringLength(100)] string Name,
        [Required, StringLength(256)] string Password);

    [HttpGet]
    public IActionResult Current() => Ok(new
    {
        Role = User.FindFirstValue(ClaimTypes.Role),
        Token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken
    });

    [HttpPost("customer")]
    public async Task<IActionResult> Customer()
    {
        if (!User.IsInRole("Customer"))
            await SignIn(Guid.NewGuid().ToString(), "Customer");

        return NoContent();
    }

    [EnableRateLimiting("admin-login")]
    [HttpPost("administrator")]
    public async Task<IActionResult> Administrator(AdminLogin login)
    {
        var name = settings.AdministratorName;
        var hash = settings.AdministratorPasswordHash;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(hash))
            return StatusCode(503, new { Message = "El acceso administrativo no está configurado." });

        var result = new PasswordHasher<string>().VerifyHashedPassword(name, hash, login.Password);
        if (result == PasswordVerificationResult.Failed || !string.Equals(name, login.Name, StringComparison.Ordinal))
            return Unauthorized(new { Message = "Usuario o contraseña incorrectos." });

        await SignIn(name, "Administrator");
        return NoContent();
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync("AdministratorSession");
        return NoContent();
    }

    private Task SignIn(string identifier, string role)
    {
        var scheme = role + "Session";
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, identifier), new Claim(ClaimTypes.Role, role)],
            scheme);
        return HttpContext.SignInAsync(scheme,
            new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = role == "Customer" });
    }
}
