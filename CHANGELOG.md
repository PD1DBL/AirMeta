# Changelog

## 1.7.3
- Fix (RT+): bij een slogan of eigen tekst tijdens een nummer meldde AirMeta dat het nummer voorbij was, waardoor de ontvanger artiest en titel wiste. Het nummer blijft nu als lopend gemeld.

## 1.7.2
- Fix: de MPX-ingang wisselde niet, omdat de 2wcom C04 het standaard commando (MEC 1D) negeert. AirMeta stuurt nu het fabrikantcommando dat ARCOS Config zelf gebruikt (MEC 2D), via de configuratiepoort (standaard 6666, TCP), en controleert de bevestiging van de encoder. Getest op een 2wcom C04: de audio wisselt.

## 1.7.1
- Fix: elke stationswissel haalde de NDW-meldingen opnieuw op, waardoor NDW met '429 Too Many Requests' kon weigeren. De feeds worden nu 55 s hergebruikt.

## 1.7.0
- Stationsprofiel: MPX-ingang (1 of 2) per station, geschakeld via UECP (MEC 1D). De C04 voert dit commando niet uit, zie 1.7.2.

## 1.6.0
- Stationsprofielen: per station een dataset van de encoder met eigen prefix, regel 1 en 2, slogans, eigen tekst en fallback. Kiezen op Overzicht; bij een lopende bridge wordt de dataset via UECP (MEC 1C) geschakeld en de RT opnieuw verstuurd. Dataset schakelen getest op een 2wcom C04.

## 1.5.1
- Fix: na ongeveer 2000 regels in het logboek klonk bij elke nieuwe regel een Windows-geluid, doordat het opruimen van oude regels in het alleen-lezen veld werd geweigerd.

## 1.5.0
- RT+ (ODA 4BD7, groep 11A): artiest en titel worden als aparte velden aangewezen in de RT, via UECP. Aan te zetten op de pagina RadioText. De 3A-aankondiging deelt de buffer met TMC en wordt samen opgebouwd. Getest met een nagebootste encoder en teruggedecodeerd met redsea; daarna door de gebruiker met succes getest op een 2wcom C04.

## 1.4.0
- README bijgewerkt. RadioText, TA en TMC zijn inmiddels door de gebruiker met succes getest op een 2wcom C04.
- TA (Traffic Announcement) vanuit de playout: staat een trefwoord (standaard ANWB, Traffic, Verkeer, Verkeersinfo, Verkeersinformatie) als heel woord in artiest of titel, dan gaat TA aan via UECP (MEC 03), en weer uit bij het volgende item, pauze, Stop, afsluiten of na de maximale duur (180 s). Standaard uitgeschakeld. Getest met een nagebootste encoder.

## 1.3.0
- TMC: echte meldingen uit de open data van NDW (CC0). Haalt het actuele beeld en de veiligheidsmeldingen op en zet ongevallen, files, pechgevallen, voorwerpen en afsluitingen om naar 8A-groepen met de locatiecodes uit de melding (VILD-tabel). Wegfilter en maximum aantal; handmatig als voorbeeld, of bij Start elke minuut. De gebeurteniscode, richting en omvang worden afgeleid en zijn een benadering. Getest met live NDW-data en teruggedecodeerd met redsea; nog niet op een C04 of autoradio.

## 1.2.0
- TMC: testgenerator voor ontvangerontwikkeling. Stelt een 8A-groep samen (gebeurteniscode, locatie, richting, omvang, duur, omleiding) en de 3A-systeemgroepen (LTN, service-ID, bereik, tussenruimte). Alleen één-groepsberichten, geen versleuteling. De groepen zijn terug te decoderen met de open-source decoder redsea; nog niet op een C04 of een autoradio getest.

## 1.1.0
- Nieuw: pagina **TMC**. Stuurt TMC-berichten (RDS-TMC, groep 8A) via UECP (MEC 30) naar een UECP-poort van de encoder, met optioneel de ODA-groepen (MEC 24, bijv. 3A met de TMC-AID). Cyclisch (de buffer wordt vervangen) of eenmalig, met aantal transmissies en urgentievlag, handmatig, bij Start of vanuit een bronbestand van de TMC-dataprovider (wijzigingen worden elke 5 s doorgestuurd). Verzenden staat uit tot je het aanvinkt, en het is niet mogelijk om naar de ASCII-poort van een uitgang te sturen. AirMeta stelt TMC-berichten zelf niet samen. De UECP-frames (framing, CRC, byte-stuffing, MEC 30 en MEC 24) zijn getest tegen de voorbeeldframes uit de UECP-specificatie en uit de handleiding van een andere encoder; het is nog niet op een echte C04 geprobeerd.
- Fix: het wachten op een antwoord van de encoder annuleerde de lees-actie, en dat breekt de TCP-verbinding af. Bij een encoder die niets terugstuurt (zoals Port AS) kostte elke verzending daardoor een nieuwe verbinding. De verbinding blijft nu open zolang de encoder hem niet zelf sluit.

## 1.0.2
- Fix: een `&` in artiest of titel (bijv. "Nice & Slow") verdween in het venster doordat WinForms het als sneltoets las. De uitgezonden RT was al goed; alleen de weergave klopte niet.
- De melding bij een verbroken sessie noemt geen specifiek apparaat (C04) meer.

## 1.0.1
- Fix: een encoder die de verbinding direct na elk commando sluit, werd elke seconde opnieuw verbonden en kreeg dezelfde RT steeds opnieuw (en gaf uiteindelijk een time-out). Nu wordt er in dat geval alleen verbonden als er een nieuwe RT is, en wordt er na een net opgebouwde verbinding niet opnieuw verstuurd.
- Mislukt verzenden wordt met oplopende wachttijd herhaald (3 s tot maximaal 60 s) in plaats van elke 3 s.
- Lange artiestenlijst: de laatste artiesten vallen weg zodat de titel zichtbaar blijft; er blijft geen hangend scheidingsteken aan het eind over.

## 1.0.0
- Eerste publieke versie. Persoonlijke standaardwaarden verwijderd: lege prefix, eindtekst en fallbacktekst en een lege, uitgeschakelde eerste uitgang (geen IP-adres meer in de code). Bestaande instellingen blijven ongewijzigd.
- Workflow bouwt bij een tag `v*` de EXE en zet hem op de GitHub Releases-pagina (maakt de Release aan, of voegt de EXE toe aan een bestaande).
- MIT-licentie toegevoegd.
- README herschreven voor publiek gebruik (installatie, bronnen, uitgangen, beperkingen, Spotify-opmerking).

## 0.9.1
- Twee regels: eigen wisseltijd voor regel 2 ('Regel 2 wisselen (s)', standaard 10 s), los van 'Slogan tonen (s)'.

## 0.9.0
- Nieuwe pagina 'Voorvertoning': speelt een testnummer (of de huidige track) versneld af met de huidige instellingen en toont wat er uitgezonden wordt: nagebootst radiodisplay (2 × 32 tekens), tijdlijn met rotatie, einde van de plaat en pauze, en het commando naar de eerste uitgang. Verstuurt niets.

## 0.8.1
- Twee regels aangepast: regel 1 = volledige artiest - titel (blijft staan), regel 2 wisselt door de slogans; past regel 1 niet binnen 32 tekens dan vervalt de slogan bij dat nummer (geen afkappen). Standaard Regel 1 = `{artist} - {title}`.

## 0.8.0
- Twee regels (2 × 32 tekens): instelbare Regel 1 en Regel 2 met {artist}/{title}; regel 1 wordt aangevuld tot 32 tekens. Slogans, eigen tekst en fallback kunnen 'regel1 | regel2' gebruiken; in slogans werken {artist} en {title}, zodat alleen regel 2 kan wisselen.

## 0.7.2
- Uitgang-dialoog en Credits passen zich aan inhoud en Windows-schaling aan (OK/Annuleren en 'Protocol bevestigd' waren afgekapt).
- Uitgangenlijst zonder selectievakjes (die konden ongewild wisselen); in plaats daarvan kolom 'Actief' en een Aan/uit-knop.
- Zijbalk als tabel: breedte volgt het logo, Credits blijft onderaan zichtbaar.

## 0.7.1
- Venster past zich aan het werkgebied van het scherm aan (na DPI-schaling nooit groter dan 92%).
- Compacter overzicht (twee kaarten naast elkaar, logboek houdt ruimte), kleiner logo en smallere zijbalk.

## 0.7.0
- Nieuwe, rustigere interface: zijbalk (Overzicht, Bron, Uitgangen, RadioText, Systeem), kaarten, één Start/Stop-knop met statusindicatie.
- Overzicht toont alleen wat nu speelt, wat verzonden wordt, de uitgangen en het logboek.
- Instellingen worden automatisch opgeslagen (geen opslaan-knop meer); DPI-schaling via AutoScaleMode.Dpi.

## 0.6.0
- Hernoemd naar **AirMeta** (`AirMeta.exe`, data in `%LOCALAPPDATA%\AirMeta`; instellingen uit `DBL-Meta`/`GURU852` worden overgenomen, oude autostart-sleutel wordt opgeruimd).
- Credits-knop (PD1DBL).

## 0.5.1
- Header met automatische layout (logo niet meer afgekapt bij Windows-schaling); kolommen van de uitgangenlijst schalen mee met de breedte.

## 0.5.0
- Achtergrondmodus: systeemvak-icoon, starten met Windows (verborgen), verborgen starten, automatisch starten, sluiten naar systeemvak; geen pop-ups of meldingen.
- Simulatiemodus, LIVE-knop en testknoppen verwijderd: de bridge verzendt zodra hij draait. Enige blokkade is 'Protocol bevestigd' per uitgang.

## 0.4.0
- Hernoemd naar **DBL-Meta Bridge** (`DBL-Meta_Bridge.exe`, data in `%LOCALAPPDATA%\DBL-Meta`; oude GURU852-instellingen worden overgenomen).
- Multifunctioneel: bronnen Spotify, bestand, HTTP en netwerk (TCP/UDP); meerdere uitgangen (TCP of UDP) met eigen commando-template, protocolbevestiging en wis-commando.
- Instellingen van versie ≤0.3 (één C04) worden automatisch omgezet naar een uitgangsprofiel.
- Selftest uitgebreid.

## 0.3.0
- Einde van de plaat: X seconden voor het einde terug naar een instelbare eigen tekst (0 = uit); optioneel nieuwe track pas na Y seconden tonen.
- Na het verwachte einde van een track wordt sneller gepolld zodat de wissel snel gezien wordt.

## 0.2.0
- Rotatie: wissel tijdens afspelen tussen track-RT en instelbare slogans (1 per regel), met instelbare duur per track (min. 5 s) en per slogan.
- Nieuwe track toont direct de track-RT; verzenden gebeurt nu in een eigen 0,5 s-tick (niet meer gebonden aan het Spotify poll-interval).
- Selftest uitgebreid met rotatie, trackwissel en pauze-fallback.

## 0.1.0
- Eerste versie: Spotify OAuth (Authorization Code + PKCE), poll + trackwissel-detectie, RT-compositie (ASCII-fold, 64 tekens, CR/LF-veilig),
  TCP-client naar C04 Port AS met auto-reconnect, simulatiemodus, LIVE-gate, donker WinForms-dashboard, logboek.
- Protocol-commando's zijn configureerbaar en NIET geverifieerd; LIVE vereist expliciete bevestiging van het protocol.
