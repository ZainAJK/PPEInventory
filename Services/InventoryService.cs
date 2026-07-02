using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PpeInventory.Data;
using PpeInventory.Models;

namespace PpeInventory.Services;

public class InventoryService
{
    private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
    private readonly CurrentUserService _currentUserService;
    private readonly PasswordHasher<AppUser> _passwordHasher;

    public InventoryService(
        IDbContextFactory<ApplicationDbContext> dbFactory,
        CurrentUserService currentUserService,
        PasswordHasher<AppUser> passwordHasher)
    {
        _dbFactory = dbFactory;
        _currentUserService = currentUserService;
        _passwordHasher = passwordHasher;
    }

    public async Task<CurrentUserInfo> CurrentUserAsync() => await _currentUserService.GetCurrentUserAsync();

    public async Task<List<InventoryItem>> GetItemsAsync(string? search = null, int take = 150)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.Items.AsNoTracking().Where(x => x.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CleanItemSearchTerm(search);
            query = query.Where(x => x.ItemTitle.ToLower().Contains(term) || x.ItemCode.ToLower().Contains(term));
        }

        return await query.OrderBy(x => x.ItemTitle).Take(take).ToListAsync();
    }

    public async Task<InventoryItem?> FindItemFromInputAsync(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var raw = input.Trim();
        var code = ExtractItemCode(raw);
        var term = CleanItemSearchTerm(raw);

        await using var db = await _dbFactory.CreateDbContextAsync();

        var item = await db.Items.AsNoTracking().Where(x => x.IsActive)
            .FirstOrDefaultAsync(x => x.ItemCode.ToLower() == code.ToLower());

        if (item is not null)
        {
            return item;
        }

        item = await db.Items.AsNoTracking().Where(x => x.IsActive)
            .FirstOrDefaultAsync(x => x.ItemTitle.ToLower() == raw.ToLower());

        if (item is not null)
        {
            return item;
        }

        var matches = await db.Items.AsNoTracking()
            .Where(x => x.IsActive && (x.ItemTitle.ToLower().Contains(term) || x.ItemCode.ToLower().Contains(term)))
            .OrderBy(x => x.ItemTitle)
            .Take(2)
            .ToListAsync();

        return matches.Count == 1 ? matches[0] : null;
    }

    private static string CleanItemSearchTerm(string search)
    {
        search = search.Trim().ToLowerInvariant();
        var code = ExtractItemCode(search);
        if (!string.IsNullOrWhiteSpace(code) && code != search)
        {
            return code.ToLowerInvariant();
        }

        return search.Replace("(", " ").Replace(")", " ").Replace("-", " ").Trim();
    }

    private static string ExtractItemCode(string input)
    {
        var value = input.Trim();
        var dashIndex = value.IndexOf(" - ", StringComparison.Ordinal);
        if (dashIndex > 0)
        {
            return value[..dashIndex].Trim();
        }

        var firstSpace = value.IndexOf(' ');
        if (firstSpace > 0)
        {
            var possibleCode = value[..firstSpace].Trim();
            if (possibleCode.All(char.IsLetterOrDigit))
            {
                return possibleCode;
            }
        }

        return value;
    }

    public async Task<int> GetTotalItemCountAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Items.CountAsync(x => x.IsActive);
    }

    public async Task<List<Project>> GetProjectsForCurrentUserAsync()
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.Projects.AsNoTracking().Where(x => x.IsActive);

        if (!currentUser.CanAccessAllProjects)
        {
            if (currentUser.ProjectId.HasValue)
            {
                query = query.Where(x => x.Id == currentUser.ProjectId.Value);
            }
            else
            {
                return [];
            }
        }

        return await query.OrderBy(x => x.ProjectName).ToListAsync();
    }

    public async Task<List<Project>> GetAllProjectsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Projects.AsNoTracking().OrderBy(x => x.ProjectName).ToListAsync();
    }

    public async Task<(bool Success, string Message)> AddItemAsync(InventoryItem item)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageItems)
        {
            return (false, "You do not have permission to manage items.");
        }

        item.ItemCode = item.ItemCode.Trim();
        item.ItemTitle = item.ItemTitle.Trim();
        item.Unit = string.IsNullOrWhiteSpace(item.Unit) ? "Nos" : item.Unit.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();

        var exists = await db.Items.AnyAsync(x => x.ItemCode.ToLower() == item.ItemCode.ToLower());
        if (exists)
        {
            return (false, "Item code already exists.");
        }

        db.Items.Add(item);
        await db.SaveChangesAsync();
        return (true, "Item saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateItemAsync(InventoryItem item)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can edit items.");
        }

        item.ItemCode = item.ItemCode.Trim();
        item.ItemTitle = item.ItemTitle.Trim();
        item.Unit = string.IsNullOrWhiteSpace(item.Unit) ? "Nos" : item.Unit.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Items.FirstOrDefaultAsync(x => x.Id == item.Id);
        if (existing is null)
        {
            return (false, "Item not found.");
        }

        var codeExists = await db.Items.AnyAsync(x => x.Id != item.Id && x.ItemCode.ToLower() == item.ItemCode.ToLower());
        if (codeExists)
        {
            return (false, "Item code already exists.");
        }

        existing.ItemCode = item.ItemCode;
        existing.ItemTitle = item.ItemTitle;
        existing.Unit = item.Unit;
        existing.IsActive = item.IsActive;
        await db.SaveChangesAsync();
        return (true, "Item updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteItemAsync(int itemId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can delete items.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.Items.FirstOrDefaultAsync(x => x.Id == itemId);
        if (item is null)
        {
            return (false, "Item not found.");
        }

        var hasEntries = await db.PurchaseEntries.AnyAsync(x => x.ItemId == itemId)
            || await db.IssueEntries.AnyAsync(x => x.ItemId == itemId)
            || await db.ReturnEntries.AnyAsync(x => x.ItemId == itemId);
        if (hasEntries)
        {
            return (false, "This item has purchase, issue, or return entries. Delete those entries first, then delete the item.");
        }

        db.Items.Remove(item);
        await db.SaveChangesAsync();
        return (true, "Item deleted successfully.");
    }

    public async Task<(bool Success, string Message)> AddProjectAsync(Project project)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can manage projects.");
        }

        project.ProjectName = project.ProjectName.Trim();
        project.ProjectCode = string.IsNullOrWhiteSpace(project.ProjectCode) ? null : project.ProjectCode.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var exists = await db.Projects.AnyAsync(x => x.ProjectName.ToLower() == project.ProjectName.ToLower());
        if (exists)
        {
            return (false, "Project name already exists.");
        }

        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return (true, "Project saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateProjectAsync(Project project)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can edit projects.");
        }

        project.ProjectName = project.ProjectName.Trim();
        project.ProjectCode = string.IsNullOrWhiteSpace(project.ProjectCode) ? null : project.ProjectCode.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Projects.FirstOrDefaultAsync(x => x.Id == project.Id);
        if (existing is null)
        {
            return (false, "Project not found.");
        }

        var exists = await db.Projects.AnyAsync(x => x.Id != project.Id && x.ProjectName.ToLower() == project.ProjectName.ToLower());
        if (exists)
        {
            return (false, "Project name already exists.");
        }

        existing.ProjectName = project.ProjectName;
        existing.ProjectCode = project.ProjectCode;
        existing.IsActive = project.IsActive;
        await db.SaveChangesAsync();
        return (true, "Project updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteProjectAsync(int projectId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can delete projects.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == projectId);
        if (project is null)
        {
            return (false, "Project not found.");
        }

        var hasEntries = await db.PurchaseEntries.AnyAsync(x => x.ProjectId == projectId)
            || await db.IssueEntries.AnyAsync(x => x.ProjectId == projectId)
            || await db.ReturnEntries.AnyAsync(x => x.ProjectId == projectId);
        if (hasEntries)
        {
            return (false, "This project has purchase, issue, or return entries. Delete those entries first, then delete the project.");
        }

        var hasUsers = await db.Users.AnyAsync(x => x.ProjectId == projectId);
        if (hasUsers)
        {
            return (false, "This project is assigned to one or more users. Delete or reassign those users first.");
        }

        var hasWorkers = await db.Workers.AnyAsync(x => x.ProjectId == projectId);
        if (hasWorkers)
        {
            return (false, "This project is assigned to one or more workers. Delete or reassign those workers first.");
        }

        db.Projects.Remove(project);
        await db.SaveChangesAsync();
        return (true, "Project deleted successfully.");
    }

    public async Task<List<AppUser>> GetUsersAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().Include(x => x.Project).OrderBy(x => x.FullName).ToListAsync();
    }

    public async Task<(bool Success, string Message)> CreateUserAsync(AppUser user, string password)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can create users.");
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            return (false, "Password must be at least 6 characters.");
        }

        user.UserName = user.UserName.Trim().ToLowerInvariant();
        user.FullName = user.FullName.Trim();

        if ((user.Role == AppRoles.ProjectUser || user.Role == AppRoles.Viewer) && !user.ProjectId.HasValue)
        {
            return (false, "Please assign a project to this user.");
        }

        if (user.Role == AppRoles.Admin || user.Role == AppRoles.Purchase)
        {
            user.ProjectId = null;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (await db.Users.AnyAsync(x => x.UserName == user.UserName))
        {
            return (false, "User name already exists.");
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (true, "User created successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateUserAsync(AppUser user, string? newPassword)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can edit users.");
        }

        user.UserName = user.UserName.Trim().ToLowerInvariant();
        user.FullName = user.FullName.Trim();

        if ((user.Role == AppRoles.ProjectUser || user.Role == AppRoles.Viewer) && !user.ProjectId.HasValue)
        {
            return (false, "Please assign a project to this user.");
        }

        if (user.Role == AppRoles.Admin || user.Role == AppRoles.Purchase)
        {
            user.ProjectId = null;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Users.FirstOrDefaultAsync(x => x.Id == user.Id);
        if (existing is null)
        {
            return (false, "User not found.");
        }

        var userNameExists = await db.Users.AnyAsync(x => x.Id != user.Id && x.UserName == user.UserName);
        if (userNameExists)
        {
            return (false, "User name already exists.");
        }

        existing.FullName = user.FullName;
        existing.UserName = user.UserName;
        existing.Role = user.Role;
        existing.ProjectId = user.ProjectId;
        existing.IsActive = user.IsActive;

        if (!string.IsNullOrWhiteSpace(newPassword))
        {
            if (newPassword.Length < 6)
            {
                return (false, "Password must be at least 6 characters.");
            }

            existing.PasswordHash = _passwordHasher.HashPassword(existing, newPassword);
        }

        await db.SaveChangesAsync();
        return (true, "User updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteUserAsync(int userId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can delete users.");
        }

        if (currentUser.UserId == userId)
        {
            return (false, "You cannot delete your own logged-in admin account.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId);
        if (user is null)
        {
            return (false, "User not found.");
        }

        db.Users.Remove(user);
        await db.SaveChangesAsync();
        return (true, "User deleted successfully.");
    }

    public async Task<List<Worker>> GetWorkersAsync(string? search = null, int? projectId = null, int take = 200)
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.Workers.AsNoTracking().Include(x => x.Project).AsQueryable();

        if (!currentUser.CanAccessAllProjects)
        {
            if (currentUser.ProjectId.HasValue)
            {
                query = query.Where(x => x.ProjectId == currentUser.ProjectId.Value);
            }
            else
            {
                return [];
            }
        }

        if (projectId.HasValue && projectId.Value > 0)
        {
            query = query.Where(x => x.ProjectId == projectId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x => x.WorkerName.ToLower().Contains(term) || x.CNIC.ToLower().Contains(term));
        }

        return await query.OrderBy(x => x.WorkerName).Take(take).ToListAsync();
    }

    public async Task<Worker?> GetWorkerAsync(int workerId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Workers.AsNoTracking().Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == workerId);
    }

    public async Task<(bool Success, string Message)> AddWorkerAsync(Worker worker)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanIssueReturn || currentUser.IsViewer)
        {
            return (false, "You do not have permission to add workers.");
        }

        if (!currentUser.CanAccessAllProjects)
        {
            if (!currentUser.ProjectId.HasValue || worker.ProjectId != currentUser.ProjectId.Value)
            {
                return (false, "You can add workers only for your assigned project.");
            }
        }

        worker.WorkerName = worker.WorkerName.Trim();
        worker.CNIC = worker.CNIC.Trim();
        worker.Phone = string.IsNullOrWhiteSpace(worker.Phone) ? null : worker.Phone.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (await db.Workers.AnyAsync(x => x.CNIC.ToLower() == worker.CNIC.ToLower()))
        {
            return (false, "Worker CNIC already exists.");
        }

        if (!await db.Projects.AnyAsync(x => x.Id == worker.ProjectId && x.IsActive))
        {
            return (false, "Invalid project selected.");
        }

        db.Workers.Add(worker);
        await db.SaveChangesAsync();
        return (true, "Worker saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateWorkerAsync(Worker worker)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can edit workers.");
        }

        worker.WorkerName = worker.WorkerName.Trim();
        worker.CNIC = worker.CNIC.Trim();
        worker.Phone = string.IsNullOrWhiteSpace(worker.Phone) ? null : worker.Phone.Trim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Workers.FirstOrDefaultAsync(x => x.Id == worker.Id);
        if (existing is null)
        {
            return (false, "Worker not found.");
        }

        if (await db.Workers.AnyAsync(x => x.Id != worker.Id && x.CNIC.ToLower() == worker.CNIC.ToLower()))
        {
            return (false, "Worker CNIC already exists.");
        }

        var oldCnic = existing.CNIC;
        existing.WorkerName = worker.WorkerName;
        existing.CNIC = worker.CNIC;
        existing.ProjectId = worker.ProjectId;
        existing.Phone = worker.Phone;
        existing.IsActive = worker.IsActive;

        var issueEntries = await db.IssueEntries.Where(x => x.WorkerId == worker.Id || x.WorkerCNIC == oldCnic).ToListAsync();
        foreach (var issue in issueEntries)
        {
            issue.WorkerId = worker.Id;
            issue.WorkerName = worker.WorkerName;
            issue.WorkerCNIC = worker.CNIC;
        }

        var returnEntries = await db.ReturnEntries.Where(x => x.WorkerId == worker.Id || x.WorkerCNIC == oldCnic).ToListAsync();
        foreach (var ret in returnEntries)
        {
            ret.WorkerId = worker.Id;
            ret.WorkerName = worker.WorkerName;
            ret.WorkerCNIC = worker.CNIC;
        }

        await db.SaveChangesAsync();
        return (true, "Worker updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteWorkerAsync(int workerId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup)
        {
            return (false, "Only admin can delete workers.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var worker = await db.Workers.FirstOrDefaultAsync(x => x.Id == workerId);
        if (worker is null)
        {
            return (false, "Worker not found.");
        }

        var hasEntries = await db.IssueEntries.AnyAsync(x => x.WorkerId == workerId || x.WorkerCNIC == worker.CNIC)
            || await db.ReturnEntries.AnyAsync(x => x.WorkerId == workerId || x.WorkerCNIC == worker.CNIC);
        if (hasEntries)
        {
            return (false, "This worker has issue or return entries. Delete those entries first, then delete the worker.");
        }

        db.Workers.Remove(worker);
        await db.SaveChangesAsync();
        return (true, "Worker deleted successfully.");
    }

    public async Task<List<PurchaseEntry>> GetPurchaseEntriesAsync(int take = 200)
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.PurchaseEntries.AsNoTracking().Include(x => x.Item).Include(x => x.Project).AsQueryable();
        query = ApplyProjectAccess(query, currentUser);
        return await query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(take).ToListAsync();
    }

    private static IQueryable<PurchaseEntry> ApplyProjectAccess(IQueryable<PurchaseEntry> query, CurrentUserInfo currentUser)
    {
        if (!currentUser.CanAccessAllProjects)
        {
            query = currentUser.ProjectId.HasValue ? query.Where(x => x.ProjectId == currentUser.ProjectId.Value) : query.Where(x => false);
        }
        return query;
    }

    private static IQueryable<IssueEntry> ApplyProjectAccess(IQueryable<IssueEntry> query, CurrentUserInfo currentUser)
    {
        if (!currentUser.CanAccessAllProjects)
        {
            query = currentUser.ProjectId.HasValue ? query.Where(x => x.ProjectId == currentUser.ProjectId.Value) : query.Where(x => false);
        }
        return query;
    }

    private static IQueryable<ReturnEntry> ApplyProjectAccess(IQueryable<ReturnEntry> query, CurrentUserInfo currentUser)
    {
        if (!currentUser.CanAccessAllProjects)
        {
            query = currentUser.ProjectId.HasValue ? query.Where(x => x.ProjectId == currentUser.ProjectId.Value) : query.Where(x => false);
        }
        return query;
    }

    public async Task<(bool Success, string Message)> AddPurchaseAsync(PurchaseEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanPurchase)
        {
            return (false, "You do not have permission to add purchase entries.");
        }

        entry.Total = entry.Quantity * entry.Rate;
        entry.CreatedAt = DateTime.Now;

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await db.Items.AnyAsync(x => x.Id == entry.ItemId && x.IsActive)) return (false, "Invalid item selected.");
        if (!await db.Projects.AnyAsync(x => x.Id == entry.ProjectId && x.IsActive)) return (false, "Invalid project selected.");

        db.PurchaseEntries.Add(entry);
        await db.SaveChangesAsync();
        return (true, "Purchase entry saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdatePurchaseEntryAsync(PurchaseEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can edit purchase entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.PurchaseEntries.FirstOrDefaultAsync(x => x.Id == entry.Id);
        if (existing is null) return (false, "Purchase entry not found.");
        if (!await db.Items.AnyAsync(x => x.Id == entry.ItemId && x.IsActive)) return (false, "Invalid item selected.");
        if (!await db.Projects.AnyAsync(x => x.Id == entry.ProjectId && x.IsActive)) return (false, "Invalid project selected.");

        var stockAfterUpdate = await CalculateStockBalanceAsync(db, entry.ItemId, entry.ProjectId, excludePurchaseEntryId: entry.Id, extraPurchaseQuantity: entry.Quantity);
        if (stockAfterUpdate < 0) return (false, "This change would make stock negative. Please adjust issue/return entries first.");

        existing.Date = entry.Date;
        existing.ItemId = entry.ItemId;
        existing.ProjectId = entry.ProjectId;
        existing.Quantity = entry.Quantity;
        existing.Rate = entry.Rate;
        existing.Total = entry.Quantity * entry.Rate;
        await db.SaveChangesAsync();
        return (true, "Purchase entry updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeletePurchaseEntryAsync(int entryId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can delete purchase entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var entry = await db.PurchaseEntries.FirstOrDefaultAsync(x => x.Id == entryId);
        if (entry is null) return (false, "Purchase entry not found.");

        var stockAfterDelete = await CalculateStockBalanceAsync(db, entry.ItemId, entry.ProjectId, excludePurchaseEntryId: entry.Id);
        if (stockAfterDelete < 0) return (false, "This purchase cannot be deleted because issued stock would become greater than available stock.");

        db.PurchaseEntries.Remove(entry);
        await db.SaveChangesAsync();
        return (true, "Purchase entry deleted successfully.");
    }

    public async Task<List<IssueEntry>> GetIssueEntriesAsync(int take = 200)
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.IssueEntries.AsNoTracking().Include(x => x.Item).Include(x => x.Project).Include(x => x.Worker).AsQueryable();
        query = ApplyProjectAccess(query, currentUser);
        return await query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(take).ToListAsync();
    }

    public async Task<(bool Success, string Message)> AddIssueAsync(IssueEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanIssueReturn || currentUser.IsViewer) return (false, "You do not have permission to add issue entries.");
        if (!currentUser.CanAccessAllProjects && (!currentUser.ProjectId.HasValue || entry.ProjectId != currentUser.ProjectId.Value)) return (false, "You can issue stock only for your assigned project.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var worker = await db.Workers.FirstOrDefaultAsync(x => x.Id == entry.WorkerId && x.IsActive);
        if (worker is null) return (false, "Please select a valid worker.");
        if (worker.ProjectId != entry.ProjectId) return (false, "Selected worker does not belong to selected project.");

        var balance = await CalculateStockBalanceAsync(db, entry.ItemId, entry.ProjectId);
        if (entry.Quantity > balance) return (false, $"Available stock is {balance:N2}. Issue quantity cannot be greater than available stock.");

        entry.WorkerId = worker.Id;
        entry.WorkerName = worker.WorkerName;
        entry.WorkerCNIC = worker.CNIC;
        entry.Total = entry.Quantity * entry.Rate;
        entry.CreatedAt = DateTime.Now;
        db.IssueEntries.Add(entry);
        await db.SaveChangesAsync();
        return (true, "Issue entry saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateIssueEntryAsync(IssueEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can edit issue entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.IssueEntries.FirstOrDefaultAsync(x => x.Id == entry.Id);
        if (existing is null) return (false, "Issue entry not found.");

        var worker = await db.Workers.FirstOrDefaultAsync(x => x.Id == entry.WorkerId && x.IsActive);
        if (worker is null) return (false, "Please select a valid worker.");
        if (worker.ProjectId != entry.ProjectId) return (false, "Selected worker does not belong to selected project.");

        var balance = await CalculateStockBalanceAsync(db, entry.ItemId, entry.ProjectId, excludeIssueEntryId: entry.Id);
        if (entry.Quantity > balance) return (false, $"Available stock is {balance:N2}. Issue quantity cannot be greater than available stock.");

        var returnedByWorker = await db.ReturnEntries
            .Where(x => x.ItemId == entry.ItemId && x.ProjectId == entry.ProjectId && (x.WorkerId == worker.Id || x.WorkerCNIC == worker.CNIC))
            .SumAsync(x => (double?)x.Quantity) ?? 0;
        if (returnedByWorker > entry.Quantity) return (false, $"This worker already has {returnedByWorker:N2} returned quantity for this item. Issue quantity cannot be less than returned quantity.");

        existing.Date = entry.Date;
        existing.ItemId = entry.ItemId;
        existing.ProjectId = entry.ProjectId;
        existing.WorkerId = worker.Id;
        existing.Quantity = entry.Quantity;
        existing.Rate = entry.Rate;
        existing.Total = entry.Quantity * entry.Rate;
        existing.WorkerName = worker.WorkerName;
        existing.WorkerCNIC = worker.CNIC;
        await db.SaveChangesAsync();
        return (true, "Issue entry updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteIssueEntryAsync(int entryId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can delete issue entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var entry = await db.IssueEntries.FirstOrDefaultAsync(x => x.Id == entryId);
        if (entry is null) return (false, "Issue entry not found.");

        var otherIssued = await db.IssueEntries
            .Where(x => x.Id != entry.Id && x.ItemId == entry.ItemId && x.ProjectId == entry.ProjectId && (x.WorkerId == entry.WorkerId || x.WorkerCNIC == entry.WorkerCNIC))
            .SumAsync(x => (double?)x.Quantity) ?? 0;
        var returned = await db.ReturnEntries
            .Where(x => x.ItemId == entry.ItemId && x.ProjectId == entry.ProjectId && (x.WorkerId == entry.WorkerId || x.WorkerCNIC == entry.WorkerCNIC))
            .SumAsync(x => (double?)x.Quantity) ?? 0;
        if (returned > otherIssued) return (false, "This issue cannot be deleted because the worker has return entries against it. Delete or adjust return entries first.");

        db.IssueEntries.Remove(entry);
        await db.SaveChangesAsync();
        return (true, "Issue entry deleted successfully.");
    }

    public async Task<List<ReturnEntry>> GetReturnEntriesAsync(int take = 200)
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.ReturnEntries.AsNoTracking().Include(x => x.Item).Include(x => x.Project).Include(x => x.Worker).AsQueryable();
        query = ApplyProjectAccess(query, currentUser);
        return await query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(take).ToListAsync();
    }

    public async Task<(bool Success, string Message)> AddReturnAsync(ReturnEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanIssueReturn || currentUser.IsViewer) return (false, "You do not have permission to add return entries.");
        if (!currentUser.CanAccessAllProjects && (!currentUser.ProjectId.HasValue || entry.ProjectId != currentUser.ProjectId.Value)) return (false, "You can return stock only for your assigned project.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var worker = await db.Workers.FirstOrDefaultAsync(x => x.Id == entry.WorkerId && x.IsActive);
        if (worker is null) return (false, "Please select a valid worker.");
        if (worker.ProjectId != entry.ProjectId) return (false, "Selected worker does not belong to selected project.");

        var workerBalance = await CalculateWorkerOutstandingAsync(db, entry.ItemId, entry.ProjectId, worker.CNIC);
        if (entry.Quantity > workerBalance) return (false, $"This worker has only {workerBalance:N2} outstanding quantity for this item.");

        entry.WorkerId = worker.Id;
        entry.WorkerName = worker.WorkerName;
        entry.WorkerCNIC = worker.CNIC;
        entry.CreatedAt = DateTime.Now;
        db.ReturnEntries.Add(entry);
        await db.SaveChangesAsync();
        return (true, "Return entry saved successfully.");
    }

    public async Task<(bool Success, string Message)> UpdateReturnEntryAsync(ReturnEntry entry)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can edit return entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.ReturnEntries.FirstOrDefaultAsync(x => x.Id == entry.Id);
        if (existing is null) return (false, "Return entry not found.");

        var worker = await db.Workers.FirstOrDefaultAsync(x => x.Id == entry.WorkerId && x.IsActive);
        if (worker is null) return (false, "Please select a valid worker.");
        if (worker.ProjectId != entry.ProjectId) return (false, "Selected worker does not belong to selected project.");

        var workerBalance = await CalculateWorkerOutstandingAsync(db, entry.ItemId, entry.ProjectId, worker.CNIC, excludeReturnEntryId: entry.Id);
        if (entry.Quantity > workerBalance) return (false, $"This worker has only {workerBalance:N2} outstanding quantity for this item.");

        existing.Date = entry.Date;
        existing.ItemId = entry.ItemId;
        existing.ProjectId = entry.ProjectId;
        existing.WorkerId = worker.Id;
        existing.Quantity = entry.Quantity;
        existing.WorkerName = worker.WorkerName;
        existing.WorkerCNIC = worker.CNIC;
        existing.Remarks = entry.Remarks;
        await db.SaveChangesAsync();
        return (true, "Return entry updated successfully.");
    }

    public async Task<(bool Success, string Message)> DeleteReturnEntryAsync(int entryId)
    {
        var currentUser = await CurrentUserAsync();
        if (!currentUser.CanManageSetup) return (false, "Only admin can delete return entries.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var entry = await db.ReturnEntries.FirstOrDefaultAsync(x => x.Id == entryId);
        if (entry is null) return (false, "Return entry not found.");

        var stockAfterDelete = await CalculateStockBalanceAsync(db, entry.ItemId, entry.ProjectId, excludeReturnEntryId: entry.Id);
        if (stockAfterDelete < 0) return (false, "This return cannot be deleted because stock balance would become negative.");

        db.ReturnEntries.Remove(entry);
        await db.SaveChangesAsync();
        return (true, "Return entry deleted successfully.");
    }

    public async Task<DateTime?> GetLastIssueDateAsync(int itemId, int projectId, int? workerId)
    {
        if (itemId <= 0 || projectId <= 0 || !workerId.HasValue || workerId <= 0) return null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.IssueEntries
            .Where(x => x.ItemId == itemId && x.ProjectId == projectId && x.WorkerId == workerId.Value)
            .OrderByDescending(x => x.Date)
            .Select(x => (DateTime?)x.Date)
            .FirstOrDefaultAsync();
    }

    public async Task<List<WorkerIssueHistoryRow>> GetWorkerIssueHistoryAsync(int workerId, int? itemId = null, int take = 50)
    {
        if (workerId <= 0) return [];
        await using var db = await _dbFactory.CreateDbContextAsync();
        var worker = await db.Workers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == workerId);
        if (worker is null) return [];

        var issues = db.IssueEntries.AsNoTracking().Include(x => x.Item).Include(x => x.Project)
            .Where(x => x.WorkerId == workerId || x.WorkerCNIC == worker.CNIC);
        if (itemId.HasValue && itemId.Value > 0)
        {
            issues = issues.Where(x => x.ItemId == itemId.Value);
        }

        var rows = await issues
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.Id)
            .Take(take)
            .Select(x => new WorkerIssueHistoryRow
            {
                Date = x.Date,
                ItemId = x.ItemId,
                ItemCode = x.Item == null ? string.Empty : x.Item.ItemCode,
                ItemTitle = x.Item == null ? string.Empty : x.Item.ItemTitle,
                Unit = x.Item == null ? string.Empty : x.Item.Unit,
                ProjectName = x.Project == null ? string.Empty : x.Project.ProjectName,
                IssuedQuantity = x.Quantity,
                ReturnedQuantity = 0
            })
            .ToListAsync();

        foreach (var row in rows)
        {
            row.ReturnedQuantity = await db.ReturnEntries
                .Where(x => (x.WorkerId == workerId || x.WorkerCNIC == worker.CNIC) && x.ItemId == row.ItemId && x.ProjectId == worker.ProjectId)
                .SumAsync(x => (double?)x.Quantity) ?? 0;
        }

        return rows;
    }

    public async Task<double> GetStockBalanceAsync(int itemId, int projectId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await CalculateStockBalanceAsync(db, itemId, projectId);
    }

    private static async Task<double> CalculateStockBalanceAsync(ApplicationDbContext db, int itemId, int projectId, int? excludePurchaseEntryId = null, int? excludeIssueEntryId = null, int? excludeReturnEntryId = null, double extraPurchaseQuantity = 0)
    {
        var purchased = await db.PurchaseEntries.Where(x => x.ItemId == itemId && x.ProjectId == projectId && (!excludePurchaseEntryId.HasValue || x.Id != excludePurchaseEntryId.Value)).SumAsync(x => (double?)x.Quantity) ?? 0;
        var issued = await db.IssueEntries.Where(x => x.ItemId == itemId && x.ProjectId == projectId && (!excludeIssueEntryId.HasValue || x.Id != excludeIssueEntryId.Value)).SumAsync(x => (double?)x.Quantity) ?? 0;
        var returned = await db.ReturnEntries.Where(x => x.ItemId == itemId && x.ProjectId == projectId && (!excludeReturnEntryId.HasValue || x.Id != excludeReturnEntryId.Value)).SumAsync(x => (double?)x.Quantity) ?? 0;
        return purchased + extraPurchaseQuantity - issued + returned;
    }

    public async Task<double> GetWorkerOutstandingAsync(int itemId, int projectId, int? workerId)
    {
        if (!workerId.HasValue || workerId <= 0) return 0;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var worker = await db.Workers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == workerId.Value);
        if (worker is null) return 0;
        return await CalculateWorkerOutstandingAsync(db, itemId, projectId, worker.CNIC);
    }

    private static async Task<double> CalculateWorkerOutstandingAsync(ApplicationDbContext db, int itemId, int projectId, string workerCnic, int? excludeReturnEntryId = null)
    {
        if (string.IsNullOrWhiteSpace(workerCnic)) return 0;
        workerCnic = workerCnic.Trim();
        var issued = await db.IssueEntries.Where(x => x.ItemId == itemId && x.ProjectId == projectId && x.WorkerCNIC == workerCnic).SumAsync(x => (double?)x.Quantity) ?? 0;
        var returned = await db.ReturnEntries.Where(x => x.ItemId == itemId && x.ProjectId == projectId && x.WorkerCNIC == workerCnic && (!excludeReturnEntryId.HasValue || x.Id != excludeReturnEntryId.Value)).SumAsync(x => (double?)x.Quantity) ?? 0;
        return issued - returned;
    }

    public async Task<DashboardSummary> GetDashboardSummaryAsync()
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var projectIds = await GetAccessibleProjectIdsAsync(db, currentUser);
        var purchasesQuery = db.PurchaseEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId));
        var issuesQuery = db.IssueEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId));
        var returnsQuery = db.ReturnEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId));
        var rows = await GetStockRowsAsync(currentUser, 100);

        return new DashboardSummary
        {
            TotalItems = await db.Items.CountAsync(x => x.IsActive),
            TotalProjects = currentUser.CanAccessAllProjects ? await db.Projects.CountAsync(x => x.IsActive) : projectIds.Count,
            TotalPurchased = await purchasesQuery.SumAsync(x => (double?)x.Quantity) ?? 0,
            TotalIssued = await issuesQuery.SumAsync(x => (double?)x.Quantity) ?? 0,
            TotalReturned = await returnsQuery.SumAsync(x => (double?)x.Quantity) ?? 0,
            StockRows = rows
        };
    }

    public async Task<List<StockBalanceRow>> GetStockRowsAsync(CurrentUserInfo? currentUser = null, int take = 500, int? projectId = null)
    {
        currentUser ??= await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var projectIds = await GetAccessibleProjectIdsAsync(db, currentUser);
        if (projectId.HasValue)
        {
            if (!projectIds.Contains(projectId.Value)) return [];
            projectIds = [projectId.Value];
        }
        if (projectIds.Count == 0) return [];

        var purchaseGroups = await db.PurchaseEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId)).GroupBy(x => new { x.ItemId, x.ProjectId }).Select(g => new { g.Key.ItemId, g.Key.ProjectId, Purchased = g.Sum(x => x.Quantity) }).ToListAsync();
        var issueGroups = await db.IssueEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId)).GroupBy(x => new { x.ItemId, x.ProjectId }).Select(g => new { g.Key.ItemId, g.Key.ProjectId, Issued = g.Sum(x => x.Quantity) }).ToListAsync();
        var returnGroups = await db.ReturnEntries.AsNoTracking().Where(x => projectIds.Contains(x.ProjectId)).GroupBy(x => new { x.ItemId, x.ProjectId }).Select(g => new { g.Key.ItemId, g.Key.ProjectId, Returned = g.Sum(x => x.Quantity) }).ToListAsync();
        var keys = purchaseGroups.Select(x => (x.ItemId, x.ProjectId)).Union(issueGroups.Select(x => (x.ItemId, x.ProjectId))).Union(returnGroups.Select(x => (x.ItemId, x.ProjectId))).ToList();
        if (keys.Count == 0) return [];

        var itemIds = keys.Select(x => x.ItemId).Distinct().ToList();
        var activeProjectIds = keys.Select(x => x.ProjectId).Distinct().ToList();
        var itemMap = await db.Items.AsNoTracking().Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var projectMap = await db.Projects.AsNoTracking().Where(x => activeProjectIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var purchaseMap = purchaseGroups.ToDictionary(x => (x.ItemId, x.ProjectId), x => x.Purchased);
        var issueMap = issueGroups.ToDictionary(x => (x.ItemId, x.ProjectId), x => x.Issued);
        var returnMap = returnGroups.ToDictionary(x => (x.ItemId, x.ProjectId), x => x.Returned);

        return keys.Select(key =>
        {
            var item = itemMap[key.ItemId];
            var project = projectMap[key.ProjectId];
            return new StockBalanceRow
            {
                ItemId = key.ItemId,
                ItemCode = item.ItemCode,
                ItemTitle = item.ItemTitle,
                Unit = item.Unit,
                ProjectId = key.ProjectId,
                ProjectName = project.ProjectName,
                Purchased = purchaseMap.GetValueOrDefault(key),
                Issued = issueMap.GetValueOrDefault(key),
                Returned = returnMap.GetValueOrDefault(key)
            };
        }).OrderBy(x => x.ProjectName).ThenBy(x => x.ItemTitle).Take(take).ToList();
    }

    public async Task<List<WorkerIssueReportRow>> GetWorkerIssueReportAsync(int? projectId = null, int? workerId = null, DateTime? fromDate = null, DateTime? toDate = null, int take = 1000)
    {
        var currentUser = await CurrentUserAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.IssueEntries.AsNoTracking().Include(x => x.Item).Include(x => x.Project).Include(x => x.Worker).AsQueryable();
        query = ApplyProjectAccess(query, currentUser);

        if (projectId.HasValue && projectId.Value > 0) query = query.Where(x => x.ProjectId == projectId.Value);
        if (workerId.HasValue && workerId.Value > 0) query = query.Where(x => x.WorkerId == workerId.Value);
        if (fromDate.HasValue) query = query.Where(x => x.Date >= fromDate.Value.Date);
        if (toDate.HasValue) query = query.Where(x => x.Date <= toDate.Value.Date);

        return await query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(take).Select(x => new WorkerIssueReportRow
        {
            Date = x.Date,
            WorkerName = x.Worker != null ? x.Worker.WorkerName : x.WorkerName,
            WorkerCNIC = x.Worker != null ? x.Worker.CNIC : x.WorkerCNIC,
            ProjectName = x.Project == null ? string.Empty : x.Project.ProjectName,
            ItemCode = x.Item == null ? string.Empty : x.Item.ItemCode,
            ItemTitle = x.Item == null ? string.Empty : x.Item.ItemTitle,
            Unit = x.Item == null ? string.Empty : x.Item.Unit,
            Quantity = x.Quantity
        }).ToListAsync();
    }

    private static async Task<List<int>> GetAccessibleProjectIdsAsync(ApplicationDbContext db, CurrentUserInfo currentUser)
    {
        if (currentUser.CanAccessAllProjects)
        {
            return await db.Projects.Where(x => x.IsActive).Select(x => x.Id).ToListAsync();
        }

        return currentUser.ProjectId.HasValue ? [currentUser.ProjectId.Value] : [];
    }
}
