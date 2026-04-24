using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderProcessing.Api.Data;
using OrderProcessing.Api.Domain;
using OrderProcessing.Api.Dtos;
using OrderProcessing.Api.Messaging;

namespace OrderProcessing.Api.Controllers;

[ApiController]
[Route("orders")]
public class OrdersController(
    AppDbContext db,
    IPublishEndpoint publishEndpoint,
    ILogger<OrdersController> logger) : ControllerBase
{
    // No auth in this demo — CustomerId is generated once per service instance at startup.
    private static readonly string CustomerId = Guid.NewGuid().ToString();

    [HttpGet]
    [ProducesResponseType(typeof(List<OrderResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrders()
    {
        var orders = await db.Orders
            .Include(o => o.Items)
            .Where(o => o.CustomerId == CustomerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return Ok(orders.Select(ToResponse));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrder(Guid id)
    {
        var order = await db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id && o.CustomerId == CustomerId);

        return order is null ? NotFound() : Ok(ToResponse(order));
    }

    [HttpPost]
    [ProducesResponseType(typeof(CreateOrderResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateOrder(
        [FromBody] CreateOrderRequest request)
    {
        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = CustomerId,
            Status = OrderStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow,
            Items = request.Items.Select(i => new OrderItem
            {
                ProductId = i.ProductId,
                Quantity = i.Quantity
            }).ToList()
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        logger.LogInformation("Order received: {OrderId} for customer {CustomerId} with {ItemCount} item(s)",
            order.Id, order.CustomerId, order.Items.Count);

        await publishEndpoint.Publish(new OrderMessage(order.Id));

        return AcceptedAtAction(
            nameof(GetOrder),
            new { id = order.Id },
            new CreateOrderResponse(order.Id, order.Status.ToString(), order.CreatedAt));
    }

    private static OrderResponse ToResponse(Order o) => new(
        o.Id,
        o.Status.ToString(),
        o.TotalAmount,
        o.CreatedAt,
        o.UpdatedAt,
        o.Items.Select(i => new OrderItemResponse(i.ProductId, i.Quantity, i.UnitPrice)).ToList()
    );
}