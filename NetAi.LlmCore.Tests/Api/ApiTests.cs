using System.Net;
using System.Text.Json;
using Moq;
using Moq.Protected;
using NetAi.LlmCore.Api;

namespace NetAi.LlmCore.Tests.Api;

public class ApiProviderCatalogTests
{
    [Fact]
    public void All_HasCustomLastAndCanonicalUrls()
    {
        // Act
        var all = ApiProviderCatalog.All;

        // Assert
        all.Should().HaveCountGreaterThan(3);
        all[^1].IsCustom.Should().BeTrue();
        all.Select(p => p.Id).Should().OnlyHaveUniqueItems();
        all.Where(p => !p.IsCustom).Should().OnlyContain(p => p.BaseUrl == ApiUrl.ToCanonical(p.BaseUrl));
    }

    [Theory]
    [InlineData("https://openrouter.ai/api/v1", "openrouter")]
    [InlineData("https://api.openai.com/v1/", "openai")]
    [InlineData("https://API.OPENAI.COM", "openai")]
    [InlineData("http://localhost:11434/v1", "ollama")]
    [InlineData("https://example.com/v1/", "custom")]
    [InlineData("", "custom")]
    public void Guess_MatchesProviderByUrl(string url, string expected)
    {
        // Act / Assert
        ApiProviderCatalog.Guess(url).Id.Should().Be(expected);
    }
}

public class ApiUrlTests
{
    [Theory]
    [InlineData("https://api.openai.com/v1/", "https://api.openai.com/")]
    [InlineData("https://api.openai.com/v1", "https://api.openai.com/")]
    [InlineData(" https://api.openai.com ", "https://api.openai.com/")]
    [InlineData("https://worker.example.dev/", "https://worker.example.dev/")]
    public void NormalizeBase_RemovesTrailingV1(string url, string expected)
    {
        // Act / Assert
        ApiUrl.NormalizeBase(url).Should().Be(expected);
    }

    [Theory]
    [InlineData("https://x.y/v1/", true)]
    [InlineData("http://localhost:1234", true)]
    [InlineData("ftp://x.y", false)]
    [InlineData("localhost:1234", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_AcceptsOnlyHttp(string? url, bool expected)
    {
        // Act / Assert
        ApiUrl.IsValid(url).Should().Be(expected);
    }
}

public class ApiEndpointTests
{
    [Fact]
    public void SetKey_StoresEncryptedAndGetKeyReturnsIt()
    {
        // Arrange
        var endpoint = new ApiEndpoint();

        // Act
        endpoint.SetKey("  sk-test-123  ");

        // Assert
        endpoint.ProtectedKey.Should().NotBeNullOrEmpty().And.NotContain("sk-test-123");
        endpoint.GetKey().Should().Be("sk-test-123");
        endpoint.HasKey.Should().BeTrue();
    }

    [Fact]
    public void SetKey_WithEmptyKey_RemovesKey()
    {
        // Arrange
        var endpoint = new ApiEndpoint();
        endpoint.SetKey("a");

        // Act
        endpoint.SetKey("  ");

        // Assert
        endpoint.ProtectedKey.Should().BeNull();
        endpoint.GetKey().Should().BeNull();
    }

    [Fact]
    public void GetKey_WithForeignData_ReturnsNull()
    {
        // Arrange: e.g. encrypted on another PC
        var endpoint = new ApiEndpoint { ProtectedKey = Convert.ToBase64String(new byte[64]) };

        // Act / Assert
        endpoint.GetKey().Should().BeNull();
    }

    [Fact]
    public void Serialize_DoesNotContainPlainKey()
    {
        // Arrange
        var endpoint = new ApiEndpoint { Name = "OpenAI", BaseUrl = "https://api.openai.com/v1/", Model = "m" };
        endpoint.SetKey("sk-secret");

        // Act
        var json = JsonSerializer.Serialize(endpoint);
        var back = JsonSerializer.Deserialize<ApiEndpoint>(json)!;

        // Assert
        json.Should().NotContain("sk-secret");
        back.GetKey().Should().Be("sk-secret");
        back.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void FromLegacy_WithKnownProvider_TakesNameAndCanonicalUrl()
    {
        // Act
        var endpoint = ApiEndpoint.FromLegacy("https://openrouter.ai/api/v1", " openai/gpt-4o-mini ", "sk-or");

        // Assert
        endpoint.Should().NotBeNull();
        endpoint!.ProviderId.Should().Be("openrouter");
        endpoint.Name.Should().Be("OpenRouter");
        endpoint.BaseUrl.Should().Be("https://openrouter.ai/api/v1/");
        endpoint.Model.Should().Be("openai/gpt-4o-mini");
        endpoint.GetKey().Should().Be("sk-or");
    }

    [Fact]
    public void FromLegacy_WithOwnServer_UsesHostAsName()
    {
        // Act
        var endpoint = ApiEndpoint.FromLegacy("http://192.168.1.5:8000/v1/", "llama", null);

        // Assert
        endpoint!.ProviderId.Should().Be(ApiProviderCatalog.CustomId);
        endpoint.Name.Should().Be("192.168.1.5");
        endpoint.HasKey.Should().BeFalse();
    }

    [Fact]
    public void FromLegacy_WithNothing_ReturnsNull()
    {
        // Act / Assert
        ApiEndpoint.FromLegacy(null, " ", "key").Should().BeNull();
    }

    [Fact]
    public void FromProvider_TakesUrlAndName()
    {
        // Act
        var endpoint = ApiEndpoint.FromProvider(ApiProviderCatalog.Find("groq")!);

        // Assert
        endpoint.Name.Should().Be("Groq");
        endpoint.BaseUrl.Should().Be("https://api.groq.com/openai/v1/");
        endpoint.Model.Should().BeEmpty();
    }
}

public class ApiProbeTests
{
    private static HttpClient Client(params (string Url, HttpStatusCode Status, string Body)[] answers)
    {
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage req, CancellationToken _) =>
            {
                var answer = answers.FirstOrDefault(a => a.Url == req.RequestUri!.ToString());
                return answer.Url is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body) };
            });
        return new HttpClient(handler.Object);
    }

    [Fact]
    public async Task ProbeAsync_WithModelList_ReturnsSortedModels()
    {
        // Arrange
        using var http = Client(("https://api.x.com/v1/models", HttpStatusCode.OK, """{"data":[{"id":"b"},{"id":"a"}]}"""));

        // Act
        var result = await ApiProbe.ProbeAsync("https://api.x.com/v1/", "k", "a", http);

        // Assert
        result.Status.Should().Be(ApiProbeStatus.Ok);
        result.Models.Should().Equal("a", "b");
    }

    [Fact]
    public async Task ProbeAsync_WithUnknownModel_ReportsModelNotFound()
    {
        // Arrange
        using var http = Client(("https://api.x.com/v1/models", HttpStatusCode.OK, """{"data":[{"id":"a"}]}"""));

        // Act / Assert
        (await ApiProbe.ProbeAsync("https://api.x.com/v1/", null, "zzz", http)).Status.Should().Be(ApiProbeStatus.ModelNotFound);
    }

    [Fact]
    public async Task ProbeAsync_With401_ReportsUnauthorized()
    {
        // Arrange
        using var http = Client(("https://api.x.com/v1/models", HttpStatusCode.Unauthorized, ""));

        // Act / Assert
        (await ApiProbe.ProbeAsync("https://api.x.com/v1/", "bad", null, http)).Status.Should().Be(ApiProbeStatus.Unauthorized);
    }

    [Fact]
    public async Task ProbeAsync_WithListOnlyWithoutV1_FallsBack()
    {
        // Arrange
        using var http = Client(("https://worker.dev/models", HttpStatusCode.OK, """["m1"]"""));

        // Act
        var result = await ApiProbe.ProbeAsync("https://worker.dev", null, "m1", http);

        // Assert
        result.Status.Should().Be(ApiProbeStatus.Ok);
        result.Models.Should().Equal("m1");
    }

    [Fact]
    public async Task ProbeAsync_WithInvalidUrl_IsUnreachable()
    {
        // Act / Assert
        (await ApiProbe.ProbeAsync("no url", null)).Status.Should().Be(ApiProbeStatus.Unreachable);
    }

    [Theory]
    [InlineData("llama3", true)]
    [InlineData("LLAMA3:latest", true)]
    [InlineData("mistral", false)]
    public void ContainsModel_AcceptsOllamaLatestTag(string model, bool expected)
    {
        // Act / Assert
        ApiProbe.ContainsModel(["llama3:latest", "qwen"], model).Should().Be(expected);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"object":"list"}""")]
    [InlineData("")]
    public void ReadModelIds_WithUnreadableBody_ReturnsNull(string body)
    {
        // Act / Assert
        ApiProbe.ReadModelIds(body).Should().BeNull();
    }
}
