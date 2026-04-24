using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderProcessing.Api.Data;
using OrderProcessing.Api.Domain;
using OrderProcessing.Api.Services;

namespace OrderProcessing.Api.Messaging;

public class ProcessOrderHandler(
    AppDbContext db,
    ILogger<ProcessOrderHandler> logger,
    OrderMetrics metrics) : IConsumer<OrderMessage>
{
    public async Task Consume(ConsumeContext<OrderMessage> context)
    {
        var ct = context.CancellationToken;
        var orderId = context.Message.OrderId;
        logger.LogInformation("Processing order: OrderId={OrderId}", orderId);

        var order = await db.Orders
            .Include(o => o.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

        if (order is null)
        {
            logger.LogWarning("Order not found: OrderId={OrderId}", orderId);
            metrics.RecordFailed();
            return;
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var productIds = order.Items
                .Select(i => i.ProductId)
                .ToList();

            var inventoryItems = await db.Inventory
                .AsNoTracking()
                .Where(i => productIds.Contains(i.ProductId))
                .ToDictionaryAsync(i => i.ProductId, ct);

            foreach (var item in order.Items)
            {
                if (!inventoryItems.TryGetValue(item.ProductId, out var catalogItem))
                {
                    logger.LogWarning($"Failed to process OrderId={orderId}: Product '{item.ProductId}' not found in inventory catalog.");
                    await Fail(orderId, order, transaction, ct);
                    return;
                }

                if (catalogItem.StockAvailable < item.Quantity)
                {
                    logger.LogWarning($"Failed to process OrderId={orderId}: Insufficient stock for '{item.ProductId}': requested {item.Quantity}, available {catalogItem.StockAvailable}.");
                    await Fail(orderId, order, transaction, ct);
                    return;
                }

                var rowsAffected = await db.Inventory
                    .Where(i => i.ProductId == item.ProductId && i.StockAvailable >= item.Quantity)
                    .ExecuteUpdateAsync(
                        x => x.SetProperty(i => i.StockAvailable, i => i.StockAvailable - item.Quantity),
                        ct);
                if (rowsAffected == 0)
                {
                    logger.LogWarning($"Failed to process OrderId={orderId}: Cannot fulfill '{item.ProductId}': out of stock.");
                    await Fail(orderId, order, transaction, ct);
                    return;
                }

                catalogItem.StockAvailable -= item.Quantity;

                item.UnitPrice = catalogItem.Price;
                order.TotalAmount += catalogItem.Price * item.Quantity;
            }

            var discountRate = CalculateDiscount(order.TotalAmount);
            if (discountRate > 0)
            {
                order.TotalAmount = Math.Round(order.TotalAmount * (1 - discountRate), 4);
                logger.LogInformation("Applied {DiscountPct}% discount to order {OrderId} — new total: {Total}",
                    discountRate * 100, orderId, order.TotalAmount);
            }

            order.DiscountRate = discountRate;
            order.Status = OrderStatus.Processed;
            order.UpdatedAt = DateTimeOffset.UtcNow;
            db.Orders.Update(order);

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            metrics.RecordProcessed();
            logger.LogInformation("Order processed successfully: OrderId={OrderId} — status: {Status} — total: {Total}",
                orderId, order.Status, order.TotalAmount);
        }
    }

    private async Task Fail(Guid orderId, Order order, IDbContextTransaction? transaction, CancellationToken ct)
    {
        if (transaction is not null)
            await transaction.RollbackAsync(ct);

        order.TotalAmount = 0;
        order.Status = OrderStatus.Failed;
        order.UpdatedAt = DateTimeOffset.UtcNow;

        db.Orders.Update(order);
        await db.SaveChangesAsync(ct);

        metrics.RecordFailed();
    }

    private static decimal CalculateDiscount(decimal totalAmount) => totalAmount switch
    {
        >= 500 => 0.15m,
        >= 200 => 0.10m,
        >= 100 => 0.05m,
        _ => 0.00m
    };
}