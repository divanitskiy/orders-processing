using System.ComponentModel.DataAnnotations;

namespace OrderProcessing.Api.Dtos;

public record CreateOrderItemRequest(
    [Required, StringLength(200)] string ProductId,
    [Range(1, 10_000)] int Quantity
);