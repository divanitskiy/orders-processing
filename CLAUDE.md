# Order Processing Service

A small .NET 8 microservice demo: accept orders over HTTP, process them asynchronously, persist to PostgreSQL.

This is a **demo / take-home task**, not production code. Optimize for clarity and a working end-to-end flow over robustness.

## Architecture

```
HTTP POST /orders ──► API ──► RabbitMQ ──► Worker ──► PostgreSQL
                       │                                  ▲
                       └──── insert (status=Pending) ─────┘
```

- **API** accepts an order, persists it as `Pending`, publishes a message to RabbitMQ, returns `202 Accepted` immediately.
- **Worker** (hosted `BackgroundService`) consumes the queue, runs business logic (validate against inventory, calculate discount), and updates the order to `Processed` (or `Failed`).
- **Inventory** is read-only, loaded from a static JSON file at startup — not stored in the database.

## Tech stack

- **.NET 8** — minimal API
- **PostgreSQL** + **EF Core** (Npgsql provider) — orders persistence, code-first migrations
- **RabbitMQ** — async work queue between API and worker
- **Docker Compose** — runs api + worker + postgres + rabbitmq together
- **Serilog** (or built-in `ILogger`) to stdout — observability via `docker logs`

## Core entities

- **Order** — `Id`, `CustomerId`, `Items` (collection), `TotalAmount`, `Status` (`Pending` / `Processed` / `Failed`), `CreatedAt`, `ProcessedAt`. Stored in Postgres.
- **OrderItem** — `ProductId`, `Quantity`, `UnitPrice`. Owned by `Order`.
- **InventoryItem** — `ProductId`, `Name`, `StockAvailable`, `Price`. Loaded from `inventory.json`, in-memory only.

## Key decisions / constraints

- **RabbitMQ over Redis**: explicit chosen mechanism. A real broker (durable queues, acks) is a better fit for "process exactly once" semantics than Redis pub/sub or lists.
- **Inventory as static JSON**: simplifies the demo — no second migration, no admin CRUD. Worker reads it at startup; treat it as a read-only catalog.
- **Order persisted before publish**: write to DB first, then publish. If the publish fails the order remains `Pending` and can be retried; we never lose the order. (Outbox pattern is overkill for a demo — accept the small window where DB commits but publish fails.)
- **Status enum**: `Pending → Processed | Failed`. No retry logic in the demo; failed = failed.
- **No authentication**: out of scope for the demo. `CustomerId` is not supplied by the caller — it is a `static readonly` field on `OrdersController`, generated once via `Guid.NewGuid()` at class-load time. All orders from a given service instance share the same customer ID. This reflects the assumption that the service is single-tenant for the demo.

## Running

`docker compose up --build` — brings up api (port 8080), worker, postgres, rabbitmq (management UI on 15672).

## Testing

- Framework: **xUnit** (`[Fact]`, `[Theory]`)
- Assertions: **xUnit's `Assert` class** only — no FluentAssertions, no NUnit
- Pattern: **Arrange / Act / Assert** with `// Arrange`, `// Act`, `// Assert` comments in every test
- Integration tests use `WebApplicationFactory<Program>` + MassTransit in-memory harness (`AddMassTransitTestHarness`)
- DB swapped to `UseInMemoryDatabase` in `CustomWebApplicationFactory`

## Conventions

- Async/await all I/O paths; no `.Result` / `.Wait()`.
- DTOs at the API boundary; do not expose EF entities directly.
- Migrations checked into the repo; applied automatically on startup for the demo.
- Log every order at receive and at processing-completion with `OrderId` so the count of processed orders is greppable from `docker logs`.
