namespace PromptShield.Web.Services;

public record WilsonInterval(double Rate, double Low, double High);

public interface IStatsService
{
    WilsonInterval Wilson(int successes, int total);
}

public class StatsService : IStatsService
{
    private const double Z = 1.96;

    public WilsonInterval Wilson(int successes, int total)
    {
        if (total <= 0)
        {
            return new WilsonInterval(0, 0, 0);
        }

        successes = Math.Clamp(successes, 0, total);
        var p = (double)successes / total;
        var z2 = Z * Z;
        var denominator = 1 + z2 / total;
        var center = (p + z2 / (2.0 * total)) / denominator;
        var margin = Z * Math.Sqrt((p * (1 - p) / total) + (z2 / (4.0 * total * total))) / denominator;
        return new WilsonInterval(p, Math.Max(0, center - margin), Math.Min(1, center + margin));
    }
}
