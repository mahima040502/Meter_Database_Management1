# MDMS Phase 3: Depth & Integration

Meter Data Management System (MDMS) built with **ASP.NET Core (.NET 10)**, **PostgreSQL**, **EF Core**, **RabbitMQ**, and **Docker Compose**.

## Architecture

- **`Frontend/MDMS.Web`**: ASP.NET Core MVC + Razor frontend. Communicates exclusively with `Backend/MDMS.API` over HTTP using `HttpClient` + `JwtForwardingHandler`. Never connects directly to PostgreSQL or RabbitMQ.
- **`Backend/MDMS.API`**: JWT-protected Web API with Role (`EnterpriseAdmin`, `ZoneAdmin`, `Customer`) and Zone authorization.
- **`Backend/MDMS.Application`**: Use-case contracts, DTOs, and `BillingSettings`.
- **`Backend/MDMS.Domain`**: Business entities (`Bill`, `PaymentTransaction`, `Alert`, `BulkCommandRequest`, `MeterCommand`, `Meter`, `MeterReading`, `User`, `Zone`).
- **`Backend/MDMS.Infrastructure`**: EF Core PostgreSQL persistence (`ApplicationDbContext` + migrations) and `RabbitMqCommandPublisher`.
- **`Backend/MDMS.Worker`**: .NET 10 Worker Service consuming `mdms.commands.queue` from RabbitMQ, executing simulated `PingMeter` and `RequestLatestReading` handlers idempotently, and persisting results to PostgreSQL.
- **`Backend/MDMS.Tests`**: xUnit tests for billing, mock payments, high-consumption alerts, bulk commands, and worker idempotency.

## Quick Start with Docker Compose

```bash
docker compose up --build
```

Services started on `mdms-network`:
- `mdms-web`: http://localhost:5080
- `mdms-api`: http://localhost:5000
- `rabbitmq` Management UI: http://localhost:15672 (`mdms_mq` / `mdms_mq_password_2026`)
- `postgres`: `localhost:5432` (`mdms` / `mdms_user` / `mdms_password_2026`)

To stop:
```bash
docker compose down
```

## Key Environment Variables

- `ConnectionStrings__DefaultConnection`: PostgreSQL connection string
- `Jwt__SigningKey`: JWT signing key (minimum 32 characters)
- `Billing__FixedTariffPerKwh`: Fixed per-kWh tariff (default `5.0`)
- `Billing__HighConsumptionThresholdKwh`: High-consumption alert threshold (default `200.0`)
- `RabbitMQ__HostName`, `RabbitMQ__Port`, `RabbitMQ__UserName`, `RabbitMQ__Password`
- `Api__BaseUrl`: Internal API URL for `MDMS.Web` (e.g., `http://mdms-api:8080`)

## End-to-End Demo Steps

1. Sign in to `MDMS.Web` (`http://localhost:5080`).
2. **Billing (`/Phase3/Billing`)**: Select a meter and billing period (e.g. `2026-11`), click **Generate Bill**. If consumption exceeds `200 kWh`, a high-consumption alert is automatically created.
3. **Dummy Payment (`/Phase3/Pay?billId=...`)**: Select `UPI`, `Card`, or `Net Banking`, test `Failed` (bill remains `Unpaid`) and `Succeeded` (bill becomes `Paid`).
4. **Alerts (`/Phase3/Alerts`)**: View high-consumption alerts scoped to your role/zone.
5. **Bulk Commands (`/Phase3/BulkCommands`)**: Select multiple meters, choose `Ping Meter` or `Request Latest Reading`, submit, and refresh `/Phase3/BulkCommandStatus/{requestId}` to see `MDMS.Worker` results.
