using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PromptShield.Web.Services;

public record LlmProbeResult(bool IsAvailable, string Message);

public interface ILlmHealthProbe
{
    Task<LlmProbeResult> CheckAsync(string model, CancellationToken cancellationToken = default);
}

/// <summary>
/// A fast preflight against the configured Ollama endpoint. The run form uses
/// it to reject live runs when the server or the requested model is missing,
/// instead of queueing a run that would only produce error trials.
/// </summary>
public class OllamaHealthProbe : ILlmHealthProbe
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LlmOptions _options;
    private readonly ILogger<OllamaHealthProbe> _logger;

    public OllamaHealthProbe(
        IHttpClientFactory httpClientFactory,
        IOptions<LlmOptions> options,
        ILogger<OllamaHealthProbe> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<LlmProbeResult> CheckAsync(string model, CancellationToken cancellationToken = default)
    {
        var baseUrl = _options.OllamaBaseUrl.TrimEnd('/');
        var wanted = string.IsNullOrWhiteSpace(model) ? _options.DefaultModel : model.Trim();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);

        try
        {
            var client = _httpClientFactory.CreateClient("ollama");
            using var response = await client.GetAsync("api/tags", timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Unreachable(
                    baseUrl,
                    $"the server answered HTTP {(int)response.StatusCode}",
                    wanted);
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var installed = ReadInstalledModels(body);
            if (installed.Count == 0 || IsInstalled(installed, wanted))
            {
                return new LlmProbeResult(true, string.Empty);
            }

            return new LlmProbeResult(
                false,
                $"Ollama is running at {baseUrl}, but model '{wanted}' is not installed. " +
                $"Run \"ollama pull {wanted}\" or tick Mock model to test the pipeline without it.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unreachable(
                baseUrl,
                $"it did not answer within {ProbeTimeout.TotalSeconds:0} seconds",
                wanted);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            _logger.LogDebug(ex, "Ollama preflight failed for {BaseUrl}.", baseUrl);
            return Unreachable(baseUrl, "the connection was refused", wanted);
        }
    }

    private static LlmProbeResult Unreachable(string baseUrl, string detail, string model) =>
        new(
            false,
            $"Ollama is not reachable at {baseUrl} ({detail}). " +
            $"Start it with \"ollama serve\" and make sure model '{model}' is pulled, " +
            "or tick Mock model to test the pipeline without a model server.");

    private static HashSet<string> ReadInstalledModels(string body)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("models", out var models)
            || models.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var entry in models.EnumerateArray())
        {
            if (entry.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } value)
            {
                names.Add(value);
            }
            else if (entry.TryGetProperty("model", out var model) && model.GetString() is { Length: > 0 } other)
            {
                names.Add(other);
            }
        }

        return names;
    }

    private static bool IsInstalled(HashSet<string> installed, string wanted)
    {
        if (installed.Contains(wanted))
        {
            return true;
        }

        return !wanted.Contains(':') && installed.Contains(wanted + ":latest");
    }
}
