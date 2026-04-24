using OrderProcessing.Api.Domain;

namespace OrderProcessing.Api.Services;

public interface IInventorySeeder
{
    Task<IReadOnlyList<InventoryItem>> LoadInitialItemsAsync(CancellationToken ct = default);
}
