using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;

namespace FlowEngine.IntegrationTests;

public sealed class WorkflowApiTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_ReturnsOk()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", (string?)body["status"]);
    }

    [Fact]
    public async Task SystemInfo_ReturnsJsonContract()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/system/info");
        response.EnsureSuccessStatusCode();

        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("FlowEngine", (string?)body["service"]);
        Assert.Equal("Development", (string?)body["environment"]);
    }

    [Fact]
    public async Task UnknownRoute_ReturnsProblemDetails()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/not-found");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)HttpStatusCode.NotFound, (int)body["status"]!);
    }

    [Fact]
    public async Task OpenApi_IsAvailableInDevelopment()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();

        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.NotNull(body["openapi"]);
    }

    [Fact]
    public async Task UnhandledException_ReturnsProblemDetails()
    {
        using var exceptionFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter, ExceptionEndpointStartupFilter>()));
        using var client = exceptionFactory.CreateClient();
        using var response = await client.GetAsync("/__test/exception");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("sensitive exception detail", responseBody, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ExceptionEndpointStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map("/__test/exception", branch =>
                branch.Run(_ => throw new InvalidOperationException("Sensitive exception detail")));
        };
    }
}
