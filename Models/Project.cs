using System.ComponentModel.DataAnnotations;

namespace PpeInventory.Models;

public class Project
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string ProjectName { get; set; } = string.Empty;

    [StringLength(30)]
    public string? ProjectCode { get; set; }

    public bool IsActive { get; set; } = true;
}
