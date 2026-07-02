using System.ComponentModel.DataAnnotations;

namespace PpeInventory.Models;

public class Worker
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string WorkerName { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\d{5}-\d{7}-\d{1}$", ErrorMessage = "CNIC format must be 42101-1234567-1.")]
    [StringLength(20)]
    public string CNIC { get; set; } = string.Empty;

    [Required, Range(1, int.MaxValue, ErrorMessage = "Please select a project.")]
    public int ProjectId { get; set; }
    public Project? Project { get; set; }

    [StringLength(30)]
    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
