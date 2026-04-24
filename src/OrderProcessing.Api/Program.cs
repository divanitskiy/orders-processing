using MassTransit;
using Microsoft.EntityFrameworkCore;
using OrderProcessing.Api.Data;
using OrderProcessing.Api.Domain;
using OrderProcessing.Api.Messaging;
using OrderProcessing.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(opts =>
    opts.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSingleton<IInventorySeeder, JsonInventorySeeder>();
builder.Services.AddSingleton<OrderMetrics>();

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<ProcessOrderHandler>();

    x.UsingRabbitMq((ctx, cfg) =>
    {
        cfg.Host(builder.Configuration["RabbitMq:Host"], h =>
        {
            h.Username(builder.Configuration["RabbitMq:Username"]!);
            h.Password(builder.Configuration["RabbitMq:Password"]!);
        });
        cfg.UseMessageRetry(r =>
        {
            r.Handle<DbUpdateConcurrencyException>();
            r.Interval(3, TimeSpan.FromSeconds(1));
        });
        cfg.ConfigureEndpoints(ctx);
    });
});

builder.Services.AddControllers();
builder.Services.AddSwaggerGen();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
    else
        await db.Database.EnsureCreatedAsync();

    if (!await db.Inventory.AnyAsync())
    {
        var seeder = scope.ServiceProvider.GetRequiredService<IInventorySeeder>();
        var items = await seeder.LoadInitialItemsAsync();
        db.Inventory.AddRange(items
            .Select(x => new InventoryItem
            {
                ProductId = x.ProductId,
                Name = x.Name,
                Price = x.Price,
                StockAvailable = x.StockAvailable,
                CreatedAt = DateTimeOffset.UtcNow
            }));
        await db.SaveChangesAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();

app.Run();

public partial class Program
{ }