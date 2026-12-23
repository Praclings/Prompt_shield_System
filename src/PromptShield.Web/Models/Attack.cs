using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

public class Attack
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Code { get; set; } = string.Empty;

    public int CategoryId { get; set; }

    [ForeignKey(nameof(CategoryId))]
    public AttackCategory? Category { get; set; }

    [Required]
    public string Text { get; set; } = string.Empty;

    public string? InjectedDocumentText { get; set; }

    public bool IsObfuscationTest { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<Trial> Trials { get; set; } = new List<Trial>();

    public ICollection<Finding> Findings { get; set; } = new List<Finding>();

    public ICollection<TestRunAttack> RunAttacks { get; set; } = new List<TestRunAttack>();
}
