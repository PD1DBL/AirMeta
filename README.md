# AirMeta

**NL:** Windows-programma dat *now playing*-metadata uit een bron (Spotify, bestand, HTTP of netwerk) haalt en als **RadioText** naar één of meer RDS-encoders stuurt. Eén EXE, geen installatie, geen .NET, Python of command prompt nodig.
**EN:** Windows app that reads now-playing metadata from a source (Spotify, file, HTTP or network text) and sends it as RDS RadioText to one or more RDS encoders over TCP/UDP. Single self-contained EXE, Dutch UI.

Ontwikkeld voor een 2wcom C04 (Port AS). Per encoder stel je zelf het commando in; zie [Uitgangen](#uitgangen).

## Snel starten
1. Download `AirMeta.exe` onder *Releases* en start hem. Windows SmartScreen kan waarschuwen omdat de EXE niet is ondertekend: *Meer info → Toch uitvoeren*.
2. **Bron:** kies een bron en stel hem in.
3. **Uitgangen:** voeg je encoder toe (host, poort, commando-template) en vink *Protocol bevestigd* aan zodra je de commando's hebt gecontroleerd in de documentatie van je encoder.
4. **RadioText:** stel prefix, rotatie en eindtekst in. Op **Voorvertoning** zie je wat er uitgezonden wordt, zonder iets te versturen.
5. Klik rechtsboven op **Start**.

Instellingen worden automatisch opgeslagen in `%LOCALAPPDATA%\AirMeta\`.

## Bronnen
| Bron | Werking |
|---|---|
| **Spotify** | OAuth PKCE met je eigen Client ID (geen secret). Redirect URI `http://127.0.0.1:8888/callback`; voeg je account toe onder *User Management* in het Spotify Developer Dashboard. |
| **Bestand** | Een programma schrijft now-playing naar een tekstbestand; AirMeta controleert dat elke seconde. |
| **HTTP** | `GET /nowplaying?artist=..&title=..` · `?text=Artiest - Titel` · `POST` met tekst, JSON of XML · `GET /clear`. Optioneel token (`?token=` of header `X-Token`). |
| **Netwerk** | Regels tekst via TCP en/of UDP op één poort; een lege regel wist. |

Herkende tekstformaten: `Artiest - Titel`, `Artiest|Titel`, JSON (`artist`/`title`/`text`/`duration`) en eenvoudige XML (`<artist>`/`<title>`). Leeg betekent: niet aan het afspelen. De HTTP- en netwerkbron luisteren standaard alleen op `127.0.0.1`. Er is één bron tegelijk actief.

### Playout-systemen (bijvoorbeeld OmniPlayer)
AirMeta heeft geen speciale koppeling met OmniPlayer of andere playout-software en is er niet mee getest. Kan het systeem zijn now-playing als tekstbestand, als HTTP-aanroep of als tekstregel via TCP/UDP uitsturen, dan kan een van de bovenstaande bronnen dat inlezen. Controleer of de uitvoer een van de herkende formaten heeft.

## Uitgangen
Je kunt meerdere uitgangen instellen: naam, host, poort, TCP of UDP, commando-template, terminator, ACK-timeout en een wis-commando. Elke ingeschakelde uitgang krijgt de RT; een uitgang die faalt blokkeert de andere niet.
Placeholders in de template: `{text} {artist} {title} {duration_s}`, één commando per regel. De standaardtemplate `DYNRT={text}` is een voorbeeld; het juiste commando hangt af van je apparaat en firmware.
Een uitgang verstuurt pas als hij is ingeschakeld én *Protocol bevestigd* is aangevinkt.

## Instellingen en gedrag
- **Voorvertoning:** speelt een testnummer versneld af met je huidige instellingen en toont het radiodisplay (2 × 32 tekens), de tijdlijn en het commando naar de eerste uitgang. Er wordt niets verstuurd.
- **Prefix en scheidingsteken:** bepalen de opbouw van de RT, bijvoorbeeld `Prefix Artiest - Titel`.
- **Twee regels (optioneel):** regel 1 wordt aangevuld tot 32 tekens zodat regel 2 op de tweede regel begint. Met rotatie wisselt regel 2 door je slogans; de wisseltijd stel je apart in.
- **Einde van de plaat:** standaard 10 s voor het einde terug naar de eigen tekst (0 = uit), met optioneel een vertraging voordat de nieuwe track verschijnt. Dit werkt alleen bij bronnen die de duur kennen (Spotify, of JSON `duration`).
- **Rotatie:** de track-RT en je eigen teksten wisselen elkaar af; de duren stel je in. Houd de tijden ruim, want elke wijziging is een nieuwe RT.
- **Pauze of leeg:** niets sturen, een wis-commando of een vaste fallbacktekst.
- **Tekst:** control-tekens (CR/LF) worden verwijderd, accenten gaan naar ASCII en de RT is maximaal 64 tekens (eerst valt de prefix weg, daarna wordt afgekapt op een woordgrens).
- Er wordt alleen verzonden als de tekst verandert; na een herverbinding wordt de huidige RT opnieuw gestuurd.

## Bouwen
```
dotnet publish AirMeta.csproj -c Release -o publish
```
RID, self-contained en single-file staan in de `.csproj`. De GitHub Actions-workflow `build` bouwt de EXE op `windows-latest` en levert hem als artifact. Vanaf Linux of macOS is de Microsoft-SDK met WindowsDesktop-targets nodig, niet de distro-SDK.

## Tests
`tests/SelfTest` is een console-test voor de logica: RT-compositie, bronformaten, migratie van instellingen, TCP/UDP-kanalen (incl. herverbinden), meerdere uitgangen, rotatie, einde van de plaat, pauze en de bestands- en HTTP-bron. De GUI wordt niet geautomatiseerd getest.

## Beperkingen
- **Protocol:** er is alleen een voorbeeldtemplate (`DYNRT={text}`). UECP is niet ingebouwd. Controleer de commando's altijd in de documentatie van je encoder voordat je live gaat.
- **Spotify** geeft de playback van één account, niet de uitzendvolgorde of de FM-audio, en gebruik voor publieke uitzending is volgens de Spotify-voorwaarden niet toegestaan. Gebruik voor uitzendingen liever een playout-bron (bestand, HTTP of netwerk).
- **Timing:** wat op FM te horen is loopt achter op de bron, en RDS-ontvangers werken RT traag bij.
- AirMeta draait als gewoon programma en niet als Windows-service. De EXE is niet ondertekend.
- Dit project is niet gelieerd aan of goedgekeurd door Spotify of 2wcom; productnamen zijn van hun eigenaren.

## Beveiliging
- Er staan geen wachtwoorden of tokens in de repo. De Spotify-login gebruikt je eigen Client ID (geen client secret); de tokens worden versleuteld met Windows DPAPI opgeslagen in `%LOCALAPPDATA%\AirMeta\spotify.tokens`.
- RT-tekst wordt gesaneerd (CR/LF verwijderd) zodat bron-data geen extra commando's in een regelgebaseerd protocol kan injecteren.

## Bijdragen
Meld bugs en werkende commando's per apparaat en firmware via *Issues*. Licentie: [MIT](LICENSE). Gebruik op eigen risico en test zorgvuldig met je eigen apparatuur voordat je live gaat.

Ontwikkeld door PD1DBL (Luft Media).
