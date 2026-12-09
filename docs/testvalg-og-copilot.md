# Testvalg og brug af GitHub Copilot

Denne dokumentation beskriver arbejdet med kontrakttests for `MessagePostedEvent`
og verificering af de eksisterende tests. CRUD-funktionaliteten og handler-testen
fandtes allerede før dette arbejde.

## Formål

En microservice kan stadig kompilere, selv om dens beskedformat ikke længere passer
til en anden service. Kontrakttestene skal opdage ændringer i JSON-formatet, som
kan påvirke udvekslingen af `MessagePostedEvent`.

Testene ligger i [MessagePostedContractTests.cs](../tests/UnitTests/MessagePostedContractTests.cs).

## Hvorfor denne løsning?

### Den serializer, som transporten bruger

Testene henter EasyNetQs `ISerializer` gennem den eksisterende registrering
`AddMessageClient`. Det er valgt frem for at teste projektets separate
`JsonMessageSerializer`, fordi `MessageClient` bruger EasyNetQ til publicering.
Dermed testes den serializerkonfiguration, beskederne faktisk sendes med.

### Faste JSON-eksempler og forventninger

Indgående JSON er skrevet med faste feltnavne og værdier. Udgående JSON kontrolleres
mod eksplicitte forventninger i stedet for blot at serialisere og deserialisere den
samme model. En ren roundtrip-test kan overse en ændring, hvis begge retninger
ændrer sig sammen.

Faste GUID'er og UTC-tidspunkter gør eksemplerne reproducerbare. Testene kontrollerer
både værdierne og deres repræsentation som JSON-strenge, herunder UTC-markeringen
`Z` i udgående tidsstempler.

### Valgfrie og ekstra felter

`ProcessedAt` testes som udeladt, `null` og udfyldt. Det sikrer, at indgående
beskeder kan læses både før og efter behandling. Et ekstra ukendt felt testes også,
så en producent kan tilføje oplysninger, uden at denne consumer straks fejler.

Den udgående test kræver præcis de seks forventede feltnavne. Det er et bevidst
strengt valg: også en tilføjelse kræver, at kontrakten og testen vurderes igen.
Det betyder ikke, at alle nye felter nødvendigvis er inkompatible med andre services.

### Eksisterende testprojekt uden ekstern infrastruktur

Kontrakttestene er tilføjet til det eksisterende xUnit-projekt frem for et nyt
projekt eller en ny testplatform. De kræver hverken SQL Server eller en kørende
RabbitMQ-server. Det holder kørslen enkel og adskiller formatkontrol fra netværks-
og databaseproblemer.

De eksisterende CRUD-tests bruger derimod rigtig HTTP mod Docker-API'et og SQL
Server. Her blev den eksisterende Docker-opsætning startet, og migrationerne
kontrolleret, frem for at ændre API-kode eller testenes faste adresse.

## Verificering og begrænsninger

Ved den seneste samlede kørsel i dette arbejde bestod alle 20 testcases:

| Testområde | Bestået | Hvad kontrolleres? |
| --- | ---: | --- |
| Eksisterende CRUD-integrationstests | 14 | HTTP, validering og lagring via API'et |
| Eksisterende handler-test | 1 | Opdatering af beskedtæller og kald til en mock af beskedklienten |
| Nye kontrakttests | 5 | Lokal JSON-serialisering og deserialisering med EasyNetQ |

Kontrakttestene verificerer ikke en uafhængig producents eller consumers
implementering. De kontrollerer heller ikke RabbitMQ-levering, routing,
genlevering eller hele flowet fra indgående besked til publiceret resultat.
Der er ikke tilføjet en fælles kontraktbroker eller consumer-driven contract testing.

Kørselskommandoer og forudsætninger findes i
[README](../README.md#message-contract-tests).
Eksisterende NuGet-sikkerhedsadvarsler om `System.Security.Cryptography.Pkcs`
blev observeret, men pakkeopdatering var ikke en del af denne opgave.

## Hvad blev lavet med Copilot?

GitHub Copilot blev brugt aktivt til følgende i dette arbejde:

- Undersøgelse af eksisterende tests, beskedmodel og EasyNetQ-registrering.
- Valg og implementering af de fem kontrakttestcases, inklusive testkode og assertions.
- Rettelse af en compile-fejl i testen, fordi EasyNetQ returnerer en ejet buffer,
  der skal frigives efter brug, samt håndtering af en nullable-advarsel.
- Kørsel af eksisterende og nye tests og forklaring af de første CRUD-fejl:
  API'et var ikke startet på `localhost:18080`.
- Opstart af Docker-stakken, installation af EF CLI `10.0.12` og kontrol af
  migrationerne. Databasen var allerede opdateret; der blev ikke lavet en ny migration.
- README-dokumentation og oprettelse af pull request mod `Test`.
- Omdøbning af PR-branchen efter en Windows-navnekonflikt mellem `Test` og
  `test/message-posted-contract-tests`. Det nye navn er `contract-tests/message-posted`.
- Udarbejdelse af denne dokumentation om valg, begrænsninger og brug af Copilot.

Copilot har altså ikke kun givet forslag, men også skrevet testkode og udført
kommandoer efter anmodning. De beskrevne begrundelser blev udarbejdet med Copilot;
dokumentationen er ikke en påstand om, at alle valg blev truffet uden AI-hjælp.
Beståede tests dokumenterer de kontrollerede scenarier, ikke at systemet er fejlfrit.