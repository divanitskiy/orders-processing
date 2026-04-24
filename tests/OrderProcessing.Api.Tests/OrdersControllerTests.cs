using MassTransit.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderProcessing.Api.Data;
using OrderProcessing.Api.Domain;
using OrderProcessing.Api.Dtos;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrderProcessing.Api.Tests;

public class OrdersControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;
    private readonly WebApplicationFactory<Program> _factory;

    public OrdersControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PostOrders_ValidRequest_Returns202WithPendingStatus()
    {
        // Arrange
        var request = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new("PROD-001", 2) });

        // Act
        var response = await _client.PostAsJsonAsync("/orders", request);
        var body = await response.Content.ReadFromJsonAsync<CreateOrderResponse>();

        // Assert
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.OrderId);
        Assert.Equal("Pending", body.Status);
    }

    [Fact]
    public async Task PostOrders_NullItems_Returns400()
    {
        // Arrange
        var payload = new { Items = (object?)null };

        // Act
        var response = await _client.PostAsJsonAsync("/orders", payload);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_EmptyItems_Returns400()
    {
        // Arrange
        var payload = new { CustomerId = "CUST-1", Items = Array.Empty<object>() };

        // Act
        var response = await _client.PostAsJsonAsync("/orders", payload);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_InStockProduct_ConsumerSetsStatusProcessed()
    {
        // Arrange
        const int productsAmount = 2;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await db.Inventory
            .FirstAsync(x => x.StockAvailable > productsAmount);
        var request = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new(product.ProductId, productsAmount) });

        // Act
        var response = await _client.PostAsJsonAsync("/orders", request);
        var body = await response.Content.ReadFromJsonAsync<CreateOrderResponse>();
        var orderId = body!.OrderId;

        await Task.Delay(500);

        // Assert
        var order = await db.Orders.FindAsync(orderId);

        Assert.NotNull(order);
        Assert.Equal(OrderStatus.Processed, order.Status);
        Assert.Equal(product.Price * productsAmount * (1 - order.DiscountRate), order.TotalAmount);
        Assert.NotNull(order.UpdatedAt);
    }

    [Fact(Skip = "Manual run only")]
    public async Task PostManyOrders_ShouldRespectQuantity()
    {
        // Arrange
        const int productsAmount = 2;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = new InventoryItem
        {
            ProductId = Guid.NewGuid().ToString(),
            Name = Guid.NewGuid().ToString(),
            StockAvailable = 2000,
            Price = 4,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Inventory
            .Add(product);
        await db.SaveChangesAsync();

        var request = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new(product.ProductId, productsAmount) });

        // Act
        var tasks = Enumerable.Range(0, 1001)
            .Select(x => _client.PostAsJsonAsync("/orders", request))
            .ToList();
        var responseMessages = await Task.WhenAll(tasks);
        var responses = await Task.WhenAll(
            responseMessages.Select(x => x.Content.ReadFromJsonAsync<CreateOrderResponse>()));

        await Task.Delay(10000);

        // Assert
        var orderIds = responses
            .Select(x => x?.OrderId)
            .Where(x => x != null)
            .ToList();
        var order = await db.Orders
            .Where(x => orderIds.Contains(x.Id))
            .ToListAsync();

        Assert.Equal(1000, order.Count(x => x.Status == OrderStatus.Processed));
        Assert.Equal(1, order.Count(x => x.Status == OrderStatus.Failed));
    }

    [Fact]
    public async Task GetOrders_ReturnsAllOrders()
    {
        // Arrange
        var request = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new("PROD-001", 1) });
        await _client.PostAsJsonAsync("/orders", request);

        // Act
        var response = await _client.GetAsync("/orders");
        var body = await response.Content.ReadFromJsonAsync<List<OrderResponse>>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.NotEmpty(body);
    }

    [Fact]
    public async Task GetOrderById_ExistingId_ReturnsOrder()
    {
        // Arrange
        var createRequest = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new("PROD-002", 3) });
        var createResponse = await _client.PostAsJsonAsync("/orders", createRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<CreateOrderResponse>();

        // Act
        var response = await _client.GetAsync($"/orders/{created!.OrderId}");
        var body = await response.Content.ReadFromJsonAsync<OrderResponse>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal(created.OrderId, body.Id);
        Assert.Single(body.Items);
        Assert.Equal("PROD-002", body.Items[0].ProductId);
    }

    [Fact]
    public async Task GetOrderById_UnknownId_Returns404()
    {
        // Arrange
        var unknownId = Guid.NewGuid();

        // Act
        var response = await _client.GetAsync($"/orders/{unknownId}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_DifferentCustomerId_Returns404()
    {
        // Arrange — seed an order that belongs to a different customer
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var otherOrder = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = "other-customer",
            Status = OrderStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow,
            TotalAmount = 9.99m,
            Items = new List<OrderItem>
            {
                new() { ProductId = "PROD-001", Quantity = 1, UnitPrice = 9.99m }
            }
        };
        db.Orders.Add(otherOrder);
        await db.SaveChangesAsync();

        // Act
        var response = await _client.GetAsync($"/orders/{otherOrder.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostOrders_OutOfStockProduct_ConsumerSetsStatusFailed()
    {
        // Arrange — PROD-003 has 0 stock in TestInventoryService
        var request = new CreateOrderRequest(
            new List<CreateOrderItemRequest> { new("PROD-003", 1) });

        // Act
        var response = await _client.PostAsJsonAsync("/orders", request);
        var body = await response.Content.ReadFromJsonAsync<CreateOrderResponse>();
        var orderId = body!.OrderId;

        await Task.Delay(500);

        // Assert
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.FindAsync(orderId);

        Assert.NotNull(order);
        Assert.Equal(OrderStatus.Failed, order.Status);
    }
}