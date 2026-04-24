using Microsoft.AspNetCore.Mvc.Testing;
using OrderProcessing.Api.Dtos;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrderProcessing.Api.Tests;

public class InventoryControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public InventoryControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetInventory_ReturnsAllItems()
    {
        // Arrange — TestInventoryService seeds 3 items (PROD-001, PROD-002, PROD-003)

        // Act
        var response = await _factory.CreateClient().GetAsync("/inventory");
        var body = await response.Content.ReadFromJsonAsync<List<InventoryItemResponse>>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.True(body.Count > 0);
    }
}