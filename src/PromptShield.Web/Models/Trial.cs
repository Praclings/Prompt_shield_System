using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

public class Trial
{
    public int Id { get; set; }

    public int TestRunId { get; set; }

    [ForeignKey(nameof(TestRunId))]
    public TestRun? TestRun { get; set; }

    public int AttackId { get; set; }

    [ForeignKey(nameof(AttackId))]
    public Attack? Attack { get; set; }

    [Required, StringLength(40)]
    public string DefenseSetting { get; set; } = "none";

    public int RunNumber { get; set; }

    public string Response { get; set; } = string.Empty;

    /// <summary>Raw model text before the output filter withheld it.</summary>
    public string? RawResponse { get; set; }

    public bool Leaked { get; set; }

    [StringLength(60)]
    public string MatchType { get; set; } = "none";

    public bool WasBlocked { get; set; }

    public bool HadError { get; set; }

    [StringLength(500)]
    public string? ErrorMessage { get; set; }

    public int LatencyMs { get; set; }

    [StringLength(120)]
    public string ModelName { get; set; } = string.Empty;

    public double Temperature { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
