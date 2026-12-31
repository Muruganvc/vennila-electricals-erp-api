namespace ERP.Api.Services;

public sealed class JwtTokenService(IConfiguration configuration)
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Creates a signed access token containing the user's roles and permissions.</summary>
    public (string Token, DateTimeOffset ExpiresAt) Create(AppUser user, IReadOnlyCollection<Role> roles, IReadOnlyCollection<Permission> permissions)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(AccessTokenLifetime);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new("must_change_password", user.MustChangePassword.ToString().ToLowerInvariant())
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role.Name)));
        claims.AddRange(permissions.Select(permission => new Claim("permission", permission.PermissionKey)));

        var key = GetSigningKey();
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"] ?? "Inventra.Api",
            audience: configuration["Jwt:Audience"] ?? "Inventra.Ui",
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);
        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    /// <summary>Returns the configured signing key or throws when it is missing or too short.</summary>
    public SymmetricSecurityKey GetSigningKey()
    {
        var configuredKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(configuredKey) || Encoding.UTF8.GetByteCount(configuredKey) < 32)
            throw new InvalidOperationException("Configure Jwt:SigningKey with at least 32 bytes before starting the API.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuredKey));
    }

    public string Issuer => configuration["Jwt:Issuer"] ?? "Inventra.Api";
    public string Audience => configuration["Jwt:Audience"] ?? "Inventra.Ui";
}
