using Fenix.Application;
using Fenix.Domain;
using Fenix.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var sqlite = string.Equals(builder.Configuration["DATABASE_PROVIDER"], "SQLite", StringComparison.OrdinalIgnoreCase);
var connectionString = builder.Configuration["SQL_CONNECTION"];
if (!sqlite && string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("SQL_CONNECTION required for SQL Server.");

var configuredJwtKey = builder.Configuration["JWT_KEY"];
var jwtKeyBytes = string.IsNullOrWhiteSpace(configuredJwtKey)
    ? System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)
    : Encoding.UTF8.GetBytes(configuredJwtKey);
if (jwtKeyBytes.Length < 32)
    throw new InvalidOperationException("JWT_KEY must contain at least 32 bytes.");
var issuer = builder.Configuration["JWT_ISSUER"] ?? "FenixERP";
var audience = builder.Configuration["JWT_AUDIENCE"] ?? "FenixERP.Web";
var signingKey = new SymmetricSecurityKey(jwtKeyBytes);

builder.Services.AddDbContext<Store>(options =>
{
    if (sqlite)
        options.UseSqlite(builder.Configuration["SQLITE_CONNECTION"] ?? "Data Source=/tmp/fenixerp.db");
    else
        options.UseSqlServer(connectionString!);
});
builder.Services.AddScoped<ITenantRepository>(s => s.GetRequiredService<Store>());
builder.Services.AddScoped<IUnitOfWork>(s => s.GetRequiredService<Store>());
builder.Services.AddScoped<TenantCommands>();
builder.Services.AddScoped<TenantQueries>();
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 12,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();
if (string.IsNullOrWhiteSpace(configuredJwtKey))
    app.Logger.LogWarning("JWT_KEY is not set. Using an ephemeral demo signing key; all sessions will expire after process restarts.");
app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

using (var scope = app.Services.CreateScope())
{
    var store = scope.ServiceProvider.GetRequiredService<Store>();
    await InitializeDatabase(store);
}

app.MapGet("/health", async (Store db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "healthy" }) : Results.StatusCode(503));

var auth = app.MapGroup("/api/auth");
auth.MapPost("/register", async Task<IResult> (RegisterInput input, Store db,
    IPasswordHasher<AppUser> hasher, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(input.FullName) || input.FullName.Trim().Length is < 2 or > 100 ||
        !ValidEmail(input.Email) || input.Password is null || input.Password.Length is < 10 or > 128)
        return Results.BadRequest(new { error = "Use a valid name and email, and a password of 10-128 characters." });

    var email = input.Email.Trim().ToLowerInvariant();
    if (await db.Users.AnyAsync(u => u.Email == email, ct))
        return Results.Conflict(new { error = "An account with this email already exists." });

    var user = new AppUser { FullName = input.FullName.Trim(), Email = email };
    user.PasswordHash = hasher.HashPassword(user, input.Password);
    db.Users.Add(user);
    try { await db.SaveChangesAsync(ct); }
    catch (DbUpdateException ex) when (UniqueViolation(ex))
    {
        return Results.Conflict(new { error = "An account with this email already exists." });
    }
    return Results.Created("/api/auth/me", IssueToken(user, signingKey, issuer, audience));
}).RequireRateLimiting("auth");

auth.MapPost("/login", async Task<IResult> (LoginInput input, Store db,
    IPasswordHasher<AppUser> hasher, CancellationToken ct) =>
{
    if (!ValidEmail(input.Email) || string.IsNullOrEmpty(input.Password))
        return Results.Unauthorized();
    var email = input.Email.Trim().ToLowerInvariant();
    var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);
    if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();
    return Results.Ok(IssueToken(user, signingKey, issuer, audience));
}).RequireRateLimiting("auth");

auth.MapGet("/me", async Task<IResult> (ClaimsPrincipal principal, Store db, CancellationToken ct) =>
{
    var id = UserId(principal);
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
    return user is null ? Results.Unauthorized() :
        Results.Ok(new { user.Id, user.FullName, user.Email });
}).RequireAuthorization();

var tenants = app.MapGroup("/api/tenants").RequireAuthorization();
tenants.MapGet("/", async (ClaimsPrincipal principal, TenantQueries queries, CancellationToken ct,
    int skip = 0, int take = 50) =>
    Results.Ok(await queries.List(UserId(principal), Math.Max(0, skip), Math.Clamp(take, 1, 100), ct)));

tenants.MapGet("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal principal,
    TenantQueries queries, CancellationToken ct) =>
    await queries.Find(UserId(principal), id, ct) is { } tenant ? Results.Ok(tenant) : Results.NotFound());

tenants.MapPost("/", async Task<IResult> (TenantInput input, ClaimsPrincipal principal,
    TenantCommands commands, CancellationToken ct) =>
{
    if (!TenantCommands.Valid(input)) return Results.BadRequest(new { error = "Name and code are required; code must be 2-40 letters, digits, dashes or underscores." });
    try
    {
        var tenant = await commands.Create(UserId(principal), input, ct);
        return Results.Created("/api/tenants/" + tenant.Id, tenant);
    }
    catch (DbUpdateException ex) when (UniqueViolation(ex))
    {
        return Results.Conflict(new { error = "This tenant code already exists in your account." });
    }
});

tenants.MapPut("/{id:guid}", async Task<IResult> (Guid id, TenantInput input,
    ClaimsPrincipal principal, TenantCommands commands, CancellationToken ct) =>
{
    if (!TenantCommands.Valid(input)) return Results.BadRequest(new { error = "Invalid tenant name or code." });
    try
    {
        var tenant = await commands.Update(UserId(principal), id, input, ct);
        return tenant is null ? Results.NotFound() : Results.Ok(tenant);
    }
    catch (DbUpdateException ex) when (UniqueViolation(ex))
    {
        return Results.Conflict(new { error = "This tenant code already exists in your account." });
    }
});

tenants.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal,
    TenantCommands commands, CancellationToken ct) =>
    await commands.Delete(UserId(principal), id, ct) ? Results.NoContent() : Results.NotFound());

var admin = app.MapGroup("/api/admin").RequireAuthorization();
admin.MapGet("/overview", async Task<IResult> (ClaimsPrincipal principal, Store db, IConfiguration config, HttpRequest request, CancellationToken ct) =>
{
    var email = config["PLATFORM_ADMIN_EMAIL"];
    var secret = config["PLATFORM_ADMIN_SECRET"];
    if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32 || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(request.Headers["X-Admin-Secret"].ToString()))) return Results.StatusCode(403);
    var id = UserId(principal);
    if (string.IsNullOrWhiteSpace(email) || !await db.Users.AnyAsync(u => u.Id == id && u.Email == email.Trim().ToLowerInvariant(), ct))
        return Results.StatusCode(403);
    return Results.Ok(new { users = await db.Users.CountAsync(ct), tenants = await db.Tenants.CountAsync(ct), records = await db.BusinessRecords.CountAsync(ct) });
});
BusinessEndpoints.Map(app);
app.MapFallbackToFile("index.html");
app.Run();

static Guid UserId(ClaimsPrincipal principal) =>
    Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
        ?? throw new InvalidOperationException("Authenticated user ID is missing."));

static bool ValidEmail(string? email) =>
    email is not null && email.Length <= 254 &&
    Regex.IsMatch(email.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.CultureInvariant);

static bool UniqueViolation(DbUpdateException exception) =>
    exception.InnerException is SqliteException sqlite && sqlite.SqliteExtendedErrorCode is 2067 or 1555 ||
    exception.InnerException is SqlException sql && sql.Number is 2601 or 2627;

static AuthResult IssueToken(AppUser user, SymmetricSecurityKey key, string issuer, string audience)
{
    var expires = DateTime.UtcNow.AddHours(4);
    var jwt = new JwtSecurityToken(
        issuer: issuer,
        audience: audience,
        claims:
        [
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        ],
        notBefore: DateTime.UtcNow,
        expires: expires,
        signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    return new AuthResult(new JwtSecurityTokenHandler().WriteToken(jwt),
        user.FullName, user.Email, expires);
}

static async Task InitializeDatabase(Store store)
{
    await store.Database.EnsureCreatedAsync();
    if (!store.Database.IsSqlite()) return;
    await store.Database.ExecuteSqlRawAsync("""
      CREATE TABLE IF NOT EXISTS BusinessRecords (
        Id TEXT PRIMARY KEY NOT NULL, TenantId TEXT NOT NULL, Kind TEXT NOT NULL,
        Name TEXT NOT NULL, Code TEXT NOT NULL, Details TEXT NOT NULL, IsActive INTEGER NOT NULL,
        FOREIGN KEY(TenantId) REFERENCES Tenants(Id) ON DELETE CASCADE
      );
      """);
    await store.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_BusinessRecords_TenantId_Kind_Code ON BusinessRecords(TenantId,Kind,Code);");

    // Upgrade the original demo database without deleting existing tenant rows.
    await store.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "Users" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY,
            "FullName" TEXT NOT NULL,
            "Email" TEXT NOT NULL,
            "PasswordHash" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        );
        """);
    await store.Database.ExecuteSqlRawAsync(
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_Email" ON "Users" ("Email");""");

    var connection = store.Database.GetDbConnection();
    if (connection.State != ConnectionState.Open) await connection.OpenAsync();
    await using (var command = connection.CreateCommand())
    {
        command.CommandText = "PRAGMA table_info('Tenants');";
        await using var reader = await command.ExecuteReaderAsync();
        var hasOwnerColumn = false;
        while (await reader.ReadAsync())
            if (string.Equals(reader.GetString(1), "OwnerUserId", StringComparison.OrdinalIgnoreCase))
                hasOwnerColumn = true;
        await reader.CloseAsync();
        if (!hasOwnerColumn)
            await store.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Tenants" ADD COLUMN "OwnerUserId" TEXT NULL;""");
    }
    await store.Database.ExecuteSqlRawAsync("""DROP INDEX IF EXISTS "IX_Tenants_Code";""");
    await store.Database.ExecuteSqlRawAsync(
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Tenants_OwnerUserId_Code" ON "Tenants" ("OwnerUserId", "Code");""");
}

public record RegisterInput(string FullName, string Email, string Password);
public record LoginInput(string Email, string Password);
public record AuthResult(string Token, string FullName, string Email, DateTime ExpiresAt);
