namespace OrderProcessing.Api.Dtos;

public record OrderItemResponse(
    string ProductId,
    int Quantity,
    decimal UnitPrice
);