namespace PpeInventory.Models;

public class StockBalanceRow
{
    public int ItemId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string ItemTitle { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public double Purchased { get; set; }
    public double Issued { get; set; }
    public double Returned { get; set; }
    public double Balance => Purchased - Issued + Returned;
}
