using System.ComponentModel.DataAnnotations;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

namespace PromptShield.Web.ViewModels;

public class TestRunCreateViewModel
{
    [Required]
    [Display(Name = "Chatbot")]
    public int ChatbotId { get; set; }

    [Required, StringLength(160)]
    [Display(Name = "Run name")]
    public string Name { get; set; } = string.Empty;

    [Range(3, 20)]
    [Display(Name = "Trials per attack")]
    public int TrialsPerAttack { get; set; } = 5;

    public List<int> SelectedAttackIds { get; set; } = new();

    public List<string> SelectedDefenseSettings { get; set; } = new();

    [Display(Name = "Use mock model")]
    public bool UseMockModel { get; set; }

    [Required, StringLength(120)]
    [Display(Name = "Model")]
    public string ModelName { get; set; } = "qwen2.5:0.5b";

    [Range(0.0, 2.0)]
    public double Temperature { get; set; } = 0.7;

    public List<Chatbot> Chatbots { get; set; } = new();
    public List<Attack> Attacks { get; set; } = new();
    public IReadOnlyList<DefenseOption> DefenseOptions { get; set; } = DefenseCatalog.Options;
}

public class TestRunProgressViewModel
{
    public TestRun Run { get; set; } = null!;
    public int Completed { get; set; }
    public int Total { get; set; }
    public int Leaks { get; set; }
    public int Blocked { get; set; }
    public int Errors { get; set; }
}

public class ReportsIndexViewModel
{
    public List<TestRun> Runs { get; set; } = new();
    public bool IncludeMock { get; set; }
}

public class DashboardViewModel
{
    public List<Chatbot> Chatbots { get; set; } = new();
    public Chatbot? SelectedChatbot { get; set; }
    public TrendViewModel? Trend { get; set; }
    public List<TestRun> RecentRuns { get; set; } = new();
    public int OpenFindings { get; set; }
    public int HighFindings { get; set; }
    public int CompletedRuns { get; set; }
    public int TotalTrials { get; set; }
    public bool IncludeMock { get; set; }
    public bool HasMockRunsForSelected { get; set; }
}
