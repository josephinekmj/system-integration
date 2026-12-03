# CI og faglige valg — System Integration

## Hvad er lavet?

Vi har tilføjet ét GitHub Actions-job, som bygger og tester løsningen på en
midlertidig Ubuntu-maskine. Du kan arbejde gennem ChatGPT/Codex og GitHub uden
at åbne VS Code eller Docker lokalt.

Ved push på arbejdsgrenen eller en pull request kører jobfilen
.github/workflows/verify.yml:

1. Kør unit-tests og isolerede HTTP-tests.
2. Byg gateway og Testmodtagere for Notification, VOIP og Files.
3. Generér midlertidige adgangskoder og start SQL Server, RabbitMQ, Vault,
   Channel Management, gateway, Fluentd, Jaeger og Prometheus med Compose.
4. Initialisér og unseal Vault, opret en begrænset app-token og anvend EF-migrationer.
5. Test CRUD med JWT, gatewayens routing, GraphQL, hele sagaens succes og fejl/genforsøg.
6. Test at sagatilstanden overlever API-genstart.
7. Test Vaults adgangsregler, sealed tilstand og bevaret secret efter genstart.
8. Kontrollér at Fluentd har modtaget API-logs.
9. Gem testresultater og logs i syv dage, og fjern testcontainere og testvolumener.

Sletteforløbet tester ikke gendannelse. Det følger gruppens regel: workspace-
sletning kan ikke fortrydes. Fejl behandles med fremadrettet genforsøg.

## Valg og begrundelser

| Valg | Hvorfor | Alternativ og fravalg |
|---|---|---|
| GitHub Actions | Vi har allerede GitHub; tests kan køre uden lokal opsætning | En ekstra cloudserver eller Docker-plugin kræver endnu en opsætning |
| Ét job | Let at læse, og hele stakken deler samme midlertidige maskine | Flere parallelle jobs er ikke nødvendige for projektets størrelse |
| Samme Compose og setupscript som lokalt | Mindre dobbelt konfiguration og lettere fejlsøgning | En separat CI-stack kan udvikle sig forskelligt fra den lokale |
| Python-standardbibliotek til integrationstest | Kan kalde HTTP, styre demo-processen og kontrollere resultater uden flere pakker | Endnu et testframework giver ikke en tydelig fordel til disse få systemforløb |
| Rigtig SQL og RabbitMQ | Kontrollerer integrationer som InMemory og mocks ikke kan bevise | Mocks beholdes til hurtige, isolerede tests |
| Testmodtagere for Notification, VOIP og Files | Gør vores services kontrakt testbar uden at udvikle hele en anden gruppes domæne | Vi hævder ikke, at rigtige filer eller alle Bizcord-services er testet |
| Orchestration og SQL-sagatilstand | Flowet er samlet og fortsætter efter genstart | Choreography fordeler overblikket; et saga-framework skjuler det, labbet beder os implementere |
| Ingen undo efter accepteret sletning | Gruppens forretningsregel; slettede filer kan ikke loves genskabt | Automatisk restore ville give et misvisende resultat |
| Vault med læsepolicy | API får adgang til én secret og kan ikke skrive andre | Root-token gives ikke til API |
| Midlertidige testcredentials | CI kræver ingen produktionsadgangskoder | Faste credentials i Git er unødvendige |
| Ingen automatisk deploy | Her skal vi bevise at koden virker, ikke drive et produktionsmiljø | Kubernetes, permanent hosting og releasepipeline er uden for behovet |

Vi holder forretningslogik i services/saga, HTTP og GraphQL som indgange og
beskedtransport i MessageClient. Vi indfører ikke generiske abstraktioner alene
for at følge et mønster. DbContext er tilstrækkelig som lokal dataadgang her.

## Hvad kan vi sige til gennemgang?

“Vi har automatiseret det, vi ellers skulle starte på vores egne maskiner.
GitHub starter en frisk teststack for hver kørsel. Først tester vi små dele
isoleret og derefter forbindelserne med SQL, RabbitMQ og HTTP.

Vores saga er en koordinator for workspace-sletning. Den gemmer, hvor langt vi
er nået. Når en service fejler, gendanner vi ikke et slettet workspace. Vi gemmer
fejlen og fortsætter senere. Det er eventual consistency og forward recovery,
ikke en fælles transaktion eller automatisk rollback.”

## Hvad beviser en grøn kørsel?

Den beviser de konkrete tests for den pågældende commit. Den beviser ikke, at
alle forretningsregler, alle samtidighedssituationer eller hele Bizcord virker.
Notification, VOIP og File Sharing er demo-modtagere; arkivering i Channel Management er reel SQL-kode.
Timeout uden svar genforsøges; der er endnu ikke en automatisk eskalationsfrist.

Appens signing key er delt med undervisningsgatewayen, der har en åben faucet
til testtokens. HTTP, SQL-brugeren sa og root/unseal-materiale på samme testmaskine
er bevidste undervisningsbegrænsninger, ikke en produktionssikkerhedsmodel.

## Se resultatet i browseren

Åbn repositoryets Actions-fane og vælg den nyeste Verify coursework-kørsel.
En rød kørsel har fejlede trin og logs. En grøn kørsel har beståede checks og
test-results som download. Logs og TRX-resultater er bevis; “workflow skrevet”
er ikke det samme som “workflow bestået”.

Workflowet understøtter også workflow_dispatch. GitHubs manuelle Run workflow-
knap kræver normalt, at workflowfilen findes på default-grenen. Automatisk push-
test virker på Josephine-Dev uden at merge projektet til main.

Moodle-aflevering og merge til main udføres ikke af dette job.


## Tilpasset direkte til labeksemplet

Vi anvender almindelige C#-klasser med get/set, en Handle-metode pr. besked,
WorkspaceDeletionState med bool-felter og ISagaStateRepository med EF Core.
Der er ikke lavet et generisk saga-framework. Workerens lille fælles subscribe-
metode sparer gentagen DI-scope-kode; forretningsforløbet står som almindelige
Handle-metoder og if-statements i orchestratoren.

Den ekstra worker gemmer ikke forretningsregler andre steder: den beder blot
orchestratoren genudsende næste kommando for ventende sagaer. Dette lukker det
almindelige nedbrud mellem database-save og publish uden en ny outbox-tabel.
Det er en undervisningsløsning med ét aktivt flow pr. workspace, ikke en generel
workflow-platform. Arbejdsområdespecifik autorisation og stærkere beskyttelse af
samtidige create/delete-kald er kendte afgrænsninger.
