namespace ERP.Api.Services;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
