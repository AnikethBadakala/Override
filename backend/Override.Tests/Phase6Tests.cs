using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Override.Tests;

public sealed class Phase6Tests
{
    private const string TestProxySecret = "P6#tR9!mX4$vL7@wQ2&nK8^zB5*c";

    [Fact]
    public async Task HealthEndpoint_ReportsProductionVersion()
    {
        await using var factory = new BackendTestFactory();
        var client = factory.CreateApiClient();

        var resp = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"version\":\"1.0.0\"", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"status\":\"healthy\"", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProxySharedSecret_BlocksDirectApiAccess_AllowsHealthProbesAndMatchingSecret()
    {
        await using var baseFactory = new BackendTestFactory();
        var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Proxy:SharedSecret", TestProxySecret);
        });
        var client = factory.CreateClient();

        // Health probes stay open for Render health checks
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);

        // Missing proxy secret on /api/* -> 403 Forbidden
        var noSecret = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Forbidden, noSecret.StatusCode);

        // Wrong proxy secret -> 403 Forbidden
        var wrongReq = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        wrongReq.Headers.Add("X-Override-Proxy-Secret", "wrong-secret-value");
        var wrongResp = await client.SendAsync(wrongReq);
        Assert.Equal(HttpStatusCode.Forbidden, wrongResp.StatusCode);

        // Matching proxy secret passes proxy gate (reaches auth -> 401 since anonymous)
        var validReq = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        validReq.Headers.Add("X-Override-Proxy-Secret", TestProxySecret);
        var validResp = await client.SendAsync(validReq);
        Assert.Equal(HttpStatusCode.Unauthorized, validResp.StatusCode);
    }
}
