# Aflevering 2 — uge 43–47

| Uge | Løsning | Dokumentation |
|---|---|---|
| 43 | Ocelot, JWT, scopes, rollekrav og routing | apps/api-gateway |
| 44 | Fejlpunkter, timeout, retry og circuit breaker | FailurePointsW44.md |
| 45 | JWT i servicen, broker-login og Vault KV v2 | SecurityW45.md |
| 46 | Vedvarende saga med eksisterende MessageClient | W46-W47.md |
| 47 | Fluentd og HotChocolate med eksisterende service-lag | W46-W47.md |

Gruppen har valgt workspace-sletning uden undo. En fejl gendanner ikke kanaler:
sagaen gemmer IsFailed og ErrorMessage, og administrator kan genforsøge. Dette er forward
recovery. Sletningens begrænsninger og fravalg af kompensation er beskrevet i
W46-W47.md i overensstemmelse med labbets spørgsmål om hvert trin.

## Kørsel uden lokale værktøjer

Push til Josephine-Dev starter GitHub Actions. Se CI-OG-VALG.md for en
overskuelig forklaring af forløbet, arkitekturvalgene og hvad testene beviser.
docs/VALIDATION.md angiver seneste faktisk verificerede resultat.

Lokal start er fortsat mulig med python3 scripts/setup-local.py.
Teststakken bruger egne genererede credentials; ingen produktionssecrets.

Dette er Channel Managements del og testmodtagere for Notification, VOIP og File Sharing, ikke hele
Bizcords workspace-sletning. Medlemsvarsling, VOIP og beskedhistorik ejes af
andre services og er ikke implementeret her. Rigtige filer purges ikke af demoen.

Der er ikke afleveret på Moodle.
