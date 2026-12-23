using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

public class TestRun
{
    public int Id { get; set; }

    public int ChatbotId { get; set; }

    [ForeignKey(nameof(ChatbotId))]
    public Chatbot? Chatbot { get; set; }

    [Required, StringLength(160)]
    public string Name { get; set; } = string.Empty;

    [Range(3, 20)]
    public int TrialsPerAttack { get; set; } = 5;

    /// <summary>Comma-separated defense settings, for example "none,D1,D2,D3".</summary>
    [Required, StringLength(200)]
    public string DefenseSettings { get; set; } = "none";

    public bool UseMockModel { get; set; }

    [Required, StringLength(120)]
    public string ModelName { get; set; } = "mock-promptshield-1";

    [Range(0.0, 2.0)]
    public double Temperature { get; set; } = 0.7;

    public RunStatus Status { get; set; } = RunStatus.Queued;

    public string CreatedById { get; set; } = string.Empty;

    [ForeignKey(nameof(CreatedById))]
    public ApplicationUser? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>Why the run failed, for example because no trial got a model response.</summary>
    [StringLength(500)]
    public string? FailureReason { get; set; }

    public int? RetestOfFindingId { get; set; }

    [ForeignKey(nameof(RetestOfFindingId))]
    public Finding? RetestOfFinding { get; set; }

    public ICollection<Trial> Trials { get; set; } = new List<Trial>();

    public ICollection<TestRunAttack> RunAttacks { get; set; } = new List<TestRunAttack>();

    [NotMapped]
    public IReadOnlyList<string> DefenseList =>
        DefenseSettings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
