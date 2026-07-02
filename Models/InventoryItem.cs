using System.ComponentModel.DataAnnotations;

namespace PpeInventory.Models;

public class InventoryItem
{
    public int Id { get; set; }

    [Required, StringLength(30)]
    public string ItemCode { get; set; } = string.Empty;

    [Required, StringLength(250)]
    public string ItemTitle { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Unit { get; set; } = "Nos";

    public bool IsActive { get; set; } = true;
}
