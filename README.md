# Applied Software House Inventory Management System

Blazor Web App using .NET 8, C#, HTML/CSS, Entity Framework Core and SQLite.

## Run

Open the project folder and run:

```bash
dotnet restore
dotnet build
dotnet run --launch-profile http
```

Then open the URL shown in the console, usually:

`http://localhost:5075`

You can also double-click `run.bat`.

## First Login

The system creates a first admin account automatically so you can enter the software the first time.

User Name: `admin`  
Password: `Admin@12345`

After login, create your own admin/user accounts from the Users page.

## Modules

- Dashboard
- Items
- Projects
- Users
- Workers
- Purchase Entry
- Issue Entry
- Return Entry
- Reports
- Database Backup

## V4 Changes

1. Branding changed to ASH / Applied Software House Inventory Management System.
2. Logo added on login page and sidebar.
3. Default admin details removed from login screen.
4. Item helper text removed from purchase, issue, and return forms.
5. Confirmation popup added before edit/update and delete actions.
6. User password hint text removed from the form.
7. Worker Master added with duplicate CNIC check.
8. Issue and Return entries now require worker selection from Worker Master.
9. Worker Issue History added on Issue and Return pages.
10. Reports include Worker Issue Report.
11. Admin database backup button added in Reports.
12. Item duplicate code check is case-insensitive.

## Database

The SQLite database file is created automatically on first run:

`ppe_inventory.db`

If you are updating an old project, keep a backup of your existing `ppe_inventory.db` before replacing files.
