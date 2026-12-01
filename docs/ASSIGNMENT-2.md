# Obligatorisk aflevering 2 — uge 43–47

## Krav og løsning

| Uge | Løsning | Hvor |
|---|---|---|
| 43 | Ocelot gateway, JWT, scope og member-rolle, ruter til Channel Management | `apps/api-gateway`; `docker-compose.yml` |
| 44 | Fejlpunkter, timeout, retry og circuit breaker | `docs/FailurePointsW44.md`; `Messaging/ResilientMessageClient.cs` |
| 45 | JWT i selve servicen, broker-login og Vault KV v2 ved opstart | `docs/SecurityW45.md`; `Configuration/VaultSecrets.cs`; `vault/` |
| 46 | Vedvarende arkiveringssaga med eksisterende MessageClient, kontrakter og kompensation | `docs/W46-W47.md`; `Sagas/`; `packages/Shared.Contracts` |
| 47 | Fluentd indsamler containerens stdout; HotChocolate bruger eksisterende ChannelService | `fluentd/fluent.conf`; `GraphQL/ChannelQuery.cs` |

## Kør og demonstrér

1. Kør `python3 scripts/setup-local.py` fra projektroden.
2. Gateway: `http://localhost:8080/swagger`. Dens classroom-faucet opretter en
   JWT med `role=member` og relevante scopes (`channel.read`, `channel.write`).
   Se gatewayens `CreateTokenOptions` i `JwtTokenService.cs` for request-format.
   En `admin`-token anvendes direkte mod saga-endpointet; gatewayens kanalruter
   accepterer kun `member`.
3. Send en autentificeret GraphQL POST til `http://localhost:18080/graphql`:
   `{"query":"{ channels { id title } }"}`. Uden token forventes 401.
4. Følg happy path og kompensation i `docs/W46-W47.md`. File Sharing-delen er
   en eksplicit demo-consumer, ikke en implementeret produktionsservice.
   Dens brokerforbindelse skal have samme lokalt genererede bruger og password.
5. Se `docker compose logs -f fluentd` efter at have sendt API-kald.
6. Vault-politik: setupscriptet kontrollerer læsning af appens sti og 403 ved
   læsning af anden sti samt skrivning med apptoken.
7. Genstart Vault med `docker compose restart vault`. Den bliver sealed;
   en ny API-opstart med `docker compose restart channel-management-api`
   skal fejle. Kør setupscriptet igen for at unseale med de oprindelige nøgler,
   forny apptoken og starte API igen. Dette viser persistens uden ny initialisering.

Ved ugyldig/udløbet token returnerer Vault 403. API læser secrets ved opstart:
en allerede kørende API mister derfor ikke sin indlæste connection string når
Vault genstartes. Hemmeligheder og deres værdier må ikke indsættes i besvarelsen.

## Automatiske checks

```sh
dotnet test tests/UnitTests/UnitTests.csproj
dotnet build apps/api-gateway/src/api-gateway.csproj
dotnet build tests/WorkspaceFiles.Demo/WorkspaceFiles.Demo.csproj
docker compose config --quiet
```

De separate HTTP CRUD-tests kræver en kørende, migreret API og et gyldigt JWT;
sæt `BIZCORD_TEST_TOKEN` før kørsel. De er opdateret til at sende token, men
er ikke kørt mod en levende stack her.

## Afgrænsning og status

Sagaen gennemfører et afgrænset workflow: arkivér kanaler, bed File Sharing
forberede sletning, afslut ved succes eller gendan kanaler ved afvisning.
Den bruger ikke et saga-framework. Den implementerer ikke hele workspace-
sletningsscenariet med VOIP, 60-sekunders varsel og permanent filpurge.
Dubletter identificeres med SagaId; modtagere skal behandle dem idempotent.
Der er endnu ingen automatisk slutdato ved manglende svar: en pending saga
prøver igen og kræver en senere driftsbeslutning, hvis modtageren aldrig svarer.

Den samlede Docker-stack, Vault-unseal og de reelle RabbitMQ-happy/failure-flows
kan ikke køres i dette miljø, hvor Docker ikke er installeret. De skal verificeres
med ovenstående procedure; dette er ikke markeret som bestået.
Aktuelle build- og testresultater står i `docs/VALIDATION.md`.

GitHub-skriveadgang til `josephinekmj/system-integration` er aktiveret.
Koden overføres til `Josephine-Dev`; ingen Moodle-aflevering er foretaget.
