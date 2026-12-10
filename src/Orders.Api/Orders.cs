namespace Orders.Api;

public sealed record CreateOrder(string? Product, int Quantity)
{
    public bool IsValid => Product?.Trim().Length is > 0 and <= 120 && Quantity is >= 1 and <= 1000;
}

public sealed record Order(Guid Id, string Product, int Quantity);
