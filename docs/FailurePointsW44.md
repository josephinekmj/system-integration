# ChannelManagement – Failure points & reliability measures

Scope: `apps/channel-management-microservice/src/ChannelManagement.Api`, plus the Ocelot gateway routes and the shared `docker-compose.yml` entries that concern this service.

Severity: **High** = can take the service down or lose data · **Medium** = degrades requests · **Low** = edge case / operational.

## How we found them

We drew every boundary the service crosses (gateway → us, us → SQL Server, us → RabbitMQ, RabbitMQ → us, us → Jaeger/Prometheus) and asked the same questions for each one: _What if it is down? What if it is slow or hangs? What if it keeps failing? What if it fails halfway through something? What if it sends us garbage?_ Then we followed one request ("create channel") line by line through the code, and checked which defaults (timeouts, startup behaviour) we never chose ourselves.

---

## Task 01 – Identified failure points

### 1. Database (EF Core → SQL Server)

| #    | Failure point                                             | What happens                                                                                                                                      | Severity |
| ---- | --------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- | -------- |
| DB-1 | SQL Server container is down or restarting                | Every channel request throws `SqlException` → 500. No retry, so even a 2‑second blip fails requests.                                              | High     |
| DB-2 | SQL Server is slow or hangs (locks, overloaded container) | Default command timeout is 30 s and the connect timeout 15 s. Request threads are held that long; under load, healthy endpoints also stall.       | High     |
| DB-3 | Transient errors (deadlock victim, connection reset)      | Thrown straight to the caller as 500 although a single retry would succeed.                                                                       | Medium   |
| DB-4 | Service starts before the DB is ready                     | **Already mitigated in compose** (`depends_on: condition: service_healthy`). Still applies when the API runs outside compose (e.g. from the IDE). | Low      |

### 2. Message broker (RabbitMQ via EasyNetQ / `IMessageClient`)

| #    | Failure point                                                                            | What happens                                                                                                                                                                                                                                                                                                               | Severity             |
| ---- | ---------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------- |
| MQ-1 | RabbitMQ unavailable when an event is published after a DB write                         | `ChannelCreated/Updated/Deleted` are defined but **not yet published** by `ChannelService`. Once they are (after `SaveChangesAsync`), a failing publish turns a successful save into a 500, and other services never hear about the change. `MessagePostedHandler` already follows the same DB‑write‑then‑publish pattern. | High (once wired in) |
| MQ-2 | RabbitMQ unavailable when `ChannelQueryResponder` starts (or EasyNetQ gives up retrying) | Registration runs in `BackgroundService.ExecuteAsync` without try/catch. If it throws, .NET's default `BackgroundServiceExceptionBehavior.StopHost` **stops the whole application**, so the HTTP API goes down too, although it doesn't need RabbitMQ.                                                                     | High                 |
| MQ-3 | `ChannelQueryResponder` handler fails (e.g. DB down)                                     | No try/catch: EasyNetQ sends the raw exception message (SQL internals) back to the requester. With DB retries, the handler can also run longer than the requester's RPC timeout (EasyNetQ default 10 s), so the requester times out while we are still working.                                                            | Medium               |
| MQ-4 | Repeated publish/request failures while the broker is down                               | Every call pays the full wait before failing: slow failure instead of fast failure, piling up requests.                                                                                                                                                                                                                    | Medium               |
| MQ-5 | Poison message                                                                           | `MessagePostedHandler` throws a plain `Exception` for an unknown channel, so the message is redelivered/moved to EasyNetQ's error queue that nobody monitors. (The handler is not subscribed yet.)                                                                                                                         | Low                  |

### 3. Inbound path (Ocelot gateway → service)

| #    | Failure point                                                                       | What happens                                                                                                     | Severity |
| ---- | ----------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------- | -------- |
| GW-1 | ChannelManagement down or unreachable from the gateway                              | No timeout or circuit breaker on the `/channels` routes, so callers wait for the HTTP call to fail.              | High     |
| GW-2 | Service is slow (because of DB-2)                                                   | The gateway holds connections open for the full duration; slowness propagates to every client.                   | Medium   |
| GW-3 | `X-UserId` header missing (request bypasses the gateway, e.g. direct call on 18080) | Not read by the service yet. Once it is, a missing header must give 400/401, not a NullReferenceException → 500. | Low      |

### 4. Cross‑cutting

| #   | Failure point                                                                                                                                                                                             | Severity |
| --- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------- |
| X-1 | `/health` exists, but `AddHealthChecks()` has no checks registered, so it returns _Healthy_ even when SQL Server and RabbitMQ are down. Docker/gateway can't tell "process running" from "able to serve". | Medium   |
| X-2 | No bulkhead: one slow dependency (DB) can use all request capacity, also for requests that don't need it (e.g. `/metrics`).                                                                               | Low      |
| X-3 | Jaeger/OTLP exporter unavailable – telemetry export must never break requests (OTel exports in the background; verify by stopping Jaeger).                                                                | Low      |

---

## Task 02 – Reliability measures

We picked the High items first. Each measure sits in the layer **closest to the dependency it protects**, so business code (controllers, `ChannelService`) stays unchanged and every caller gets the same policy.

| Failure point | Pattern                                                                                | Layer                                                         | Implementation                                                                                                                                                                                                               | Status  |
| ------------- | -------------------------------------------------------------------------------------- | ------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------- |
| DB-1, DB-3    | **Retry** (exponential backoff, transient SQL errors only)                             | Infrastructure – `DbContext` registration                     | `EnableRetryOnFailure(...)` in `UseSqlServer` (Program.cs)                                                                                                                                                                   | Done    |
| DB-2          | **Timeout**                                                                            | Infrastructure – `DbContext` registration + connection string | `CommandTimeout(5)` + `Connect Timeout=5`                                                                                                                                                                                    | Done    |
| MQ-2          | **Retry** (registration loop with backoff)                                             | Hosted service                                                | `ChannelQueryResponder.ExecuteAsync`                                                                                                                                                                                         | Done    |
| MQ-3          | **Fallback** (log details, return generic error)                                       | Messaging / responder                                         | `ChannelQueryResponder.HandleAsync`                                                                                                                                                                                          | Done    |
| MQ-1, MQ-4    | **Retry + Circuit breaker + Timeout**                                                  | Messaging adapter – decorator around `IMessageClient`         | `ResilientMessageClient` (Polly v8), registered in `AddMessageClient`. Retry: 3 retries, exponential backoff with jitter. Circuit: opens at 50 % failures, min. 3 calls within 60 s, open for 15 s. Timeout: 5 s per attempt | Done    |
| MQ-1 (gap)    | **Fallback** for publish: log + `events_publish_failed` metric, request still succeeds | Messaging adapter                                             | `ResilientMessageClient.PublishAsync`                                                                                                                                                                                        | Done    |
| GW-1, GW-2    | **Timeout + Circuit breaker**                                                          | Gateway (edge)                                                | Ocelot `QoSOptions` on both channel routes                                                                                                                                                                                   | Planned |
| X-1           | **Health checks** (readiness)                                                          | Host                                                          | DB check via `AddDbContextCheck<ChannelDbContext>()`                                                                                                                                                                         | Planned |

### Why these patterns

- **Retry** only helps for _transient_ faults, so it is always combined with a **timeout** (otherwise retries multiply the wait) and limited to a few attempts with jitter (to avoid hammering a recovering dependency).
- **Circuit breaker** on the broker makes the service _fail fast_ while RabbitMQ is down instead of paying the timeout on every call. It ignores `EasyNetQResponderException`: if a responder answers with an error, the broker itself is healthy.
- **Publish vs. request get different fallbacks.** A failed publish is logged and swallowed (the data is already saved); a failed request is rethrown (the caller needs to know there is no answer).
- **Timeouts must nest:** each inner timeout has to be shorter than the one around it (DB < Polly per‑attempt < EasyNetQ RPC < gateway), otherwise the outer one fires first and the inner policy never gets to act.
- No execution strategy is needed around writes: `ChannelService` only uses single `SaveChangesAsync()` calls, each of which is one transaction that EF can retry as a whole.

### Known remaining risk

MQ-1 is only partly solved: if the broker is down for longer than the retry window, the event is lost (but logged and counted). The proper fix is a **transactional outbox**: write the event to an `Outbox` table in the same DB transaction, and have a background worker publish it. Listed as future work.

---

## Testing / simulation

Setup for all tests: `docker compose up -d sqlserver rabbitmq`, API started locally with `dotnet run --launch-profile http` (http://localhost:5041), dependencies stopped/started with `docker compose stop|start <service>`.

| Measure                       | How we test it                                                                                            | Expected result                                                                                                                                                                                                             | Status                                                                                                                                                             |
| ----------------------------- | --------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Responder registration (MQ-2) | `docker compose stop rabbitmq`, start the API, call `/api/channels`, then `docker compose start rabbitmq` | API keeps running and serves `/api/channels`; log shows "retrying in 2s, 4s, 8s … 30s"; after RabbitMQ starts → "ChannelQueryResponder registered" and `/test-channels/{id}` answers                                        | **Passed** (after fix, see findings)                                                                                                                               |
| Broker circuit breaker (MQ-4) | RabbitMQ stopped, call `/test-channels/{id}` repeatedly                                                   | First call retries with per-attempt timeouts; after 3 failures within 60 s → "Broker circuit OPENED"; next call fails **immediately**; after RabbitMQ is back and 15 s have passed → call succeeds, "Broker circuit closed" | **Passed** (after retuning thresholds, see findings)                                                                                                               |
| DB retry (DB-1)               | `docker compose stop sqlserver` → send a request → `docker compose start sqlserver` within ~10 s          | Request succeeds after retries; log shows retry attempts                                                                                                                                                                    | **Passed** – first attempt failed with error 10054 (SQL Server not ready yet), EF logged "will be retried after 7636ms", then the query ran and curl returned `[]` |
| DB timeout (DB-2)             | `docker compose pause sqlserver` (connections hang instead of being refused)                              | Request fails after ~5 s, not 15–30 s                                                                                                                                                                                       | **Passed** – `Connection Timeout Expired`, `handshake=4989` ms, error -2; curl got an error after ~7–8 s instead of hanging. No retry (see finding 5)              |
| Responder fallback (MQ-3)     | Stop SQL Server, call `/test-channels/{serverId}`                                                         | Requester gets the generic error message; our log has the full SQL exception                                                                                                                                                | Not run yet                                                                                                                                                        |
| Publish fallback (MQ-1)       | RabbitMQ stopped, trigger a publish after a DB write                                                      | Data is saved, API returns success, error logged, `events_publish_failed` increases on `/metrics`                                                                                                                           | Blocked until channel events are published                                                                                                                         |
| Unit tests                    | Fake `IMessageClient` that throws N times, wrapped in `ResilientMessageClient`                            | Assert number of attempts and that the circuit opens                                                                                                                                                                        | Future work                                                                                                                                                        |

`docker pause` vs `docker stop` is the key distinction: _stop_ tests "dependency unavailable" (connection refused – fast), _pause_ tests "dependency hangs" (no response – only a timeout saves you).

### Findings from testing

**1. The first test run found a bug in our own reliability code.**
With RabbitMQ stopped, the API logged `BackgroundService failed` with a `TaskCanceledException` from EasyNetQ, followed by "Application is shutting down": the whole API went down, which is exactly the failure MQ-2 was meant to prevent.
Cause: our catch filter was `when (ex is not OperationCanceledException)`, intended to let a real shutdown through. But EasyNetQ reports _its own timeout_ as `TaskCanceledException`, which inherits from `OperationCanceledException`, so "the broker call timed out" was treated as "the app is stopping".
Fix: filter on _whose token was cancelled_ instead of the exception type: `when (!ct.IsCancellationRequested)`. The same change was made in `ResilientMessageClient` (and `OperationCanceledException` was removed from the Polly predicate, since Polly already stops on caller cancellation by itself).
Verified: re-running the same test with only that one line reverted reproduced the crash; with the fix, the responder retried with backoff and the HTTP API kept returning 200.

**2. EasyNetQ already retries broker connections internally.**
Its `PersistentChannel` logs "invocation will be retried" and keeps trying until its own timeout. Our registration loop is therefore not the primary retry mechanism but a safety net for when EasyNetQ gives up and throws – which, per finding 1, it does.

**3. Circuit breaker thresholds must fit how fast failures arrive.**
The initial settings (open at ≥ 5 failures within 30 s) never opened during testing. Each failed attempt waits for the full 5 s per-attempt timeout, so one request produces 4 failures spread over ~21 s; with one request at a time, older failures leave the 30 s window before the 5th arrives. We changed to **3 failures within 60 s**, after which the circuit opened as expected.
Under real load (many concurrent requests) the original settings would open almost immediately – so the thresholds depend on expected traffic, and slow, timeout-based failures need a longer sampling window than fast ones.

**4. The layering is visible in the log.**
When the third attempt timed out, "Broker circuit OPENED" was logged _before_ "attempt 3 failed, retrying": the circuit breaker sits inside the retry, so it records the failure first. The retry then made one more attempt, which was rejected immediately by the open circuit (`BrokenCircuitException`), and the retry stopped.

**5. Retry and timeout split the work on the database.**
In the stop test, the connection was _refused/reset_ (error 10054) – EF classified it as transient and retried successfully. In the pause test, the connection _hung_ until our 5 s connect timeout cut it off (error -2) – and EF did **not** retry it. That is sensible: a timeout cannot tell "server down" from "server overloaded", and retrying an overloaded server adds load and multiplies the wait (up to 6 × 5 s). So fast failures are retried, and slow failures are cut off quickly.
Remaining gap: the timeout surfaces as an unhandled exception → 500. A global exception handler mapping database timeouts to **503 Service Unavailable** (optionally with `Retry-After`) would tell clients and the gateway that the failure is temporary. Listed as future work.
