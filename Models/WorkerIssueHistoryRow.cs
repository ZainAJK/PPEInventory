namespace PpeInventory.Models;

public class WorkerIssueHistoryRow
{
    public DateTime Date { get; set; }
    public int ItemId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string ItemTitle { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public double IssuedQuantity { get; set; }
    public double ReturnedQuantity { get; set; }
    public double OutstandingQuantity => IssuedQuantity - ReturnedQuantity;
}
