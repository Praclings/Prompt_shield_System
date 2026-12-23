using PromptShield.Web.Models;

namespace PromptShield.Web.ViewModels;

public class FindingDetailsViewModel
{
    public Finding Finding { get; set; } = null!;
    public List<FindingComment> Comments { get; set; } = new();
    public List<FindingStatusChange> StatusChanges { get; set; } = new();
    public List<Finding> RelatedFindings { get; set; } = new();
    public List<ApplicationUser> Users { get; set; } = new();
    public string? CurrentUserId { get; set; }
    public bool CanEdit { get; set; }
    public bool CanComment { get; set; }
}

public class FindingIndexViewModel
{
    public List<Finding> Findings { get; set; } = new();
    public List<Chatbot> Chatbots { get; set; } = new();
    public FindingStatus? Status { get; set; }
    public Severity? Severity { get; set; }
    public int? ChatbotId { get; set; }
}
