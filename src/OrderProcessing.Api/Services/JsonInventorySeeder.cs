using System.Text.Json;
using OrderProcessing.Api.Domain;

namespace OrderProcessing.Api.Services;

public class JsonInventorySeeder(IWebHostEnvironment env) : IInventorySeeder
{
    public async Task<IReadOnlyList<InventoryItem>> LoadInitialItemsAsync(CancellationToken ct = default)
    {
        var filePath = Path.Combine(env.ContentRootPath, "inventory.json");
        await using var stream = File.OpenRead(filePath);
        var data = await JsonSerializer.DeserializeAsync<InventoryFile>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }, ct) ?? throw new InvalidOperationException("inventory.json is missing or malformed.");

        return data.Items;
    }

    private record InventoryFile(List<InventoryItem> Items);
}