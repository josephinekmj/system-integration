# System Integration — Josephine

Bizcord Channel Management, uge 43–47, med gateway, fejlhåndtering, Vault,
workspace-sletning uden undo, GraphQL og Fluentd.

Grundlaget er Alfies arbejde på
[Rulz123/Bizcord-MicroServices](https://github.com/Rulz123/Bizcord-MicroServices),
commit `64296eac74dead876c9e387c44348288be411f93`.
Gatewayen er tilpasset fra [patrickstolc/api-gateway](https://github.com/patrickstolc/api-gateway).
Git-historikken er bevaret i VS Code-pakken. Der er ikke afleveret på Moodle.

## Arbejd og test fra browseren

Push til Josephine-Dev starter GitHub Actions, der bygger og tester hele Compose-stakken.
Du behøver ikke starte VS Code eller Docker lokalt.
Læs [den korte gennemgang af løsningen og valgene](docs/CI-OG-VALG.md).
Se [kørsler og testresultater](https://github.com/josephinekmj/system-integration/actions).

## Lokal start (valgfri)

Krav: Docker med Compose, Python 3 og .NET 10 SDK. Fra projektroden:

```sh
python3 scripts/setup-local.py
```

Scriptet genererer lokale adgangskoder, starter og unsealer Vault, opretter en
begrænset app-token, bygger og starter stakken samt anvender EF-migrationerne.
App-token udløber efter en time: kør scriptet igen for at forny den.
Initialiseringsmateriale gemmes privat i `.local/`; slet ikke Vault-volumen.

| Komponent | Adresse |
|---|---|
| Gateway og classroom-faucet | http://localhost:8080/swagger |
| Channel Management health | http://localhost:18080/health |
| GraphQL | http://localhost:18080/graphql |
| Vault | http://localhost:8200 |
| RabbitMQ UI | http://localhost:15672 |
| Jaeger | http://localhost:16687 |
| Prometheus | http://localhost:19090 |

`/health` er liveness, ikke en kontrol af SQL og broker.
Faucet tillader selvvalgte claims og er kun til lokal undervisning.
Alle publicerede porte er bundet til loopback.

## Dokumentation og test

- [Sidecar: kode, flow, valg og test](docs/SIDECAR-LOGGING.md)

- [Krav uge 43–47, demonstration og afgrænsning](docs/ASSIGNMENT-2.md)
- [Aktuelle verificeringsresultater](docs/VALIDATION.md)
- [Workspace-sletning uden undo, GraphQL og Fluentd](docs/W46-W47.md)
- [East/west-sikkerhed og Vault](docs/SecurityW45.md)
- [Fejlpunkter og reliability](docs/FailurePointsW44.md)
- [CRUD og datamodel](docs/channel-crud.md)
- [VS Code og prompt til test/push](START-HER.md)

```sh
dotnet test tests/UnitTests/UnitTests.csproj
dotnet build apps/api-gateway/src/api-gateway.csproj
dotnet build tests/WorkspaceFiles.Demo/WorkspaceFiles.Demo.csproj
```

Live CRUD-tests i `tests/ChannelManagement.Api.IntegrationTests` kræver den
kørende stack og et gyldigt JWT i `BIZCORD_TEST_TOKEN`.

Koden offentliggøres på `Josephine-Dev` i `josephinekmj/system-integration`.
Afleveringsstatus og testbegrænsninger er beskrevet i docs/ASSIGNMENT-2.md.
