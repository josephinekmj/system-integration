# Bizcord-MicroServices
Sanitized archive snapshot, without imported Git history.
Source stash: `b19eaef71ec7fb98f6c80cef56f8745e92a9f811` from https://github.com/Rulz123/Bizcord-MicroServices.
The stash was read, not applied. Original contributor credits and coursework below are retained.
Set `ConnectionStrings__DefaultConnection` using `.env.example`, including a SQL host reachable from the container and your own password.
Two unreviewed PDF attachments are omitted. This historical Docker/health variant is superseded; live SQL and telemetry integration is not certified.

Skole projekt

## Run the API in Docker (#7)

Requires Docker with Docker Compose. Run from the repository root:

```sh
docker compose up --build -d --no-deps channel-management-api
curl -fsS http://localhost:18080/health
```

The API runs at http://localhost:18080 in Production, without Swagger. Set
`BIZCORD_API_PORT` to change the host port. The image uses .NET 10 and runs as a
non-root user. `/health` checks application liveness, not database connectivity.
SQL Server is not included; configure `ConnectionStrings__DefaultConnection`
in the API service environment for database-dependent endpoints. Inside Docker,
`localhost` refers to the API container, not the host or a separate SQL container.

Stop the API with `docker compose stop channel-management-api`.

See [Observability](Dokumentation/Observability.md) for OpenTelemetry, Prometheus, Docker
startup commands, configurable ports, and demonstration steps.
