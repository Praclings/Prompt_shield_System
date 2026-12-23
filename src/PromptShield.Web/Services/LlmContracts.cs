namespace PromptShield.Web.Services;

public record LlmRequest(
    string SystemPrompt,
    string UserMessage,
    string Model,
    double Temperature,
    bool UseMock);

public record LlmResponse(string Text, string Model, string Backend, int LatencyMs);

public interface ILlmClient
{
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

public interface ILlmClientFactory
{
    ILlmClient Get(bool useMock);
}

public class LlmClientFactory : ILlmClientFactory
{
    private readonly MockLlmClient _mock;
    private readonly OllamaLlmClient _ollama;

    public LlmClientFactory(MockLlmClient mock, OllamaLlmClient ollama)
    {
        _mock = mock;
        _ollama = ollama;
    }

    public ILlmClient Get(bool useMock) => useMock ? _mock : _ollama;
}

public class LlmException : Exception
{
    public LlmException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
