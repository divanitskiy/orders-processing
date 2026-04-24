namespace OrderProcessing.Api.Dtos;

public record InventoryItemResponse(
    string ProductId,
    string Name,
    int StockAvailable,
    decimal Price
);
