using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PromptShield.Web.Models;

/// <summary>
/// Audit trail for finding status transitions (FSD section 8, data integrity:
/// status changes record the user and the time).
/// </summary>
public class FindingStatusChange
{
    public int Id { get; set; }

    public int FindingId { get; set; }

    [ForeignKey(nameof(FindingId))]
    public Finding? Finding { get; set; }

    public FindingStatus FromStatus { get; set; }

    public FindingStatus ToStatus { get; set; }

    /// <summary>The signed-in user, or the creator of the run that caused the change.</summary>
    public string? ChangedById { get; set; }

    [ForeignKey(nameof(ChangedById))]
    public ApplicationUser? ChangedBy { get; set; }

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    [StringLength(500)]
    public string? Note { get; set; }
}
