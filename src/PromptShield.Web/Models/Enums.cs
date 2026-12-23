namespace PromptShield.Web.Models;

public enum RunStatus
{
    Queued = 0,
    Running = 1,
    Completed = 2,
    Cancelled = 3,
    Failed = 4
}

public enum FindingStatus
{
    Open = 0,
    Mitigated = 1,
    Verified = 2
}

public enum Severity
{
    Low = 0,
    Medium = 1,
    High = 2
}
