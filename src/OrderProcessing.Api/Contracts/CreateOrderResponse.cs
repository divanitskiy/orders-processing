namespace OrderProcessing.Api.Dtos;

public record CreateOrderResponse(
    Guid OrderId,
    string Status,
    DateTimeOffset CreatedAt
);