# Verificeringsstatus

Den tidligere commit a67560e havde en grøn GitHub Actions-kørsel med de
oprindelige 22 isolerede tests og builds. Den kørsel omfattede ikke Docker-
integrationstest og beviser ikke ændringerne i sletteforløbet.

Det nye workflow kører både de opdaterede tests og den rigtige Compose-stack.
Resultatet skal aflæses på den konkrete commit i GitHub Actions; se CI-OG-VALG.md.

Kontrollerne omfatter JWT, gateway, SQL CRUD, GraphQL, saga med RabbitMQ,
fejl uden undo, tilstand efter API-genstart, fremadrettet genforsøg, Vaults
policy/sealed/unseal samt Fluentd-logopsamling. File Sharing er en protokol-demo.

Der er ikke afleveret på Moodle.
