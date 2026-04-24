namespace OrderProcessing.Api.Domain;

public class InventoryItem
{
    public int Id { get; set; }

    public string ProductId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int StockAvailable { get; set; }

    public decimal Price { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}