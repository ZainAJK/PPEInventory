namespace PpeInventory.Models;

public class WorkerIssueReportRow
{
    public DateTime Date { get; set; }
    public string WorkerName { get; set; } = string.Empty;
    public string WorkerCNIC { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string ItemTitle { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public double Quantity { get; set; }
}
