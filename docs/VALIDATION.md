# Verificering — 1. december 2026

| Check | Resultat |
|---|---|
| Alle tests i UnitTests-projektet | 22 bestået, 0 fejlet, 0 sprunget over |
| Saga | Succes, kompensation, genlevering, modstridende svar, workspace-validering og SQLite-persistens dækket |
| GraphQL og saga-autorisation | HTTP-tests med rigtig JWT-validering: anonym 401, gyldig query, member afvist ved admin-endpoint |
| Vault klient | KV v2, token-header, 403, sealed/unavailable og manglende secret: tests bestået med kontrollerede HTTP-svar |
| Gateway-build | Bestået, 0 warnings, 0 errors |
| WorkspaceFiles.Demo-build | Bestået, 0 warnings, 0 errors |
| Live CRUD-testprojekt-build | Bestået, 0 warnings, 0 errors; tests ikke kørt mod stack |
| Compose | YAML, mounts, serviceafhængigheder og Vault-konfiguration valideret med Python; Docker Compose ikke kørt |
| Setupscript og VS Code-workspace | Python-syntaks og workspace-JSON valideret |
| Git diff --check | Bestået |
| GitHub-adgang | Skriveadgang bekræftet ved første commit den 1. december; løsning overføres til Josephine-Dev |
| Moodle-aflevering | Ikke foretaget |

API'et har seks eksisterende CS8618-warnings på kanalmodellens string-felter.
NuGet-advarslerne for System.Security.Cryptography.Pkcs er håndteret med eksplicit
version 10.0.13, den rettede version i Microsofts advisories:
https://github.com/advisories/GHSA-846f-f764-76mx og
https://github.com/advisories/GHSA-2fmv-rv2c-59x7.
Den afsluttende testkørsel har ingen NU1902/NU1903-advarsler.

Docker er ikke installeret i dette miljø. Derfor er Docker-images, virkelig SQL,
Vault-bootstrap/policy/unseal, RabbitMQ-sagaens samlede beskedforløb samt Fluentd-
logopsamling endnu ikke verificeret i kombination. Setupscriptet automatiserer
opsætningen, men er ikke dokumentation for en bestået kørsel. Følg proceduren i
ASSIGNMENT-2.md eller brug prompten i START-HER.md fra VS Code.
