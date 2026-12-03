# Verificering — 3. december 2026

**Grøn GitHub Actions-kørsel:** [47111968664](https://github.com/josephinekmj/system-integration/actions/runs/47111968664)
for kodecommit `0b5c6e17e46e802ed6bf3f0f785c8a5ebe53a501`.

| Kontrol | Resultat |
|---|---|
| Isolerede unit- og HTTP-tests | 25 bestået, 0 fejlet |
| Live CRUD mod SQL og API med JWT | 14 bestået, 0 fejlet |
| Builds af gateway, API og demo | Bestået |
| Docker Compose og EF-migrationer | Stakken startet og migrationer anvendt |
| JWT og gateway | Anonym/ugyldig token afvist, guest afvist, sletning kræver admin |
| GraphQL | Autentificeret forespørgsel returnerer faktisk kanaldata og valgte felter |
| Hele sagaen via RabbitMQ | Varsel, opkald, kanalarkivering, filer og slutnotifikation gennemført |
| Dubletter | Gentaget start accepteres uden nyt forløb |
| Fejl og genstart | Fejltilstand bevaret efter API-genstart; kanaler gendannes ikke |
| Genforsøg | Fortsætter fra manglende trin og afslutter uden undo |
| Vault | Begrænset læseadgang, forbudt skrivning/anden sti, ugyldig token afvist |
| Vault-genstart | API-opstart fejler mens Vault er sealed; secret består efter unseal |
| Fluentd | Den præcise C#-oprettelseslog modtaget med matchende kanal- og workspace-ID |
| Testresultater og containerlogs | Gemt som test-results i GitHub i 7 dage |

Standardvarslet er 60 sekunder. En isoleret test kontrollerer deadline og forhindrer
tidlig afslutning af opkald. Integrationstesten bruger 2 sekunder for hurtigere kørsel.

Sagaen følger labbets Option A: almindelige C#-klasser, Handle-metoder, bool-felter
og ISagaStateRepository. Migrationen tilføjer WorkspaceDeletionSagas uden at
slette den tidligere tabel. EF melder ingen udestående modelændringer.

**Afgrænsning:** Notification, VOIP og Files er demo-modtagere. Transport og
koordinering testes med rigtig RabbitMQ, og kanalarkivering sker i rigtig SQL.
Vi har ikke testet faktiske brugernotifikationer, opkald, filpurge eller beskedhistorik.
Der er fortsat seks eksisterende CS8618-warnings i kanalmodellen.

Denne resultatopdatering ændrer kun dokumentation. Se [CI-OG-VALG.md](CI-OG-VALG.md)
for valg og [W46-W47.md](W46-W47.md) for forløb og beskedkontrakter.
Der er ikke afleveret på Moodle.
