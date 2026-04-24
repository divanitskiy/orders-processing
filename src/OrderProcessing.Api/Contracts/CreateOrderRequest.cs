using System.ComponentModel.DataAnnotations;

namespace OrderProcessing.Api.Dtos;

public record CreateOrderRequest(
    [Required, MinLength(1)] List<CreateOrderItemRequest> Items
);
