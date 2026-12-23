# AirMeta

Stuurt wat er nu speelt als **RadioText** naar je RDS-encoder, stuurt **RT+** mee, schakelt **TA** vanuit de playout en maakt **TMC**-testberichten. Eén programma: downloaden en openen, meer is er niet nodig. Geen installatie, geen .NET, geen Python en geen command prompt.

**EN:** Windows app that reads now-playing metadata (Spotify, file, HTTP or network text) and sends it as RDS RadioText to your RDS encoder over TCP/UDP. It can also add RT+ tags, switch TA from playout keywords and send RDS-TMC test messages via UECP. Download the single EXE and run it. Dutch UI.

## Gebruiken
1. Download **[`AirMeta.exe`](../../raw/main/dist/AirMeta.exe)** (Windows 10 of 11, 64-bit, ongeveer 68 MB).
2. **Dubbelklik** op `AirMeta.exe`. Windows SmartScreen kan waarschuwen omdat de EXE niet is ondertekend: kies *Meer info → Toch uitvoeren*.
3. Stel in het programma drie dingen in en klik op **Start**:
   - **Bron:** waar de nummerinformatie vandaan komt.
   - **Uitgangen:** je encoder (host, poort en commando). Vink *Protocol bevestigd* aan zodra je het commando hebt gecontroleerd in de documentatie van je encoder.
   - **RadioText:** prefix, rotatie en eindtekst. Op **Voorvertoning** zie je wat er uitgezonden wordt, zonder iets te versturen.

Instellingen worden automatisch bewaard in `%LOCALAPPDATA%\AirMeta\`. Getest met een 2wcom C04: RadioText via Port AS; RT+, TA en TMC via een UECP-poort. Zie [Uitgangen](#uitgangen) en [TA en TMC](#ta-en-tmc).

## Screenshots
| | |
|---|---|
| **Voorvertoning:** zie vooraf wat er uitgezonden wordt | **RadioText:** prefix, einde van de plaat, rotatie en pauze |
| ![Voorvertoning](docs/screenshots/voorvertoning.png) | ![RadioText](docs/screenshots/radiotext.png) |
| **Uitgangen:** je encoders en zenders | **Overzicht:** nu aan het spelen en logboek |
| ![Uitgangen](docs/screenshots/uitgangen.png) | ![Overzicht](docs/screenshots/overzicht.png) |

Systeeminstellingen: [screenshot](docs/screenshots/systeem.png). In de screenshots is persoonlijke informatie afgedekt.

## Bronnen
| Bron | Werking |
|---|---|
| **Spotify** | OAuth PKCE met je eigen Client ID (geen secret). Redirect URI `http://127.0.0.1:8888/callback`; voeg je account toe onder *User Management* in het Spotify Developer Dashboard. |
| **Bestand** | Een programma schrijft now-playing naar een tekstbestand; AirMeta controleert dat elke seconde. |
| **HTTP** | `GET /nowplaying?artist=..&title=..` · `?text=Artiest - Titel` · `POST` met tekst, JSON of XML · `GET /clear`. Optioneel token (`?token=` of header `X-Token`). |
| **Netwerk** | Regels tekst via TCP en/of UDP op één poort; een lege regel wist. |

Herkende tekstformaten: `Artiest - Titel`, `Artiest|Titel`, JSON (`artist`/`title`/`text`/`duration`) en eenvoudige XML (`<artist>`/`<title>`). Leeg betekent: niet aan het afspelen. De HTTP- en netwerkbron luisteren standaard alleen op `127.0.0.1`. Er is één bron tegelijk actief.

### Playout-systemen (bijvoorbeeld OmniPlayer)
Stuurt een playout-systeem zijn now-playing uit als tekstbestand, HTTP-aanroep of tekstregel via TCP/UDP, dan kan AirMeta dat inlezen met een van de bovenstaande bronnen.

## Uitgangen
Je kunt meerdere uitgangen instellen: naam, host, poort, TCP of UDP, commando-template, terminator, ACK-timeout en een wis-commando. Elke ingeschakelde uitgang krijgt de RT; een uitgang die faalt blokkeert de andere niet.
Placeholders in de template: `{text} {artist} {title} {duration_s}`, één commando per regel. De standaardtemplate `DYNRT={text}` werkt op de 2wcom C04 via Port AS; voor andere apparaten en firmware kan het commando anders zijn.
Een uitgang verstuurt pas als hij is ingeschakeld én *Protocol bevestigd* is aangevinkt.

## RT+
RT+ wijst in de RadioText aan welk deel de artiest is en welk deel de titel, zodat ontvangers die RT+ ondersteunen ze los kunnen herkennen. Het staat standaard **uit**.

1. Vul op de pagina **TMC** het IP-adres en de UECP-poort van de encoder in.
2. Zet `11A` en `3A` in de groepsvolgorde van de actieve dataset, bijvoorbeeld `0A, 2A, 11A, 0A, 2A, 3A, 4A`.
3. Vink op de pagina **RadioText** *RT+ meesturen* aan en druk op **Start**.

De commando-template moet `{text}` ongewijzigd versturen (zoals `DYNRT={text}`), anders kloppen de posities niet.

## TA en TMC
Deze functies gaan via **UECP** en gebruiken een eigen poort, niet de ASCII-poort van RadioText. Op de C04: zet in ARCOS Config bij *Connection → Add. TCP and UDP Ports* een extra poort (bijvoorbeeld `6671`) en vul die in AirMeta in op de pagina **TMC**, met het IP-adres van de encoder.

| Functie | Poort (voorbeeld) | Protocol |
|---|---|---|
| RadioText | 6670 (Port AS) | ASCII |
| RT+, TA en TMC | 6671 | UECP |

**TA (verkeersbericht):** vink *TA automatisch aan zetten* aan en druk op **Start**. Staat een trefwoord (standaard onder meer `ANWB`, `Traffic`, `Verkeer`) als heel woord in artiest of titel, dan gaan TA en TP aan. TA gaat weer uit bij het volgende item, pauze, Stop, afsluiten of na de maximale duur. Je playout moet het verkeersbericht als now-playing item uitsturen.

**TMC (voor het testen van ontvangers):**
- Zet `3A` en `8A` in de groepsvolgorde van de actieve dataset.
- *Verzenden toestaan* moet aan staan.
- Berichten voer je zelf in, stel je samen met de testgenerator, lees je uit een bestand of haal je op uit de [open data van NDW](https://opendata.ndw.nu/) (CC0). Bij NDW worden gebeurteniscode, richting en omvang afgeleid en zijn ze een benadering.
- **Buffer wissen** haalt de berichten weer uit de encoder.

TMC-berichten komen rechtstreeks in navigatiesystemen. Gebruik deze functie alleen via kabel of in een afgeschermde testopstelling; uitzenden als TMC-dienst vraagt een erkende dienst met eigen locatietabel en service-ID.

## Instellingen en gedrag
- **Voorvertoning:** speelt een testnummer versneld af met je huidige instellingen en toont het radiodisplay (2 × 32 tekens), de tijdlijn en het commando naar de eerste uitgang. Er wordt niets verstuurd.
- **Prefix en scheidingsteken:** bepalen de opbouw van de RT, bijvoorbeeld `Prefix Artiest - Titel`.
- **Twee regels (optioneel):** regel 1 wordt aangevuld tot 32 tekens zodat regel 2 op de tweede regel begint. Met rotatie wisselt regel 2 door je slogans; de wisseltijd stel je apart in.
- **Einde van de plaat:** standaard 10 s voor het einde terug naar de eigen tekst (0 = uit), met optioneel een vertraging voordat de nieuwe track verschijnt. Dit werkt alleen bij bronnen die de duur kennen (Spotify, of JSON `duration`).
- **Rotatie:** de track-RT en je eigen teksten wisselen elkaar af; de duren stel je in. Houd de tijden ruim, want elke wijziging is een nieuwe RT.
- **Pauze of leeg:** niets sturen, een wis-commando of een vaste fallbacktekst.
- **Tekst:** control-tekens (CR/LF) worden verwijderd, accenten gaan naar ASCII en de RT is maximaal 64 tekens (eerst valt de prefix weg, daarna wordt afgekapt op een woordgrens).
- Er wordt alleen verzonden als de tekst verandert; na een herverbinding wordt de huidige RT opnieuw gestuurd.

## Beperkingen
- **Protocol:** RadioText gaat via een instelbare commando-template (standaard `DYNRT={text}`); RT+, TA en TMC via UECP. Controleer de instellingen altijd met je eigen encoder en ontvanger voordat je live gaat.
- **TMC:** alleen berichten van één groep, zonder versleuteling.
- **Spotify** geeft de playback van één account, niet de uitzendvolgorde of de FM-audio, en gebruik voor publieke uitzending is volgens de Spotify-voorwaarden niet toegestaan. Gebruik voor uitzendingen liever een playout-bron (bestand, HTTP of netwerk).
- **Timing:** wat op FM te horen is loopt achter op de bron, en RDS-ontvangers werken RT traag bij.
- AirMeta draait als gewoon programma en niet als Windows-service. De EXE is niet ondertekend.
- Dit project is niet gelieerd aan of goedgekeurd door Spotify of 2wcom; productnamen zijn van hun eigenaren. Dit project is ook niet gelieerd aan NDW.

## Beveiliging
- Er staan geen wachtwoorden of tokens in de repo. De Spotify-login gebruikt je eigen Client ID (geen client secret); de tokens worden versleuteld met Windows DPAPI opgeslagen in `%LOCALAPPDATA%\AirMeta\spotify.tokens`.
- RT-tekst wordt gesaneerd (CR/LF verwijderd) zodat bron-data geen extra commando's in een regelgebaseerd protocol kan injecteren.

<details>
<summary><b>Voor ontwikkelaars: zelf bouwen en testen</b> (niet nodig om AirMeta te gebruiken)</summary>

**Bouwen**
```
dotnet publish AirMeta.csproj -c Release -o publish
```
RID, self-contained en single-file staan in de `.csproj`. De GitHub Actions-workflow `build` bouwt de EXE op `windows-latest` en levert hem als artifact. Vanaf Linux of macOS is de Microsoft-SDK met WindowsDesktop-targets nodig, niet de distro-SDK.

**Tests**
`tests/SelfTest` is een console-test voor de logica: RT-compositie, bronformaten, migratie van instellingen, TCP/UDP-kanalen (incl. herverbinden), meerdere uitgangen, rotatie, einde van de plaat, pauze, de bestands- en HTTP-bron, UECP-frames, RT+, TMC, TA en de NDW-omzetting. De GUI wordt niet geautomatiseerd getest.

</details>

## Bijdragen
Meld bugs en werkende commando's per apparaat en firmware via *Issues*. Licentie: [MIT](LICENSE). Gebruik op eigen risico en test zorgvuldig met je eigen apparatuur voordat je live gaat.

Ontwikkeld door PD1DBL.
