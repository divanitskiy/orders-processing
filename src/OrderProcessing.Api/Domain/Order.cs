namespace OrderProcessing.Api.Domain;

public class Order
{
    public Guid Id { get; set; }

    public string CustomerId { get; set; } = string.Empty;

    public List<OrderItem> Items { get; set; } = new();

    public decimal TotalAmount { get; set; }

    public decimal DiscountRate { get; set; }

    public OrderStatus Status { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}