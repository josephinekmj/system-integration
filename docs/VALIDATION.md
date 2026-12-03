# Verificeringsstatus — 3. december 2026

Den nye saga følger labbets Option A med Handle-metoder, almindelige beskedklasser,
bool-felter og ISagaStateRepository. Den erstatter det tidligere to-trins forløb.

Lokalt er alle 25 tests bestået. De dækker blandt andet kommandoernes rækkefølge,
fejl i hvert trin, genforsøg uden undo, duplikerede/forsinkede beskeder, 60-sekunders
varslet, workspace-validering og SQLite-persistens efter databasegenåbning.
Demo-projektet bygger. Der er seks eksisterende CS8618-warnings i kanalmodellen.
EF-migrationen tilføjer kun WorkspaceDeletionSagas; gamle tabeller slettes ikke.

Den tidligere GitHub-kørsel bestod 23 isolerede tests, 14 SQL CRUD-tests, sagaens
første version samt Vault-opstart. Den fejlede på en for streng sammenligning af
Vault-responsens metadata efter genstart. Testen sammenligner nu selve secret-data,
fordi request-id ændres ved hver forespørgsel.

Den nye commits samlede Docker-resultat skal aflæses i GitHub Actions. En ny grøn
kørsel kræves som dokumentation for det ændrede fem-trins forløb. Testmodtagerne
for Notification, VOIP og Files er demoer; rigtige opkald og filer er ikke omfattet.

Der er ikke afleveret på Moodle.
