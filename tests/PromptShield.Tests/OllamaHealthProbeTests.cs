using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PromptShield.Web.Services;
using Xunit;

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

    [Fact]
    public async Task ARunningServerWithTheModelIsAvailable()
    {
        var handler = Handler.Json(
            """{"models":[{"name":"llama3:latest"},{"name":"qwen2.5:0.5b"}]}""");

        var result = await Probe(handler).CheckAsync("qwen2.5:0.5b");

        Assert.True(result.IsAvailable);
        Assert.Empty(result.Message);
    }

    [Fact]
    public async Task AMissingModelIsReportedWithThePullCommand()
    {
        var handler = Handler.Json("""{"models":[{"name":"llama3:latest"}]}""");

        var result = await Probe(handler).CheckAsync("qwen2.5:0.5b");

        Assert.False(result.IsAvailable);
        Assert.Contains("not installed", result.Message);
        Assert.Contains("ollama pull qwen2.5:0.5b", result.Message);
    }

    [Fact]
    public async Task AStoppedServerIsReportedWithTheConfiguredUrl()
    {
        var handler = Handler.Fail(new HttpRequestException("Connection refused"));

        var result = await Probe(handler).CheckAsync("qwen2.5:0.5b");

        Assert.False(result.IsAvailable);
        Assert.Contains("not reachable at http://localhost:11434", result.Message);
        Assert.Contains("Mock model", result.Message);
    }

    [Fact]
    public async Task AnHttpErrorIsReportedAsUnavailable()
    {
        var handler = Handler.Json("""{"error":"boom"}""", HttpStatusCode.InternalServerError);

        var result = await Probe(handler).CheckAsync("qwen2.5:0.5b");

        Assert.False(result.IsAvailable);
        Assert.Contains("HTTP 500", result.Message);
    }
}
