namespace PpeInventory.Models;

public class DashboardSummary
{
    public int TotalItems { get; set; }
    public int TotalProjects { get; set; }
    public double TotalPurchased { get; set; }
    public double TotalIssued { get; set; }
    public double TotalReturned { get; set; }
    public double CurrentBalance => TotalPurchased - TotalIssued + TotalReturned;
    public List<StockBalanceRow> StockRows { get; set; } = [];
}
