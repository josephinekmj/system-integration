# ChannelManagement – East/West security

Scope: how ChannelManagement authenticates and authorizes traffic, both from clients via the API gateway (north/south) and from inside the system (east/west).

## Starting point

| Gap | Risk |
|---|---|
| The service had no authentication of its own | Anyone who could reach the service port (18080 / 5041) bypassed the gateway entirely and got full CRUD access without a token. |
| `X-UserId` trusted from the request | The gateway strips and re-adds this header from the validated token, but a direct call could set it to any value. |
| RabbitMQ used the default `guest/guest` account | Anything able to reach the broker could read our queues or send requests pretending to be another service. |
| `/test-channels` debug endpoint | Unauthenticated request/reply access through the broker. |

The principle behind the changes: **being inside the network is not proof of anything** (zero trust). Each component checks for itself instead of relying on the component in front of it.

---

## 1. Authentication mechanism – JWT

**Choice:** JWT bearer tokens, the same tokens the API gateway already validates.

- Tokens are issued by the gateway (`POST /faucet` in the exercise setup) and signed with **HMAC-SHA256** using a shared key (`AuthenticationProviderKey`).
- ChannelManagement validates them itself with `AddAuthentication().AddJwtBearer(...)` in `Program.cs`, using **exactly the same `TokenValidationParameters` as the gateway**: signature and lifetime are validated, issuer and audience are not (the gateway's tokens contain neither), `ClockSkew = 0`, `MapInboundClaims = false` so `sub` and `role` keep their names.
- The settings are deliberately identical: if gateway and service disagreed about what a valid token is, a request could pass one and fail the other.
- The service only **validates** tokens; it never issues them, so it needs no token-creation code.

**Why JWT over API keys:** the gateway already uses JWT, the token carries the caller's identity (`sub`) and role, and it expires after one hour. A static API key would carry no identity and never expire.

## 2. Authorization mechanism

| Layer | Checks | Implementation |
|---|---|---|
| API gateway | Valid token **and** `role: member` | `AuthenticationOptions` + `RouteClaimsRequirement` on the `/channels` routes |
| ChannelManagement | Valid token, any role | `[Authorize]` on `ChannelManagementController` |

**Decision: the service requires a valid token but does not repeat the role check.** The service's job is to reject unauthenticated and forged requests; role rules live in one place (the gateway). Consequence, accepted deliberately: a `guest` token is rejected by the gateway (403) but accepted on a direct call to the service (200). Repeating the role check in the service (`[Authorize(Roles = "member")]`) would close this, at the cost of keeping role rules in sync in two places.

## 3. Internal endpoints

**Decision: no separate `/internal/...` HTTP endpoints.**
ChannelManagement's service-to-service communication goes through RabbitMQ (`ChannelQueryResponder` answers `ChannelsAndCategoriesRequest` via request/reply), not HTTP. Adding internal HTTP routes that nothing calls would add attack surface without a use. If another service needs HTTP access later, the planned approach is a gateway route with `RouteClaimsRequirement: { "role": "internal-service" }` plus `[Authorize(Roles = "internal-service")]` on the endpoint.

East/west security for our actual internal traffic therefore means **securing the broker** (section 4).

The temporary `/test-channels` endpoint was removed.

## 4. RabbitMQ credentials

- The default `guest/guest` account was replaced by a dedicated user, `channelmanagement`, created via `RABBITMQ_DEFAULT_USER` / `RABBITMQ_DEFAULT_PASS` in `docker-compose.yml`.
- The password is never committed:
  - **Docker:** read from a local `.env` file (git-ignored) via `${RABBITMQ_USER}` / `${RABBITMQ_PASSWORD}`.
  - **Local `dotnet run`:** stored in user-secrets (`ConnectionStrings:RabbitMq`), which override `appsettings.Development.json`.
- Note: RabbitMQ only creates the default user on first start with empty data. Because the image keeps its data in an anonymous volume, the container must be recreated with `docker compose up -d --force-recreate -V rabbitmq` after changing the credentials.

## 5. Where the secrets live

| Secret | Docker | Local `dotnet run` | Committed? |
|---|---|---|---|
| `AuthenticationProviderKey` | `.env` → `AUTHENTICATION_PROVIDER_KEY` | user-secrets | No |
| RabbitMQ user/password | `.env` | user-secrets | No |
| SQL Server `sa` password | local `.env` for SQL container; Vault for API | runtime configuration | No – generated locally; API reads connection from Vault |

The service fails at startup with a clear message if `AuthenticationProviderKey` is missing, rather than rejecting every request with 401 later.

Setup for a new team member: copy `.env.example` to `.env` and fill in values, and run `dotnet user-secrets set` for the two keys above in `ChannelManagement.Api`.

---

## Testing

Tokens from the gateway faucet; requests sent **directly to the service** (`http://localhost:5041`), bypassing the gateway.

| Request | Expected | Result |
|---|---|---|
| No token | 401 | **401** `WWW-Authenticate: Bearer` |
| Invalid token (`Bearer garbage`) | 401 | **401** `error="invalid_token"` |
| Valid token, `role: member` | 200 | **200** |
| Valid token, `role: guest` | 200 (service checks validity, not role) | **200** |

Before the change, the same direct call without a token returned 200. The `member` result also proves the shared key is configured correctly: the service accepts a token signed by the gateway.

Gateway tests (from the previous week, through `http://localhost:8080`): no token 401, invalid token 401, member 200, guest 403.

RabbitMQ:

| Test | Result |
|---|---|
| Management UI login with `guest/guest` | Rejected – user no longer exists |
| `rabbitmqctl list_users` | Only `channelmanagement` |
| API started without credentials (falls back to `host=localhost` → `guest`) | Connection refused by broker |
| API started with the new credentials | "ChannelQueryResponder registered" |

---

## Known limitations / future work

- **One shared key for everything.** User tokens and service tokens are signed the same way; only the `role` claim separates them. Anyone holding the key can mint any token. Asymmetric signing (the gateway signs with a private key, services validate with the public key) would mean services cannot issue tokens.
- **No issuer or audience in the tokens.** A token issued for one purpose is accepted anywhere. Adding `aud` (e.g. `internal-api`) would stop a user token from being reused against internal routes.
- **The faucet issues tokens with any claims**, including `role: internal-service`. Acceptable for the exercise; a real system needs an identity provider that decides which claims a caller gets.
- **`/metrics` is unauthenticated.** It exposes traffic and error data. Planned: serve it on a separate port that is not published by compose, reachable only by Prometheus inside the Docker network.
- **RabbitMQ user is administrator** and has full permissions on the default vhost. Least privilege would be a user without the administrator tag, limited to the exchanges and queues the service uses.
- **No TLS** between gateway, service and broker (local development setup).
- Runtime bootstrap credentials remain in ignored `.env`; keep this local development material private. Source files contain no configured SQL password or gateway signing key.


## Completed Vault integration (Josephine)

`Configuration/VaultSecrets.cs` reads KV v2 `secret/data/channelmanagement` at startup
when `Vault:Enabled=true`. It supplies the retrieved `DefaultConnection` to EF Core.
Denied access, a sealed Vault and missing values stop startup; there is no fallback
when Vault is enabled. No secret value is logged. Compose enables Vault by default.
The bootstrap token has read permission on exactly this one path and expires after
one hour. Root tokens and unseal material are used only by the local setup script,
which stores them with mode 0600 under ignored `.local/` (directory 0700).

Run `python3 scripts/setup-local.py`; see [assignment status](ASSIGNMENT-2.md).
Earlier test results above are inherited observations, not new verification of this
combined stack. SQL is still accessed as `sa` for this classroom setup; a production
system needs a dedicated database principal. HTTP, shared signing keys and the
Development-only gateway faucet are local exercise limitations.
