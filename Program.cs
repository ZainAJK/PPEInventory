using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PpeInventory.Components;
using PpeInventory.Data;
using PpeInventory.Models;
using PpeInventory.Services;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.Cookie.Name = "AshInventory.Auth";
        options.ExpireTimeSpan = TimeSpan.FromHours(10);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=ppe_inventory.db";

builder.Services.AddDbContextFactory<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddScoped<PasswordHasher<AppUser>>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<InventoryService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DbInitializer.InitializeAsync(scope.ServiceProvider);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapPost("/auth/login", async (
    HttpContext httpContext,
    IDbContextFactory<ApplicationDbContext> dbFactory,
    PasswordHasher<AppUser> passwordHasher) =>
{
    var form = await httpContext.Request.ReadFormAsync();

    var userName = form["username"].ToString().Trim().ToLowerInvariant();
    var password = form["password"].ToString();
    var returnUrl = form["returnUrl"].ToString();

    await using var db = await dbFactory.CreateDbContextAsync();

    var user = await db.Users
        .AsNoTracking()
        .FirstOrDefaultAsync(x => x.IsActive && x.UserName.ToLower() == userName);

    if (user is null)
    {
        return Results.Redirect("/login?error=Invalid%20user%20name%20or%20password.");
    }

    var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);

    if (result == PasswordVerificationResult.Failed)
    {
        return Results.Redirect("/login?error=Invalid%20user%20name%20or%20password.");
    }

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.FullName),
        new("UserName", user.UserName),
        new(ClaimTypes.Role, user.Role)
    };

    if (user.ProjectId.HasValue)
    {
        claims.Add(new Claim("ProjectId", user.ProjectId.Value.ToString()));
    }

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await httpContext.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(10)
        });

    if (!string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith("/", StringComparison.Ordinal))
    {
        return Results.Redirect(returnUrl);
    }

    return Results.Redirect("/");
}).DisableAntiforgery();

app.MapGet("/auth/logout", async (HttpContext httpContext) =>
{
    await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    return Results.Redirect("/login");
});

app.MapGet("/admin/database-backup", [Authorize(Roles = AppRoles.Admin)] async () =>
{
    var dbPath = Path.Combine(Directory.GetCurrentDirectory(), "ppe_inventory.db");

    if (!File.Exists(dbPath))
    {
        dbPath = Path.Combine(AppContext.BaseDirectory, "ppe_inventory.db");
    }

    if (!File.Exists(dbPath))
    {
        return Results.NotFound("Database file was not found.");
    }

    var downloadName = $"ASH_Inventory_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db";
    var tempBackupPath = Path.Combine(
        Path.GetTempPath(),
        $"ASH_Inventory_Backup_{Guid.NewGuid():N}.db"
    );

    try
    {
        var sourceConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWrite
        }.ToString();

        var backupConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = tempBackupPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();

        await using var sourceConnection = new SqliteConnection(sourceConnectionString);
        await sourceConnection.OpenAsync();

        await using var backupConnection = new SqliteConnection(backupConnectionString);
        await backupConnection.OpenAsync();

        sourceConnection.BackupDatabase(backupConnection);

        var bytes = await File.ReadAllBytesAsync(tempBackupPath);

        return Results.File(
            bytes,
            "application/octet-stream",
            downloadName
        );
    }
    finally
    {
        if (File.Exists(tempBackupPath))
        {
            try
            {
                File.Delete(tempBackupPath);
            }
            catch
            {
                // Ignore temporary file delete errors.
            }
        }
    }
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();