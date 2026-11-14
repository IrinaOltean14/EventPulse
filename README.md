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

### End-to-end user flows

#### 1. Load the app and sign in

1. The browser requests the site from Nginx on port 80. Nginx proxies `/` to the `shell` frontend container.
2. The shell presents login or registration forms and sends the request to `POST /api/auth/login` or `POST /api/auth/register` on the Gateway.
3. The Gateway verifies or creates the user in PostgreSQL and returns a JWT with the user's identity and role. The shell keeps the token in browser `localStorage`.
4. Based on the role in the token, the shell loads `AttendeeApp` from the attendee micro-frontend or `AdminApp` from the admin micro-frontend. The shell and both remote apps are served by their own frontend containers; their module-federation remote entries are routed by Nginx.

#### 2. Book a session

1. The attendee micro-frontend fetches the public session catalog with `GET /api/sessions`. When the user books, it sends `POST /api/bookings` with the JWT in the `Authorization` header.
2. The Gateway validates the JWT, finds the session in PostgreSQL, and rejects an unknown session (`404`) or a session whose current capacity is zero (`409`). It creates a booking ID. At this point the booking is pending; the Gateway does not decrement capacity yet.
3. The Gateway publishes two separate messages:
   - A `ProcessTicketBookingCommand` to RabbitMQ for the TicketWorker to carry out the booking.
   - A `SeatReservedEvent` to Kafka for analytics.
4. If both publications succeed, the API responds `202 Accepted` with the booking ID and `Pending` status. The attendee UI waits for the later SignalR confirmation.

The RabbitMQ command is published using MassTransit. The configured `ticket-processing-queue` endpoint is bound to the corresponding MassTransit message exchange. Kafka receives a JSON-serialized `SeatReservedEvent`; the Kafka record key is the session ID as text, so events for the same session use the same key.

#### 3. Process the ticket (RabbitMQ)

1. The TicketWorker consumes `ProcessTicketBookingCommand` from **`ticket-processing-queue`**.
2. It rejects a negative amount. For a valid command it checks for an existing ticket with the same booking ID, so a retry can reuse a saved ticket instead of inserting a duplicate.
3. It saves a confirmed ticket to its own SQLite Ticket database.
4. If Mailjet SMTP is configured, it calls the BadgeFunction to generate a QR PNG and sends a confirmation email with that image attached. If SMTP is not configured, it logs that email was skipped; the ticket is still processed.
5. It publishes a `TicketProcessedEvent` to RabbitMQ.

#### 4. Update the Gateway and notify users (RabbitMQ → SignalR)

The Gateway replicas all connect to RabbitMQ and configure these named queues:

| RabbitMQ queue                           | Message consumed                   | Producer            | Consumer and result                                                                                                       |
| ---------------------------------------- | ---------------------------------- | ------------------- | ------------------------------------------------------------------------------------------------------------------------- |
| **`ticket-processing-queue`**            | `ProcessTicketBookingCommand`      | Gateway booking API | TicketWorker stores the ticket, optionally sends email, then publishes `TicketProcessedEvent`.                            |
| **`gateway-ticket-notifications-queue`** | `TicketProcessedEvent`             | TicketWorker        | One Gateway replica updates the session capacity in PostgreSQL and emits capacity, feed, and confirmation SignalR events. |
| **`gateway-session-alerts-queue`**       | `SessionNearingCapacityAlertEvent` | AnalyticsWorker     | One Gateway replica emits the capacity-alert SignalR event.                                                               |

These are MassTransit receive queues. A `Publish` sends a message to its MassTransit message-type exchange; the corresponding configured receive endpoint has a binding that routes it to the queue. Thus, the three queue names above are the explicitly configured queue names; MassTransit manages the message exchanges and bindings.

When a `TicketProcessedEvent` is consumed:

1. The Gateway finds the session by its title, decrements its capacity in PostgreSQL if seats remain, and broadcasts **`OnCapacityUpdated`** to all SignalR clients. The payload contains the session ID and remaining seats.
2. It broadcasts **`OnAdminLiveFeedUpdate`** to all SignalR clients. The payload contains the booking type, session, attendee, and processed timestamp. The admin micro-frontend displays this as a user-event feed.
3. It sends **`OnTicketConfirmed`** to the SignalR group named for the attendee's email. The hub adds a connected client to that group when the JWT supplies an email claim. The payload includes the booking ID, attendee, session, status, and a Gateway badge URL.
4. The attendee micro-frontend receives `OnTicketConfirmed`, clears the pending booking state, and requests the badge from `GET /api/bookings/{bookingId}/badge`. The Gateway calls the BadgeFunction and returns its PNG response to the browser.

#### 5. Analyze reservations and send capacity alerts (Kafka → RabbitMQ → SignalR)

1. The Gateway writes each `SeatReservedEvent` to the Kafka topic **`ticket-reserved-events`**. The event includes booking ID, session ID/name, attendee email, and occurrence time.
2. The AnalyticsWorker consumes that topic using the Kafka consumer group **`conference-analytics-group`**. This group ID is not a RabbitMQ queue; it identifies the Kafka consumers that share topic partitions and committed offsets.
3. For each event, AnalyticsWorker updates its own SQLite analytics database: it increments per-session reservation statistics and appends an audit record. It commits the Kafka offset only after processing has completed.
4. At **80% occupancy or above**, if it has not already sent an alert for that session, AnalyticsWorker publishes a `SessionNearingCapacityAlertEvent` to RabbitMQ. Severity is `Warning` from 80% to below 95%, and `Critical` at 95% or above. The current analytics initialization uses a maximum capacity of 100.
5. A Gateway replica consumes that event from **`gateway-session-alerts-queue`** and broadcasts **`OnSessionNearingCapacityAlert`** through SignalR. The admin micro-frontend displays the alert.

**Messaging names at a glance**

| Technology | Exact name                           | Kind              | Used for                                           |
| ---------- | ------------------------------------ | ----------------- | -------------------------------------------------- |
| RabbitMQ   | `ticket-processing-queue`            | Queue             | Booking commands for TicketWorker                  |
| RabbitMQ   | `gateway-ticket-notifications-queue` | Queue             | Processed-ticket events for Gateway                |
| RabbitMQ   | `gateway-session-alerts-queue`       | Queue             | Analytics capacity alerts for Gateway              |
| Kafka      | `ticket-reserved-events`             | Topic             | Reservation stream from Gateway to AnalyticsWorker |
| Kafka      | `conference-analytics-group`         | Consumer group ID | Identifies AnalyticsWorker's Kafka consumer group  |

Kafka has a topic and consumer group here, not a RabbitMQ-style named queue. RabbitMQ and Kafka are separate paths: the booking is sent to RabbitMQ for ticket processing and to Kafka for analytics.

#### 6. What Nginx and Redis do when Gateway is scaled

- Nginx sends REST API requests to the Gateway service's available replicas using round-robin balancing.
- For `/hubs/` SignalR requests, Nginx uses IP-based affinity and forwards WebSocket upgrade headers. Affinity helps a client's connection/reconnection reach a consistent replica; it does not share messages between replicas.
- **Redis is the SignalR backplane.** If the RabbitMQ consumer on Gateway replica A emits a SignalR event, Redis relays it so clients connected to replicas B or C can also receive it. Redis does not store users, tickets, or session data.
- Multiple Gateway replicas consuming the same RabbitMQ queue are competing consumers: one replica processes a given delivery. Redis then distributes its SignalR broadcast across all replicas.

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
