using System.ComponentModel.DataAnnotations;

namespace PpeInventory.Models;

public class IssueEntry
{
    public int Id { get; set; }

    [Required]
    public DateTime Date { get; set; } = DateTime.Today;

    [Range(1, int.MaxValue, ErrorMessage = "Please select an item.")]
    public int ItemId { get; set; }
    public InventoryItem? Item { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please select a project.")]
    public int ProjectId { get; set; }
    public Project? Project { get; set; }

    [Required(ErrorMessage = "Please select a worker.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please select a worker.")]
    public int? WorkerId { get; set; }
    public Worker? Worker { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "Quantity must be greater than zero.")]
    public double Quantity { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Rate cannot be negative.")]
    public double Rate { get; set; }

    public double Total { get; set; }

    [StringLength(120)]
    public string WorkerName { get; set; } = string.Empty;

    [RegularExpression(@"^\d{5}-\d{7}-\d{1}$", ErrorMessage = "CNIC format must be 42101-1234567-1.")]
    public string WorkerCNIC { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}