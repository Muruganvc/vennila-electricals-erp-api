var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentUserService, HttpCurrentUserService>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new OpenApiInfo
        {
            Title = "Inventra ERP API",
            Version = "v1",
            Description = "Minimal API for Inventra ERP. Authenticate using /api/auth/login and authorize requests with the returned bearer token."
        };
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                In = ParameterLocation.Header,
                BearerFormat = "JWT",
                Description = "Paste the access token returned by /api/auth/login."
            }
        };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var isAnonymous = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<IAllowAnonymous>()
            .Any();
        if (!isAnonymous)
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }
        return Task.CompletedTask;
    });
});
builder.Services.AddProblemDetails();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes
        .Concat(["text/csv"])
        .Distinct(StringComparer.OrdinalIgnoreCase);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);
builder.Services.AddRateLimiter(options => options.AddGuestOrderRateLimit());
var allowedOrigins = builder.Configuration["Cors:AllowedOrigins"]?
    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
    ?? [];
var hasConfiguredOrigins = allowedOrigins.Length > 0;
allowedOrigins = [.. allowedOrigins
    .Concat(["https://localhost", "capacitor://localhost"])
    .Distinct(StringComparer.OrdinalIgnoreCase)];
if (builder.Environment.IsDevelopment())
    allowedOrigins = [.. allowedOrigins
        .Concat(["http://localhost:4200", "https://localhost:4200"])
        .Distinct(StringComparer.OrdinalIgnoreCase)];
builder.Services.AddCors(options => options.AddPolicy("Angular", policy =>
    policy.WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
builder.Services.AddSingleton<IProductImageStorage, LocalProductImageStorage>();
var tokenService = new JwtTokenService(builder.Configuration);
var signingKey = tokenService.GetSigningKey();
builder.Services.AddSingleton(tokenService);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = tokenService.Issuer,
        ValidateAudience = true,
        ValidAudience = tokenService.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = signingKey,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

var app = builder.Build();

if (!hasConfiguredOrigins)
    app.Logger.LogWarning("Cors:AllowedOrigins is not configured; only built-in local and packaged Capacitor app origins will be allowed.");

app.UseExceptionHandler();
    app.UseResponseCompression();
    app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("Angular");
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value;
    var allowedWhilePasswordChangeRequired = string.Equals(path, "/api/auth/login", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/auth/refresh", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/auth/logout", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/auth/change-password", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/auth/password-reset-request", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/database-info", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/guest-orders/pending-count", StringComparison.OrdinalIgnoreCase);
    if (context.User.HasClaim("must_change_password", "true") && !allowedWhilePasswordChangeRequired)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error = "password_change_required" });
        return;
    }

    await next();
});
app.UseAuthorization();

app.MapOpenApi();
app.MapScalarApiReference("/swagger", options => options
    .WithTitle("Inventra ERP API")
    .WithOpenApiRoutePattern("/openapi/{documentName}.json")
    .AddPreferredSecuritySchemes("Bearer"));

app.MapInventraApi();

app.Run();
