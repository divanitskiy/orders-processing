# Order Processing Service

A .NET 8 microservice demo that accepts orders via HTTP, queues them through RabbitMQ, and processes them asynchronously with a MassTransit consumer backed by PostgreSQL.

## Architecture

![Architecture](OrderProcessingService.png)

The API persists the order immediately and returns `202 Accepted`. The MassTransit consumer (`ProcessOrderHandler`) picks up the message, validates and decrements inventory, applies discounts, and marks the order `Processed` or `Failed`.

## How to Run

**Prerequisites:** Docker Desktop (or Docker + Compose v2).

```bash
docker compose up --build
```

| Service | URL | Notes |
|---|---|---|
| API + Swagger UI | http://localhost:8080/swagger | |
| RabbitMQ Management | http://localhost:15672 | guest / guest |
| Adminer (PostgreSQL) | http://localhost:8081 | Server: `postgres`, User/Pass/DB: `orders` |

### Place an order

```bash
curl -X POST http://localhost:8080/orders \
  -H "Content-Type: application/json" \
  -d '{
    "items": [
      { "productId": "PROD-001", "quantity": 5 },
      { "productId": "PROD-004", "quantity": 2 }
    ]
  }'
```

Response (`202 Accepted`):
```json
{ "orderId": "...", "status": "Pending", "createdAt": "..." }
```

### Trigger a failed order

PROD-003 has zero stock and always exercises the `Failed` path:

```bash
curl -X POST http://localhost:8080/orders \
  -H "Content-Type: application/json" \
  -d '{"items": [{ "productId": "PROD-003", "quantity": 1 }]}'
```

### Other endpoints

```bash
GET /orders          # all orders for this service instance
GET /orders/{id}     # single order by ID
GET /inventory       # current stock levels
```

## Running Tests

No Docker needed — tests use an in-memory database and MassTransit's in-memory harness:

```bash
dotnet test
```

## Observability

Structured logs are written to stdout. Key log events:

| Message fragment | Level | Emitted by |
|---|---|---|
| `Order received: OrderId=` | Info | API — order accepted and queued |
| `Processing order: OrderId=` | Info | Consumer — message received from queue |
| `Order not found: OrderId=` | Warn | Consumer — order ID in message has no DB row |
| `Failed to process OrderId=` | Warn | Consumer — out of stock or unknown product |
| `Order processed successfully: OrderId=` | Info | Consumer — committed, inventory decremented |

Filter by event in PowerShell:

```powershell
docker logs orders-processing-api-1 | Select-String "Processing order"
docker logs orders-processing-api-1 | Select-String "Failed to process"
docker logs orders-processing-api-1 | Select-String "Order processed successfully"
```

The service also exposes a `orders.total` counter via the .NET Meter API (`System.Diagnostics.Metrics`) under the meter name `OrderProcessing`, tagged by `result` (`processed` / `failed`). View live with:

```bash
dotnet-counters monitor --process-id <pid> --counters OrderProcessing
```

## Inventory

Products are seeded from [inventory.json](src/OrderProcessing.Api/inventory.json) into the `inventory` table on first startup. Subsequent restarts read from the database — the JSON file is only used when the table is empty.

| ProductId | Name | Stock | Price |
|---|---|---|---|
| PROD-001 | Widget A | 100 | $9.99 |
| PROD-002 | Widget B | 50 | $24.99 |
| PROD-003 | Widget C | **0** (exercises Failed path) | $4.99 |
| PROD-004 | Gadget X | 200 | $49.99 |

## Business Logic

1. **Inventory validation** — each item is checked against the `inventory` table. Unknown product or insufficient stock → order marked `Failed`.
2. **Atomic stock decrement** — inventory is decremented via a conditional `UPDATE ... WHERE stock_available >= qty`. The database enforces atomicity; if the row was concurrently depleted between the check and the update the `rowsAffected` is `0` and the order fails without any retry needed.
3. **Pricing** — unit prices are taken from the catalog at processing time, not from the request body.
4. **Discount** — applied to `TotalAmount` after all items are validated:
   - ≥ $500 → 15%
   - ≥ $200 → 10%
   - ≥ $100 → 5%
5. **Atomicity** — the inventory decrement and the order status update run inside a single PostgreSQL transaction. A failure at any point rolls back both.

## Design Decisions

**MassTransit over raw `RabbitMQ.Client`** — provides a clean `IConsumer<T>` model, handles durable queue declaration, connection pooling, acks/nacks, and dead-letter routing. Its in-memory test harness (`AddMassTransitTestHarness`) replaces the real broker in tests with no code changes to the consumer.

**Persist before publish** — the order is written to PostgreSQL first, then the message is published to RabbitMQ. If the publish fails the order stays `Pending` and can be reprocessed; no order is lost. A full outbox pattern is out of scope for a demo.

**Conditional UPDATE for inventory concurrency** — instead of optimistic concurrency (row-version / xmin), the consumer issues `UPDATE inventory SET stock_available = stock_available - @qty WHERE stock_available >= @qty`. PostgreSQL's Read Committed isolation means a blocked concurrent writer re-evaluates the `WHERE` clause after the first writer commits, so no retry storm occurs. This avoids serialising writers through a single row-version check while still being safe under concurrent load.

**Inventory in PostgreSQL, seeded from JSON** — the inventory table is a first-class DB entity (stock levels change as orders are processed), but bootstrapping from a static JSON file avoids an admin CRUD API for the demo. The JSON is only consulted when the table is empty.

**Single project** — both the HTTP API and the MassTransit consumer run in the same process. MassTransit registers the consumer as a hosted service automatically; no second container is needed.

**Status stored as string** — `Pending`, `Processed`, `Failed` are stored as text in PostgreSQL for readability when inspecting the database directly.

## Assumptions

- **No authentication** — `CustomerId` is a `Guid` generated once at startup as a `static readonly` field on the controller. All orders from a given service instance share the same customer ID. The read endpoints filter by this ID so instances can't see each other's orders.
- **Prices are canonical** — unit prices stored on `OrderItem` come from the inventory catalog at processing time, not from the client request. The client only supplies `productId` and `quantity`.
- **No order retry** — a `Failed` order stays `Failed`. Re-ordering requires a new `POST /orders`.
- **Migrations on startup** — EF Core migrations are applied automatically when the API starts. Acceptable for a demo; a production system would run migrations as a separate step before deploying the new image.
