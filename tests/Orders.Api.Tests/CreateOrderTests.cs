using Xunit;

namespace Orders.Api.Tests;

public sealed class CreateOrderTests
{
    [Theory]
    [InlineData(null, 1, false)]
    [InlineData("  ", 1, false)]
    [InlineData("A", 0, false)]
    [InlineData("A", 1001, false)]
    [InlineData(" A ", 1, true)]
    [InlineData("A", 1000, true)]
    public void Checks_product_and_quantity(string? product, int quantity, bool valid) =>
        Assert.Equal(valid, new CreateOrder(product, quantity).IsValid);

    [Theory]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void Enforces_trimmed_product_length(int length, bool valid) =>
        Assert.Equal(valid, new CreateOrder($" {new string('x', length)} ", 1).IsValid);
}
