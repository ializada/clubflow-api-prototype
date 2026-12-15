using System.ComponentModel.DataAnnotations;
using ClubFlow.Api.Data;
using ClubFlow.Api.Responses;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ClubFlow.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AuthController(
    IAntiforgery antiforgery, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) : ControllerBase
{
    [HttpGet("csrf")]
    public IActionResult GetCsrf()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return Ok(new ApiResponse<object>("Request token issued.", new { requestToken = tokens.RequestToken }));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !(await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true)).Succeeded)
        {
            throw new ApiFailure(StatusCodes.Status401Unauthorized,
                new ApiError("UNAUTHORIZED", "The email or password is invalid."));
        }

        var session = await ReadSessionAsync(user);
        await signIn.SignInAsync(user, isPersistent: false);
        return Ok(new ApiResponse<SessionUser>("Signed in.", session));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await users.GetUserAsync(User) ?? throw new ApiFailure(StatusCodes.Status401Unauthorized,
            new ApiError("UNAUTHORIZED", "Authentication is required."));
        return Ok(new ApiResponse<SessionUser>("Session retrieved.", await ReadSessionAsync(user)));
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Ok(new ApiResponse<object?>("Signed out.", null));
    }

    private async Task<SessionUser> ReadSessionAsync(IdentityUser user)
    {
        var roles = (await users.GetRolesAsync(user))
            .Where(role => role is DemoData.OrganizerRole or DemoData.AttendeeRole).ToArray();
        if (roles.Length != 1)
        {
            throw new ApiFailure(StatusCodes.Status403Forbidden,
                new ApiError("FORBIDDEN", "The account needs one ClubFlow role."));
        }
        return new SessionUser(user.Id, user.Email!, roles[0]);
    }
}

public sealed record SessionUser(string Id, string Email, string Role);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(256)] string Password);
