using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PpeInventory.Models;

namespace PpeInventory.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider serviceProvider)
    {
        await using var db = await serviceProvider
            .GetRequiredService<IDbContextFactory<ApplicationDbContext>>()
            .CreateDbContextAsync();

        await db.Database.EnsureCreatedAsync();
        await ApplyV4SchemaUpdatesAsync(db);

        await SeedProjectsAsync(db);
        await SeedItemsAsync(db);
        await SeedAdminUserAsync(serviceProvider, db);
        await SeedWorkersFromOldIssueDataAsync(db);
    }

    private static async Task ApplyV4SchemaUpdatesAsync(ApplicationDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"Workers\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Workers\" PRIMARY KEY AUTOINCREMENT, \"WorkerName\" TEXT NOT NULL, \"CNIC\" TEXT NOT NULL, \"ProjectId\" INTEGER NOT NULL, \"Phone\" TEXT NULL, \"IsActive\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL, CONSTRAINT \"FK_Workers_Projects_ProjectId\" FOREIGN KEY (\"ProjectId\") REFERENCES \"Projects\" (\"Id\") ON DELETE RESTRICT)");
        await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Workers_CNIC\" ON \"Workers\" (\"CNIC\")");
        await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_Workers_ProjectId\" ON \"Workers\" (\"ProjectId\")");

        if (!await ColumnExistsAsync(db, "IssueEntries", "WorkerId"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"IssueEntries\" ADD COLUMN \"WorkerId\" INTEGER NULL");
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_IssueEntries_WorkerId\" ON \"IssueEntries\" (\"WorkerId\")");
        }

        if (!await ColumnExistsAsync(db, "ReturnEntries", "WorkerId"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ReturnEntries\" ADD COLUMN \"WorkerId\" INTEGER NULL");
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_ReturnEntries_WorkerId\" ON \"ReturnEntries\" (\"WorkerId\")");
        }
        if (!await ColumnExistsAsync(db, "IssueEntries", "Rate"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"IssueEntries\" ADD COLUMN \"Rate\" REAL NOT NULL DEFAULT 0");
        }

        if (!await ColumnExistsAsync(db, "IssueEntries", "Total"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"IssueEntries\" ADD COLUMN \"Total\" REAL NOT NULL DEFAULT 0");
        }
    }

    private static async Task<bool> ColumnExistsAsync(ApplicationDbContext db, string tableName, string columnName)
    {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State == System.Data.ConnectionState.Closed;
        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{tableName.Replace("'", "''")}')";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                if (shouldClose)
                {
                    await connection.CloseAsync();
                }
                return true;
            }
        }

        if (shouldClose)
        {
            await connection.CloseAsync();
        }
        return false;
    }

    private static async Task SeedProjectsAsync(ApplicationDbContext db)
    {
        if (await db.Projects.AnyAsync())
        {
            return;
        }

        db.Projects.Add(new Project
        {
            ProjectName = "General",
            ProjectCode = "GEN",
            IsActive = true
        });

        await db.SaveChangesAsync();
    }

    private static async Task SeedItemsAsync(ApplicationDbContext db)
    {
        if (await db.Items.AnyAsync())
        {
            return;
        }

        var seedPath = Path.Combine(AppContext.BaseDirectory, "Data", "Seed", "items-seed.json");
        if (!File.Exists(seedPath))
        {
            seedPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "Seed", "items-seed.json");
        }

        if (!File.Exists(seedPath))
        {
            return;
        }

        await using var stream = File.OpenRead(seedPath);
        var seedItems = await JsonSerializer.DeserializeAsync<List<SeedItem>>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [];

        var items = seedItems
            .Where(x => !string.IsNullOrWhiteSpace(x.ItemCode) && !string.IsNullOrWhiteSpace(x.ItemTitle))
            .GroupBy(x => x.ItemCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var item = g.First();
                return new InventoryItem
                {
                    ItemCode = item.ItemCode.Trim(),
                    ItemTitle = item.ItemTitle.Trim(),
                    Unit = string.IsNullOrWhiteSpace(item.Unit) ? "Nos" : item.Unit.Trim(),
                    IsActive = true
                };
            })
            .ToList();

        db.Items.AddRange(items);
        await db.SaveChangesAsync();
    }

    private static async Task SeedAdminUserAsync(IServiceProvider serviceProvider, ApplicationDbContext db)
    {
        if (await db.Users.AnyAsync())
        {
            return;
        }

        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var passwordHasher = serviceProvider.GetRequiredService<PasswordHasher<AppUser>>();

        var admin = new AppUser
        {
            FullName = configuration["DefaultAdmin:FullName"] ?? "System Administrator",
            UserName = configuration["DefaultAdmin:UserName"] ?? "admin",
            Role = AppRoles.Admin,
            IsActive = true
        };

        admin.PasswordHash = passwordHasher.HashPassword(admin, configuration["DefaultAdmin:Password"] ?? "Admin@12345");

        db.Users.Add(admin);
        await db.SaveChangesAsync();
    }

    private static async Task SeedWorkersFromOldIssueDataAsync(ApplicationDbContext db)
    {
        var issueWorkers = await db.IssueEntries
            .Where(x => x.WorkerId == null && x.WorkerCNIC != "")
            .Select(x => new { x.WorkerName, CNIC = x.WorkerCNIC, x.ProjectId })
            .ToListAsync();

        var returnWorkers = await db.ReturnEntries
            .Where(x => x.WorkerId == null && x.WorkerCNIC != "")
            .Select(x => new { x.WorkerName, CNIC = x.WorkerCNIC, x.ProjectId })
            .ToListAsync();

        var legacyWorkers = issueWorkers.Concat(returnWorkers)
            .Where(x => !string.IsNullOrWhiteSpace(x.CNIC) && !string.IsNullOrWhiteSpace(x.WorkerName))
            .GroupBy(x => x.CNIC.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        if (legacyWorkers.Count == 0)
        {
            return;
        }

        var existingCnics = await db.Workers.Select(x => x.CNIC).ToListAsync();
        var existingSet = existingCnics.Select(x => x.Trim().ToLowerInvariant()).ToHashSet();

        foreach (var worker in legacyWorkers)
        {
            var cnic = worker.CNIC.Trim();
            if (existingSet.Contains(cnic.ToLowerInvariant()))
            {
                continue;
            }

            db.Workers.Add(new Worker
            {
                WorkerName = worker.WorkerName.Trim(),
                CNIC = cnic,
                ProjectId = worker.ProjectId,
                IsActive = true,
                CreatedAt = DateTime.Now
            });
            existingSet.Add(cnic.ToLowerInvariant());
        }

        await db.SaveChangesAsync();

        var workerMap = await db.Workers.ToDictionaryAsync(x => x.CNIC, x => x.Id);
        var legacyIssues = await db.IssueEntries.Where(x => x.WorkerId == null && x.WorkerCNIC != "").ToListAsync();
        foreach (var issue in legacyIssues)
        {
            if (workerMap.TryGetValue(issue.WorkerCNIC.Trim(), out var workerId))
            {
                issue.WorkerId = workerId;
            }
        }

        var legacyReturns = await db.ReturnEntries.Where(x => x.WorkerId == null && x.WorkerCNIC != "").ToListAsync();
        foreach (var ret in legacyReturns)
        {
            if (workerMap.TryGetValue(ret.WorkerCNIC.Trim(), out var workerId))
            {
                ret.WorkerId = workerId;
            }
        }

        await db.SaveChangesAsync();
    }
}
