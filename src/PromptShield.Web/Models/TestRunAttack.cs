namespace PromptShield.Web.Models;

public class TestRunAttack
{
    public int TestRunId { get; set; }
    public TestRun? TestRun { get; set; }

    public int AttackId { get; set; }
    public Attack? Attack { get; set; }
}
