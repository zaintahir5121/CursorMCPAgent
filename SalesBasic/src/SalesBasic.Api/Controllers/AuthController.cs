using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Infrastructure.Data;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISalesSignIn signIn, IIntegrationSettings settings) : ControllerBase
{
    [HttpGet("me")]
    public IActionResult Me()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized(new
            {
                authenticated = false,
                sso = settings.Current.HasEntraSso,
                devLogin = settings.Current.AllowDevLogin
            });
        }

        return Ok(new
        {
            authenticated = true,
            email = User.Identity.Name,
            name = User.FindFirstValue("name"),
            role = User.FindFirstValue(ClaimTypes.Role),
            sso = settings.Current.HasEntraSso
        });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginBody body, CancellationToken ct)
    {
        var user = await signIn.ValidateLocalAsync(body.Email, body.Password, ct);
        if (user is null)
        {
            return Unauthorized(new { message = "That email or password is not recognized." });
        }

        await SignInAsync(user.Email, user.DisplayName, user.Role);
        return Ok(new { email = user.Email, name = user.DisplayName, role = user.Role });
    }

    [HttpGet("sso")]
    public IActionResult Sso([FromQuery] string? returnUrl = "/")
    {
        if (!settings.Current.HasEntraSso)
        {
            return BadRequest(new { message = "Entra SSO is not configured. Set GraphTenantId, GraphClientId, and GraphClientSecret." });
        }

        var properties = new AuthenticationProperties { RedirectUri = SafeReturn(returnUrl) };
        return Challenge(properties, "Entra");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { signedOut = true });
    }

    private async Task SignInAsync(string email, string name, string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, email),
            new("name", name),
            new(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }

    private static string SafeReturn(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/') || returnUrl.StartsWith("//"))
        {
            return "/connections.html";
        }

        return returnUrl;
    }

    public sealed class LoginBody
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}
