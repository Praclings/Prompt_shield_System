using System.ComponentModel.DataAnnotations;

namespace PromptShield.Web.Models;

public class AttackCategory
{
    public int Id { get; set; }

    [Required, StringLength(60)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string Description { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public ICollection<Attack> Attacks { get; set; } = new List<Attack>();
}
