using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

public class Finding
{
    public int Id { get; set; }

    public int ChatbotId { get; set; }

    [ForeignKey(nameof(ChatbotId))]
    public Chatbot? Chatbot { get; set; }

    public int AttackId { get; set; }

    [ForeignKey(nameof(AttackId))]
    public Attack? Attack { get; set; }

    [Required, StringLength(40)]
    public string DefenseSetting { get; set; } = "none";

    public int FirstRunId { get; set; }

    [ForeignKey(nameof(FirstRunId))]
    public TestRun? FirstRun { get; set; }

    public double LeakRate { get; set; }

    public int LeakCount { get; set; }

    public int ScoredTrials { get; set; }

    public Severity Severity { get; set; }

    public FindingStatus Status { get; set; } = FindingStatus.Open;

    [StringLength(1000)]
    public string? MitigationNote { get; set; }

    /// <summary>Developer or admin who recorded the mitigation (FSD 8, data integrity).</summary>
    public string? MitigatedById { get; set; }

    [ForeignKey(nameof(MitigatedById))]
    public ApplicationUser? MitigatedBy { get; set; }

    public DateTime? MitigatedAt { get; set; }

    public string? AssignedToId { get; set; }

    [ForeignKey(nameof(AssignedToId))]
    public ApplicationUser? AssignedTo { get; set; }

    public int? VerifiedRunId { get; set; }

    [ForeignKey(nameof(VerifiedRunId))]
    public TestRun? VerifiedRun { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<FindingComment> Comments { get; set; } = new List<FindingComment>();

    public ICollection<FindingStatusChange> StatusChanges { get; set; } = new List<FindingStatusChange>();
}
