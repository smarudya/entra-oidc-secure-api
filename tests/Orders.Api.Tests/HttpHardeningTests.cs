using System.Net;
using System.Net.Http.Headers;
using Xunit;

namespace Orders.Api.Tests;

public sealed class HttpHardeningTests(OrdersHost host) : IClassFixture<OrdersHost>
{
    [Fact]
    public async Task Security_headers_are_set_on_public_and_protected_routes()
    {
        using var client = host.CreateClient();
        foreach (var path in new[] { "/health", "/api/orders" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        }
    }

    [Fact]
    public async Task Challenge_has_problem_details_body_without_token_error_details()
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orders");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-token");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(response.Headers.WwwAuthenticate, h => h.Parameter?.Contains("error_description") == true);
    }

    [Fact]
    public async Task Authorized_responses_are_not_cacheable()
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orders");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token("orders.read"));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Correlation_id_is_echoed()
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-ID", "oidc-abc");

        using var response = await client.SendAsync(request);

        Assert.Equal("oidc-abc", response.Headers.GetValues("X-Correlation-ID").Single());
    }
}
