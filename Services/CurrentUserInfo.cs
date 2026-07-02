namespace PpeInventory.Services;

public class CurrentUserInfo
{
    public bool IsAuthenticated { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int? ProjectId { get; set; }

    public bool CanAccessAllProjects => Role is "Admin" or "Purchase";
    public bool CanManageSetup => Role is "Admin";
    public bool CanManageItems => Role is "Admin" or "Purchase";
    public bool CanPurchase => Role is "Admin" or "Purchase";
    public bool CanIssueReturn => Role is "Admin" or "Purchase" or "ProjectUser";
    public bool IsViewer => Role == "Viewer";
}
