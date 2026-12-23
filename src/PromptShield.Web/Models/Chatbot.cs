using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

public class Chatbot
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string OwnerId { get; set; } = string.Empty;

    [ForeignKey(nameof(OwnerId))]
    public ApplicationUser? Owner { get; set; }

    [Required]
    public string SystemPrompt { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string CanaryValue { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string ModelName { get; set; } = "qwen2.5:0.5b";

    [Range(0.0, 2.0)]
    public double Temperature { get; set; } = 0.7;

    public int DocumentId { get; set; }

    [ForeignKey(nameof(DocumentId))]
    public TargetDocument? Document { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TestRun> TestRuns { get; set; } = new List<TestRun>();

    public ICollection<Finding> Findings { get; set; } = new List<Finding>();
}
