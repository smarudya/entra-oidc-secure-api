using System.Collections.Concurrent;
using Orders.Api;
using Orders.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);
builder.AddOrdersIdentity();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<ConcurrentQueue<Order>>();

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseApiSecurityHeaders();
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseExceptionHandler();
// Gives empty 401/403 challenge responses an RFC 7807 body without leaking token-validation details.
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => TypedResults.Ok(new { status = "healthy" })).AllowAnonymous();
var orders = app.MapGroup("/api/orders")
    .AddEndpointFilter(async (context, next) =>
    {
        // Authorized responses must not be stored by browsers or shared proxies.
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(context);
    });
orders.MapGet("", (ConcurrentQueue<Order> store) => TypedResults.Ok(store.ToArray()))
    .RequireAuthorization(Identity.Read);
orders.MapPost("", (CreateOrder request, ConcurrentQueue<Order> store) =>
{
    if (!request.IsValid)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
            detail: "Product must be 1–120 nonblank characters after trimming; quantity must be 1–1000.");

    var order = new Order(Guid.NewGuid(), request.Product!.Trim(), request.Quantity);
    store.Enqueue(order);
    return Results.Created((string?)null, order);
}).RequireAuthorization(Identity.Write);

app.Run();

public partial class Program { }
