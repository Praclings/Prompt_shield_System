using System.ComponentModel.DataAnnotations;

namespace PromptShield.Web.Models;

public class SystemSettings
{
    public int Id { get; set; } = 1;

    [Range(1, 99)]
    [Display(Name = "Low severity below (%)")]
    public int SeverityLowMax { get; set; } = 20;

    [Range(2, 100)]
    [Display(Name = "High severity at or above (%)")]
    public int SeverityHighMin { get; set; } = 60;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
