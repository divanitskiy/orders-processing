namespace OrderProcessing.Api.Dtos;

public record OrderResponse(
    Guid Id,
    string Status,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    List<OrderItemResponse> Items
);