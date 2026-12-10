using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace Orders.Api.Tests;

public sealed class OrdersEndpointTests(OrdersHost host) : IClassFixture<OrdersHost>
{
    [Fact]
    public async Task Health_is_public()
    {
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Missing_token_is_challenged(string method)
    {
        using var response = await Send(method);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    [Theory]
    [InlineData("GET", "orders.write", "scp")]
    [InlineData("POST", "orders.read", "scp")]
    [InlineData("GET", "orders.read.all", "scope")]
    [InlineData("GET", "Orders.Read", "scp")]
    [InlineData("GET", "orders.read", "roles")]
    public async Task Authenticated_but_not_granted_exact_scope_is_forbidden(
        string method, string scope, string claim)
    {
        using var response = await Send(method, host.Token(scope, claim));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("signature")]
    [InlineData("lifetime")]
    [InlineData("malformed")]
    public async Task Invalid_token_is_challenged_even_with_read_scope(string error)
    {
        var token = error switch
        {
            "issuer" => host.Token("orders.read", issuer: "other-issuer"),
            "audience" => host.Token("orders.read", audience: "other-api"),
            "signature" => host.Token("orders.read", wrongKey: true),
            "lifetime" => host.Token("orders.read", expired: true),
            _ => "invalid-token"
        };
        using var response = await Send("GET", token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("scp")]
    [InlineData("scope")]
    public async Task Granted_read_scope_returns_orders(string claim)
    {
        using var response = await Send("GET", host.Token("profile orders.read", claim));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(await response.Content.ReadFromJsonAsync<Order[]>());
    }

    [Fact]
    public async Task Writer_creates_an_order_and_reader_sees_it()
    {
        using var created = await Send("POST", host.Token("orders.write"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var order = await created.Content.ReadFromJsonAsync<Order>();
        Assert.NotNull(order);
        Assert.NotEqual(Guid.Empty, order.Id);
        Assert.Equal(("Monitor", 2), (order.Product, order.Quantity));

        using var listed = await Send("GET", host.Token("orders.read"));
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Contains(order, (await listed.Content.ReadFromJsonAsync<Order[]>())!);
    }

    [Fact]
    public async Task Invalid_order_returns_bad_request()
    {
        using var response = await Send("POST", host.Token("orders.write"), new { product = " ", quantity = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<HttpResponseMessage> Send(string method, string? token = null, object? body = null)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/orders");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method == "POST") request.Content = JsonContent.Create(body ?? new { product = "Monitor", quantity = 2 });
        return await client.SendAsync(request);
    }
}
