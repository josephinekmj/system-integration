# Uge 47 — sidecar til logs

## Hvad har vi lavet?

API'et skriver logs med C# ILogger. Docker sender containerens stdout til en
separat Fluentd-container. Fluentd skriver de modtagne logs til sin egen konsol.

Logændringen er lavet på ChannelService fra gruppens Rulz123/Bizcord-MicroServices,
main ved 4654995, og overført til Josephines eget system-integration-repository.
Den eksisterende validering og saga i eget repo er beholdt.

| Fil | Ansvar |
|---|---|
| Program.cs | AddSimpleConsole sikrer én logbesked pr. linje til stdout |
| Services/ChannelService.cs | Logger efter vellykket oprettelse, ændring og sletning |
| docker-compose.yml | Starter Fluentd og sender API-logs med fluentd-driveren |
| fluentd/fluent.conf | Modtager logs med tag bizcord.channel og skriver dem til stdout |
| scripts/ci-integration.py | Finder oprettelsesloggen med præcis de IDs, testen brugte |

## Flow

1. Controlleren kalder ChannelService.
2. ChannelService gemmer ændringen i SQL.
3. Efter SaveChangesAsync skriver ILogger en log med kanal- og workspace-ID.
4. Console-provider skriver beskeden til API-containerens stdout.
5. Docker logging-driveren sender beskeden til Fluentd på port 24224.
6. Fluentd modtager den og viser den i sin egen konsol.

Eksempel på logindhold:

```text
Kanal <ChannelId> oprettet i workspace <WorkspaceId>
```

ILogger bruger navngivne felter. Vi logger IDs og handlingen frem for indhold,
adgangskoder og tokens. En success-log skrives først, når databasen har gemt.

## Hvorfor denne løsning?

- ILogger findes allerede i ASP.NET Core; ingen ekstra C#-logpakke er nødvendig.
- Fluentd er et færdigt program i sin egen container, ikke en klasse vi skal skrive.
- Logopsamling ligger uden for forretningslogikken. API'et ved ikke, hvor Fluentd sender logs videre.
- Vi bruger Docker logging-driveren frem for labbets eksempel med tail på værtsfiler.
  Begge opsamler containeroutput. Driveren undgår adgang til hele værtens Docker-logmappe.
- Fluentds egne logs bruger json-file, så de ikke bliver sendt tilbage til Fluentd i en løkke.
- Vi viser logs i Fluentds konsol som krævet; central lagring er opgavens valgfrie udvidelse.

Dette er en støttecontainer i Compose. I en Kubernetes-løsning kunne en sidecar
placeres i samme Pod som API'et; her følger vi labbets Compose-opsætning.

## Test uden lokal Docker

Push til Josephine-Dev starter Verify coursework i GitHub Actions. Testen opretter
en kanal gennem gatewayen og kontrollerer SQL/API-resultatet. Derefter læser den
Fluentds logs og leder efter oprettelsesbeskeden med netop den nye kanals ID og
workspace-ID. Tilfældige startup-logs er derfor ikke nok til at bestå testen.

Den øvrige workflow tester fortsat saga, JWT, GraphQL og Vault. Logs og TRX-resultater
kan hentes som test-results fra GitHub-kørslen. Se VALIDATION.md for bekræftede resultater.

Lokal demonstration, hvis man ønsker det:

```sh
python3 scripts/setup-local.py
docker compose logs -f fluentd
```

Opret en kanal med et gyldigt JWT. Oprettelsesbeskeden skal nu vises hos Fluentd.
Logs er til fejlsøgning og demonstration; de er ikke en database eller en garanti
for revisionssikker lagring.

## Bekræftet resultat

GitHub-kørsel [47111968664](https://github.com/josephinekmj/system-integration/actions/runs/47111968664)
for commit 0b5c6e1 er grøn: 25 isolerede tests, 14 SQL/API-tests
og den præcise Fluentd-logkontrol består. Testresultater og logs er gemt i kørslens artifacts.
