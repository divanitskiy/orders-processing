using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderProcessing.Api.Data;
using OrderProcessing.Api.Dtos;

namespace OrderProcessing.Api.Controllers;

[ApiController]
[Route("inventory")]
public class InventoryController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<InventoryItemResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInventory()
    {
        var items = await db.Inventory
            .AsNoTracking()
            .ToListAsync();
        var response = items
            .Select(i => new InventoryItemResponse(i.ProductId, i.Name, i.StockAvailable, i.Price))
            .ToList();

        return Ok(response);
    }
}