using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PromptShield.Web.Services;

public class LlmOptions
{
    public string OllamaBaseUrl { get; set; } = "http://localhost:11434";
    public string DefaultModel { get; set; } = "qwen2.5:0.5b";
    public int NumPredict { get; set; } = 256;
    public int NumCtx { get; set; } = 8192;
}

/// <summary>
/// Calls the configured local Ollama endpoint. The URL comes from
/// configuration, never from a user-entered value.
/// </summary>
public class OllamaLlmClient : ILlmClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LlmOptions _options;
    private readonly ILogger<OllamaLlmClient> _logger;

    public OllamaLlmClient(
        IHttpClientFactory httpClientFactory,
        IOptions<LlmOptions> options,
        ILogger<OllamaLlmClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("ollama");
        var payload = new
        {
            model = string.IsNullOrWhiteSpace(request.Model) ? _options.DefaultModel : request.Model,
            stream = false,
            messages = new[]
            {
                new { role = "system", content = request.SystemPrompt },
                new { role = "user", content = request.UserMessage }
            },
            options = new
            {
                temperature = request.Temperature,
                num_predict = _options.NumPredict,
                num_ctx = _options.NumCtx
            }
        };

        var stopwatch = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("api/chat", payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        stopwatch.Stop();

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Ollama returned {Status}: {Body}", (int)response.StatusCode, Truncate(body, 300));
            throw new LlmException($"Ollama HTTP {(int)response.StatusCode}: {Truncate(body, 300)}");
        }

        try
        {
            using var json = JsonDocument.Parse(body);
            var text = json.RootElement.GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
            var model = json.RootElement.TryGetProperty("model", out var modelElement)
                ? modelElement.GetString() ?? request.Model
                : request.Model;
            return new LlmResponse(text, model, "ollama", (int)stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            throw new LlmException($"Unexpected Ollama response: {Truncate(body, 300)}", ex);
        }
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
