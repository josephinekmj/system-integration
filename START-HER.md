# Åbn i VS Code

Åbn `system-integration.code-workspace`. Pakken indeholder Git-historik og er
forberedt på `Josephine-Dev` med dit nye repository som origin:
`https://github.com/josephinekmj/system-integration.git`.

GitHub-skriveadgang blev aktiveret den 1. december 2026.
Tjek altid remote-grenen før du laver nye ændringer.
Der er ikke afleveret på Moodle.

## Prompt til Codex i VS Code

```text
Arbejd i dette projekt. Læs README.md, docs/ASSIGNMENT-2.md og docs/VALIDATION.md.
Målet er at køre og verificere System Integration uge 43–47 og pushe den
færdige kode til min gren Josephine-Dev på
https://github.com/josephinekmj/system-integration.

Kontrollér først git status, gren og origin. Bevar eksisterende kode og historik.
Kør dotnet test tests/UnitTests/UnitTests.csproj og byg gateway og WorkspaceFiles.Demo.
Kør python3 scripts/setup-local.py. Verificér derefter gatewayens routing og JWT,
Vaults scoped adgang og sealed/unsealed persistens, GraphQL med og uden token,
samt sagaens succes og kompensation via den virkelige RabbitMQ-forbindelse.
Følg demoen i docs/W46-W47.md; brug separate workspaces og kun én demo-consumer.
Kontrollér at Fluentd modtager API-logs. Ret eventuelle fejl enkelt og genkør berørte checks.
Log eller commit aldrig .env, .local, tokens, passwords eller unseal keys.
Opdatér docs/VALIDATION.md med de faktiske resultater.

Når checks består: commit ændringer, fetch origin og push uden force til
Josephine-Dev. Hvis grenen allerede findes, integrér dens ændringer sikkert.
Brug min eksisterende GitHub-loginforbindelse. Stop kun hvis login kræver mig
eller noget risikerer at overskrive andres arbejde. Bekræft remote-SHA efter push.
Merge ikke til main, og aflever ikke på Moodle.
```
