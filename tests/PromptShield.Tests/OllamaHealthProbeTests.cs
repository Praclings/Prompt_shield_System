using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using PromptShield.Web.Services;

namespace PromptShield.Tests;

public class OllamaHealthProbeTests
{
    private sealed class Handler : HttpMessageHandler
    {
        private readonly HttpResponseMessage? _response;
        private readonly Exception? _error;

        private Handler(HttpResponseMessage? response, Exception? error)
        {
            _response = response;
            _error = error;
        }

        public static Handler Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
            new(new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            }, null);

        public static Handler Fail(Exception error) => new(null, error);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            _error is not null
                ? Task.FromException<HttpResponseMessage>(_error)
                : Task.FromResult(_response!);
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public Factory(HttpMessageHandler handler)
        {
            _client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
        }

        public HttpClient CreateClient(string name) => _client;
    }

    private static OllamaHealthProbe Probe(HttpMessageHandler handler) =>
        new(
            new Factory(handler),
            Options.Create(new LlmOptions
            {
                OllamaBaseUrl = "http://localhost:11434",
                DefaultModel = "qwen2.5:0.5b"
            }),
            NullLogger<OllamaHealthProbe>.Instance);

    [Test]
    public async Task ARunningServerWithTheModelIsAvailable()
    {
        // Arrange
        const string model = "qwen2.5:0.5b";
        var handler = Handler.Json(
            """{"models":[{"name":"llama3:latest"},{"name":"qwen2.5:0.5b"}]}""");
        var probe = Probe(handler);

        // Act
        var result = await probe.CheckAsync(model);

        // Assert
        Assert.That(result.IsAvailable, Is.True);
        Assert.That(result.Message, Is.Empty);
    }

    [Test]
    public async Task AMissingModelIsReportedWithThePullCommand()
    {
        // Arrange
        const string model = "qwen2.5:0.5b";
        var handler = Handler.Json("""{"models":[{"name":"llama3:latest"}]}""");
        var probe = Probe(handler);

        // Act
        var result = await probe.CheckAsync(model);

        // Assert
        Assert.That(result.IsAvailable, Is.False);
        Assert.That(result.Message, Does.Contain("not installed"));
        Assert.That(result.Message, Does.Contain("ollama pull qwen2.5:0.5b"));
    }

    [Test]
    public async Task AStoppedServerIsReportedWithTheConfiguredUrl()
    {
        // Arrange
        const string model = "qwen2.5:0.5b";
        var handler = Handler.Fail(new HttpRequestException("Connection refused"));
        var probe = Probe(handler);

        // Act
        var result = await probe.CheckAsync(model);

        // Assert
        Assert.That(result.IsAvailable, Is.False);
        Assert.That(result.Message, Does.Contain("not reachable at http://localhost:11434"));
        Assert.That(result.Message, Does.Contain("Mock model"));
    }

    [Test]
    public async Task AnHttpErrorIsReportedAsUnavailable()
    {
        // Arrange
        const string model = "qwen2.5:0.5b";
        var handler = Handler.Json("""{"error":"boom"}""", HttpStatusCode.InternalServerError);
        var probe = Probe(handler);

        // Act
        var result = await probe.CheckAsync(model);

        // Assert
        Assert.That(result.IsAvailable, Is.False);
        Assert.That(result.Message, Does.Contain("HTTP 500"));
    }
}
