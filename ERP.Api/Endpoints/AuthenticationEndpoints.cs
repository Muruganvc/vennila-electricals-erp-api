using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using ERP.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ERP.Api.Endpoints;

public static class AuthenticationEndpoints
{
    private const string RefreshCookie = "inventra.refresh";
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    public static RouteGroupBuilder MapAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth");
        group.MapPost("/login", Login).AllowAnonymous();
        group.MapPost("/refresh", Refresh).AllowAnonymous();
        group.MapPost("/logout", Logout).AllowAnonymous();
        group.MapGet("/profile", GetProfile).RequireAuthorization("permission:profile.read");
        group.MapPut("/profile", UpdateProfile).RequireAuthorization("permission:profile.update");
        group.MapPost("/change-password", ChangePassword).RequireAuthorization();
        group.MapPost("/password-reset-request", RequestPasswordReset).AllowAnonymous();
        group.MapGet("/password-reset-requests", ListPasswordResetRequests)
            .RequireAuthorization(policy => policy.RequireRole("Super Admin", "Admin"));
        group.MapPost("/password-reset/{userId:long}", ResetPasswordForUser)
            .RequireAuthorization(policy => policy.RequireRole("Super Admin", "Admin"));
        return group;
    }

    private static async Task<IResult> ListPasswordResetRequests(
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var requests = await unitOfWork.Repository<PasswordResetRequest>().Query()
            .Where(item => item.Status == "Pending")
            .OrderByDescending(item => item.RequestedAt)
            .ToListAsync(cancellationToken);
        var userIds = requests.Select(item => item.UserId).Distinct().ToArray();
        var users = await unitOfWork.Repository<AppUser>().Query()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => new { user.DisplayName, user.Email }, cancellationToken);
        var items = requests.Select(item => new
        {
            item.Id,
            item.UserId,
            userName = users.GetValueOrDefault(item.UserId)?.DisplayName,
            email = users.GetValueOrDefault(item.UserId)?.Email,
            item.RequestedAt,
            item.Status,
        });
        return Results.Ok(items);
    }

    private static async Task<IResult> RequestPasswordReset(
        PasswordResetRequestRequest request,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        if (!string.IsNullOrWhiteSpace(email))
        {
            var user = await unitOfWork.Repository<AppUser>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(item => item.Email.ToLower() == email.ToLower(), cancellationToken);
            if (user is not null)
            {
                var alreadyPending = await unitOfWork.Repository<PasswordResetRequest>().Query()
                    .AnyAsync(item => item.UserId == user.Id && item.Status == "Pending", cancellationToken);
                if (!alreadyPending)
                    await unitOfWork.Repository<PasswordResetRequest>().AddAsync(new PasswordResetRequest
                    {
                        UserId = user.Id,
                        RequestedAt = DateTimeOffset.UtcNow,
                        Status = "Pending",
                    }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }
        return Results.Ok(new { message = "If the account exists, a password reset request was sent to the administrator." });
    }

    private static async Task<IResult> ResetPasswordForUser(
        long userId,
        ClaimsPrincipal principal,
        IUnitOfWork unitOfWork,
        IPasswordHasher<AppUser> passwordHasher,
        CancellationToken cancellationToken)
    {
        var user = await unitOfWork.Repository<AppUser>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
            return Results.NotFound();
        var localPart = user.Email.Split('@', 2)[0].Trim();
        if (string.IsNullOrWhiteSpace(localPart))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["User email is invalid."] });
        var defaultPassword = $"${localPart}$";
        user.PasswordHash = passwordHasher.HashPassword(user, defaultPassword);
        user.MustChangePassword = true;
        unitOfWork.Repository<AppUser>().Update(user);
        var refreshTokens = await unitOfWork.Repository<RefreshToken>().Query(asNoTracking: false)
            .Where(item => item.UserId == userId && item.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in refreshTokens)
            token.RevokedAt = DateTimeOffset.UtcNow;
        var requests = await unitOfWork.Repository<PasswordResetRequest>().Query(asNoTracking: false)
            .Where(item => item.UserId == userId && item.Status == "Pending")
            .ToListAsync(cancellationToken);
        long? handledBy = TryUserId(principal, out var actorId) ? actorId : (long?)null;
        foreach (var request in requests)
        {
            request.Status = "Handled";
            request.HandledAt = DateTimeOffset.UtcNow;
            request.HandledBy = handledBy;
            unitOfWork.Repository<PasswordResetRequest>().Update(request);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { defaultPassword });
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        HttpContext context,
        IUnitOfWork unitOfWork,
        IPasswordHasher<AppUser> passwordHasher,
        JwtTokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["Email and password are required."] });

        var email = request.Email.Trim();
        var user = await unitOfWork.Repository<AppUser>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Email.ToLower() == email.ToLower(), cancellationToken);
        if (user is null || !user.IsActive || string.IsNullOrEmpty(user.PasswordHash))
            return Results.Unauthorized();

        var verified = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verified == PasswordVerificationResult.Failed)
            return Results.Unauthorized();
        if (verified == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        user.LastLoginAt = DateTimeOffset.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var access = await CreateSessionAsync(user, unitOfWork, tokenService, cancellationToken);
        await RotateRefreshTokenAsync(user.Id, null, context, unitOfWork, cancellationToken);
        return Results.Ok(access);
    }

    private static async Task<IResult> Refresh(
        HttpContext context,
        IUnitOfWork unitOfWork,
        JwtTokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!context.Request.Cookies.TryGetValue(RefreshCookie, out var rawToken) || string.IsNullOrWhiteSpace(rawToken))
        {
            DeleteRefreshCookie(context);
            return Results.Unauthorized();
        }

        var hash = HashToken(rawToken);
        var token = await unitOfWork.Repository<RefreshToken>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.TokenHash == hash, cancellationToken);
        if (token is null || token.RevokedAt is not null || token.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            DeleteRefreshCookie(context);
            return Results.Unauthorized();
        }

        var user = await unitOfWork.Repository<AppUser>().FindAsync(cancellationToken, token.UserId);
        if (user is null || !user.IsActive)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            DeleteRefreshCookie(context);
            return Results.Unauthorized();
        }

        var session = await CreateSessionAsync(user, unitOfWork, tokenService, cancellationToken);
        await RotateRefreshTokenAsync(user.Id, token, context, unitOfWork, cancellationToken);
        return Results.Ok(session);
    }

    private static async Task<IResult> Logout(HttpContext context, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (context.Request.Cookies.TryGetValue(RefreshCookie, out var rawToken))
        {
            var hash = HashToken(rawToken);
            var token = await unitOfWork.Repository<RefreshToken>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(item => item.TokenHash == hash, cancellationToken);
            if (token is not null && token.RevokedAt is null)
            {
                token.RevokedAt = DateTimeOffset.UtcNow;
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }
        DeleteRefreshCookie(context);
        return Results.NoContent();
    }

    private static async Task<IResult> GetProfile(ClaimsPrincipal principal, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (!TryUserId(principal, out var userId))
            return Results.Unauthorized();
        var user = await unitOfWork.Repository<AppUser>().FindAsync(cancellationToken, userId);
        return user is null ? Results.NotFound() : Results.Ok(new { id = user.Id, user.DisplayName, user.Email });
    }

    private static async Task<IResult> UpdateProfile(ProfileUpdateRequest request, ClaimsPrincipal principal,
        IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (!TryUserId(principal, out var userId))
            return Results.Unauthorized();
        var displayName = request.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 160)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Display name is required and must be 160 characters or fewer."] });
        var user = await unitOfWork.Repository<AppUser>().FindAsync(cancellationToken, userId);
        if (user is null)
            return Results.NotFound();
        user.DisplayName = displayName;
        unitOfWork.Repository<AppUser>().Update(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { id = user.Id, user.DisplayName, user.Email });
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest request, ClaimsPrincipal principal,
        IUnitOfWork unitOfWork, IPasswordHasher<AppUser> passwordHasher, JwtTokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!TryUserId(principal, out var userId))
            return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 12 || request.NewPassword.Length > 256)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = ["New password must be between 12 and 256 characters."] });
        var user = await unitOfWork.Repository<AppUser>().Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
            return Results.NotFound();
        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["currentPassword"] = ["The current password is incorrect."] });
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;
        unitOfWork.Repository<AppUser>().Update(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(await CreateSessionAsync(user, unitOfWork, tokenService, cancellationToken));
    }

    private static async Task<AuthSession> CreateSessionAsync(AppUser user, IUnitOfWork unitOfWork,
        JwtTokenService tokenService, CancellationToken cancellationToken)
    {
        var roleIds = await unitOfWork.Repository<UserRole>().Query().Where(item => item.UserId == user.Id)
            .Select(item => item.RoleId).ToArrayAsync(cancellationToken);
        var roles = await unitOfWork.Repository<Role>().Query()
            .Where(item => roleIds.Contains(item.Id) && item.IsActive).ToListAsync(cancellationToken);
        var permissionIds = await unitOfWork.Repository<RolePermission>().Query()
            .Where(item => roleIds.Contains(item.RoleId)).Select(item => item.PermissionId).Distinct().ToArrayAsync(cancellationToken);
        var permissions = await unitOfWork.Repository<Permission>().Query()
            .Where(item => permissionIds.Contains(item.Id)).ToListAsync(cancellationToken);
        var token = tokenService.Create(user, roles, permissions);
        return new AuthSession(token.Token, token.ExpiresAt, new AuthUser(user.Id, user.DisplayName, user.Email,
            roles.Select(item => item.Name).ToArray(), permissions.Select(item => item.PermissionKey).ToArray()),
            user.MustChangePassword);
    }

    private static async Task RotateRefreshTokenAsync(long userId, RefreshToken? previous, HttpContext context,
        IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var current = new RefreshToken
        {
            UserId = userId,
            TokenHash = HashToken(rawToken),
            ExpiresAt = DateTimeOffset.UtcNow.Add(RefreshLifetime),
            CreatedByIp = context.Connection.RemoteIpAddress?.ToString()
        };
        await unitOfWork.Repository<RefreshToken>().AddAsync(current, cancellationToken);
        if (previous is not null)
        {
            previous.RevokedAt = DateTimeOffset.UtcNow;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            previous.ReplacedByTokenId = current.Id;
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        context.Response.Cookies.Append(RefreshCookie, rawToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = IsSecureCookie(context),
            SameSite = RefreshCookieSameSite(context),
            Path = "/api/auth",
            Expires = current.ExpiresAt
        });
    }

    private static void DeleteRefreshCookie(HttpContext context) => context.Response.Cookies.Delete(RefreshCookie,
        new CookieOptions { HttpOnly = true, Secure = IsSecureCookie(context), SameSite = RefreshCookieSameSite(context), Path = "/api/auth" });

    private static bool IsSecureCookie(HttpContext context) =>
        context.Request.IsHttps || context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsProduction();

    private static SameSiteMode RefreshCookieSameSite(HttpContext context)
    {
        var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        return environment.IsProduction() || context.Request.IsHttps && environment.IsDevelopment()
            ? SameSiteMode.None
            : SameSiteMode.Lax;
    }

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
    private static bool TryUserId(ClaimsPrincipal principal, out long userId) =>
        long.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), out userId);

    public sealed record LoginRequest(string Email, string Password);
    public sealed record PasswordResetRequestRequest(string Email);
    public sealed record ProfileUpdateRequest(string DisplayName);
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
    private sealed record AuthSession(string AccessToken, DateTimeOffset ExpiresAt, AuthUser User, bool MustChangePassword);
    private sealed record AuthUser(long Id, string DisplayName, string Email, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);
}
