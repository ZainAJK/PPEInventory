namespace PpeInventory.Models;

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Purchase = "Purchase";
    public const string ProjectUser = "ProjectUser";
    public const string Viewer = "Viewer";

    public static readonly string[] All = [Admin, Purchase, ProjectUser, Viewer];
}
