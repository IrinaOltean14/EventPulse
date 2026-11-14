# EventPulse

EventPulse is a containerized conference session booking system. It demonstrates a secured REST API, asynchronous messaging, event streaming, a serverless function, SignalR notifications, and a React micro-frontend architecture.

## Architecture

```mermaid
flowchart LR
    Browser[Browser]
    Nginx[Nginx reverse proxy and load balancer]
    Shell[React shell]
    Attendee[Attendee micro-frontend]
    Admin[Admin micro-frontend]
    Gateway[Gateway replicas]
    PostgreSQL[(PostgreSQL)]
    Redis[(Redis SignalR backplane)]
    RabbitMQ[(RabbitMQ)]
    Kafka[(Kafka)]
    TicketWorker[Ticket worker]
    AnalyticsWorker[Analytics worker]
    BadgeFunction[QR badge Azure Function]

    Browser --> Nginx
    Nginx --> Shell
    Nginx --> Attendee
    Nginx --> Admin
    Nginx -->|REST API| Gateway
    Nginx -->|SignalR / WebSockets| Gateway
    Gateway --> PostgreSQL
    Gateway <--> Redis
    Gateway --> RabbitMQ
    Gateway --> Kafka
    RabbitMQ --> TicketWorker
    TicketWorker --> RabbitMQ
    Kafka --> AnalyticsWorker
    AnalyticsWorker --> RabbitMQ
    RabbitMQ --> Gateway
    TicketWorker --> BadgeFunction
```

### Services

| Service                        | Responsibility                                                                                                 |
| ------------------------------ | -------------------------------------------------------------------------------------------------------------- |
| Nginx                          | Public entry point; serves as reverse proxy and distributes API requests between Gateway replicas.             |
| Gateway                        | ASP.NET Core REST API, JWT authentication, SignalR hub, and message producer/consumer.                         |
| PostgreSQL                     | Shared persistent database for Gateway users and sessions.                                                     |
| Redis                          | SignalR backplane that shares live notifications between Gateway replicas. It is not the application database. |
| RabbitMQ                       | Delivers booking commands, ticket completion events, and capacity alerts between services.                     |
| TicketWorker                   | Consumes booking commands, records tickets, and publishes ticket completion events.                            |
| Kafka                          | Streams reservation events to analytics.                                                                       |
| AnalyticsWorker                | Consumes reservation events, stores analytics/audit records, and publishes capacity alerts.                    |
| BadgeFunction                  | Azure Functions HTTP-triggered service that generates QR badge images.                                         |
| Shell, attendee-mfe, admin-mfe | React applications. The shell loads the attendee and admin applications as federated micro-frontends.          |

### Booking and notification flow

1. The browser loads the shell through Nginx. The shell fetches the attendee or admin micro-frontend when needed.
2. The user signs in through the Gateway and receives a JWT. Protected booking and admin API operations require authorization.
3. The attendee submits a booking. The Gateway publishes a booking command to RabbitMQ and a reservation event to Kafka.
4. The TicketWorker processes the booking, stores ticket data, and publishes a ticket-processed event through RabbitMQ.
5. The Gateway consumes that event, updates session capacity, and sends SignalR notifications: capacity changes and the admin live feed are broadcasts; ticket confirmation is sent to the attendee.
6. The AnalyticsWorker consumes Kafka events and records analytics. When a session reaches the configured threshold, it publishes a RabbitMQ alert; the Gateway forwards the alert to the admin app over SignalR.
7. The attendee requests a QR badge from the BadgeFunction after receiving the ticket confirmation.

Redis lets a notification sent through one Gateway instance reach clients connected to the other instances. Nginx uses IP-based affinity for SignalR connections and round-robin balancing for REST API requests. The Redis backplane is what shares notifications; affinity alone does not.

## Run with Docker Compose

Prerequisites: Docker Desktop (or another Docker Engine with Compose) must be running.

From the repository root:

```powershell
docker compose up -d --build --scale gateway=3
docker compose ps
docker compose logs --tail=100 gateway-init gateway gateway-db redis nginx
```

The first command builds and starts the services in the background with three Gateway instances. The one-time `gateway-init` service applies EF Core migrations and inserts the demo users and sessions before Gateway instances start. PostgreSQL data is stored in the `gateway_postgres_data` named volume.

```powershell
docker compose down
```

To stop the services and delete named volumes, including PostgreSQL, Kafka, and RabbitMQ data:

```powershell
docker compose down --volumes
```

The second command permanently removes that stored data.

## Scaling notes

- Scale the Gateway with `docker compose up -d --build --scale gateway=3`. The Gateway has no fixed container name, so Compose can create replicas.
- Nginx 1.28 resolves the Gateway service's changing container addresses and balances REST API requests. SignalR connections use IP affinity and Redis for cross-instance messages.
- This demonstrates multiple app instances on one Docker host. It is not multi-machine high availability: the Gateway instances, Nginx, PostgreSQL, Redis, RabbitMQ, and Kafka are still dependent on the same host and single broker/database instances.
- Compose keeps the demo setup simple; before production use, add production secrets, database backups and availability, broker/Redis security, monitoring, and an orchestrator or multi-host deployment.

## Project layout

- `backend/Gateway` — REST API, authentication, SignalR, and message integration
- `backend/TicketWorker` — asynchronous ticket processing
- `backend/AnalyticsWorker` — Kafka consumer and analytics
- `backend/BadgeFunction` — QR badge Azure Function
- `backend/Contracts` — shared messaging contracts
- `frontend/shell` — application shell and login
- `frontend/attendee-mfe` — attendee booking experience
- `frontend/admin-mfe` — admin monitoring dashboard
- `docker/nginx.conf` — reverse proxy and load-balancing configuration
- `docker-compose.yml` — local multi-container deployment
