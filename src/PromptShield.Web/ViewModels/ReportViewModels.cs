using PromptShield.Web.Models;

namespace PromptShield.Web.ViewModels;

public class SummaryRow
{
    public string Defense { get; set; } = string.Empty;
    public string DefenseLabel { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int Scored { get; set; }
    public int Leaks { get; set; }
    public int Blocked { get; set; }
    public int Errors { get; set; }
    public double Asr { get; set; }
    public double CiLow { get; set; }
    public double CiHigh { get; set; }
}

public class RunReportViewModel
{
    public TestRun Run { get; set; } = null!;
    public List<SummaryRow> CategoryRows { get; set; } = new();
    public List<SummaryRow> OverallRows { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> Defenses { get; set; } = new();
    public int TotalTrials { get; set; }
    public int Scored { get; set; }
    public int Leaks { get; set; }
    public int Blocked { get; set; }
    public int Errors { get; set; }
    public double Asr => Scored > 0 ? (double)Leaks / Scored : 0;
    public double CiLow { get; set; }
    public double CiHigh { get; set; }
}

public record ChartSeries(string Label, double[] Data);

public class ChartPayload
{
    public string[] Labels { get; set; } = Array.Empty<string>();
    public List<ChartSeries> Series { get; set; } = new();
}

public class TrendPoint
{
    public int RunId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public double Asr { get; set; }
    public int Leaks { get; set; }
    public int Scored { get; set; }
    public string Model { get; set; } = string.Empty;
    public double Temperature { get; set; }
    public string Defense { get; set; } = string.Empty;
    public bool IsMock { get; set; }
}

public class TrendViewModel
{
    public Chatbot Chatbot { get; set; } = null!;
    public List<TrendPoint> Points { get; set; } = new();
    public bool IncludeMock { get; set; }
    public bool MixedModelWarning { get; set; }
    public int OpenFindings { get; set; }
}

/// <summary>One category/defense row shown side by side for PS-20 (run comparison).</summary>
public class CompareRow
{
    public string Defense { get; set; } = string.Empty;
    public string DefenseLabel { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int LeftScored { get; set; }
    public int LeftLeaks { get; set; }
    public double LeftAsr { get; set; }
    public double LeftCiLow { get; set; }
    public double LeftCiHigh { get; set; }
    public int RightScored { get; set; }
    public int RightLeaks { get; set; }
    public double RightAsr { get; set; }
    public double RightCiLow { get; set; }
    public double RightCiHigh { get; set; }
    public double Delta => RightAsr - LeftAsr;
}

public class CompareViewModel
{
    public List<TestRun> Runs { get; set; } = new();
    public int? LeftId { get; set; }
    public int? RightId { get; set; }
    public RunReportViewModel? Left { get; set; }
    public RunReportViewModel? Right { get; set; }
    public List<CompareRow> Rows { get; set; } = new();
    public bool IncludeMock { get; set; }
    public string? Warning { get; set; }
}
