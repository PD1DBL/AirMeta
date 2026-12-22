# AirMeta

**NL:** Windows-programma dat *now playing*-metadata uit een bron (Spotify, bestand, HTTP of netwerk) haalt en als **RadioText** naar één of meer RDS-encoders of zenders stuurt. Eén EXE, geen installatie, geen .NET, Python of command prompt nodig.
**EN:** Windows tray app that reads now-playing metadata from a source (Spotify, file, HTTP or network text) and pushes it as RDS RadioText to one or more RDS encoders/transmitters over TCP/UDP. Single self-contained EXE. Dutch UI.

> **Status:** werkt in de praktijk met een 2wcom C04 (Port AS), maar de commando's (`DYNRT={text}`) zijn **per apparaat en firmware niet geverifieerd**. Controleer ze altijd in de documentatie van jouw encoder voordat je live gaat. Zie [Uitgangen](#uitgangen).

## Snel starten
1. Download `AirMeta.exe` (pagina *Releases*) en start hem. Windows SmartScreen kan waarschuwen omdat de EXE niet is ondertekend: *Meer info → Toch uitvoeren*.
2. **Bron:** kies een bron en stel hem in.
3. **Uitgangen:** voeg je encoder toe (host, poort, commando-template) en vink *Protocol bevestigd* aan zodra je de commando's hebt gecontroleerd.
4. **RadioText:** stel prefix, rotatie en eindtekst in. Op **Voorvertoning** zie je wat er uitgezonden wordt, zonder iets te versturen.
5. Klik rechtsboven op **Start**.

Instellingen worden automatisch opgeslagen in `%LOCALAPPDATA%\AirMeta\`.

## Bouwen (alleen ontwikkelaar)
```
dotnet publish AirMeta.csproj -c Release -o publish
```
RID, self-contained en single-file staan in de `.csproj`. De GitHub Actions-workflow `build` bouwt de EXE op `windows-latest`; een tag `vX.Y.Z` maakt automatisch een Release met de EXE. Vanaf Linux/macOS is de Microsoft-SDK (met WindowsDesktop-targets) nodig, niet de distro-SDK.

## Bronnen
| Bron | Werking |
|---|---|
| **Spotify** | OAuth PKCE (eigen Client ID, geen secret), poll + trackwissel-detectie. Redirect URI `http://127.0.0.1:8888/callback`, account toevoegen onder *User Management*. |
| **Bestand** | Playout schrijft now-playing naar een bestand (elke seconde gecontroleerd, ook netwerkshare). |
| **HTTP** | `GET /nowplaying?artist=..&title=..` · `?text=Artiest - Titel` · `POST` met tekst/JSON/XML · `GET /clear`. Optioneel token (`?token=` of header `X-Token`). |
| **Netwerk** | Regels tekst via TCP en/of UDP op één poort; lege regel = wissen. |

Herkende tekstformaten: `Artiest - Titel`, `Artiest|Titel`, JSON (`artist`/`title`/`text`/`duration`), eenvoudige XML (`<artist>`/`<title>`). Leeg = niet aan het afspelen (pauze-gedrag).
HTTP/netwerk luisteren standaard alleen lokaal (127.0.0.1); "alle interfaces" is een bewuste keuze (HTTP vereist daarvoor een URL-reservering: `netsh http add urlacl url=http://+:POORT/ user=GEBRUIKER`).
Eén bron tegelijk; wisselen kan alleen als de bridge gestopt is.

## Uitgangen
Meerdere profielen (Naam, host, poort, TCP/UDP, commando-template, terminator, ACK-timeout, wis-commando). Elke ingeschakelde uitgang krijgt de RT; een falende uitgang blokkeert de andere niet.
Placeholders: `{text} {artist} {title} {duration_s}`, één commando per regel.
**Protocollen zijn per apparaat/firmware niet geverifieerd** (zie Beperkingen). Per uitgang moet "Protocol bevestigd" aan staan, anders gaat er niets de lijn op.
Zodra de bridge draait, gaat de RT naar elke ingeschakelde uitgang met een bevestigd protocol. Gebruik **Voorvertoning** om vooraf te zien wat er verzonden wordt.

## Achtergrond
Tray-icoon (grijs = gestopt, groen = actief, rood = uitgang in fout); dubbelklik opent het venster, rechtsklik: Openen / Start-Stop / Afsluiten. Opties: starten met Windows (verborgen, `--background`), verborgen starten, bridge automatisch starten, sluiten/minimaliseren verbergt naar het systeemvak.
De app geeft geen meldingen: fouten gaan alleen naar het logboek (`bridge.log`); een tweede start sluit stilzwijgend af. Hij draait alleen zolang de gebruiker is aangemeld (geen Windows-service).

## Gedrag
- **Voorvertoning:** de pagina 'Voorvertoning' speelt een testnummer versneld af met je huidige instellingen en toont het radiodisplay (2 × 32 tekens), de tijdlijn en het commando naar de eerste uitgang. Er wordt niets verstuurd.
- **Twee regels:** optioneel 2 × 32 tekens. Regel 1 wordt aangevuld tot 32 tekens zodat regel 2 op de tweede regel begint; hoe de radio dit toont is ontvangerafhankelijk. Prefix/scheidingsteken gelden dan niet.
- Verzendt alleen bij gewijzigde tekst; na reconnect wordt de huidige RT opnieuw gestuurd.
- **Einde van de plaat:** standaard 10 s voor het einde terug naar de eigen tekst (0 = uit); optioneel nieuwe track pas na N s. Alleen bij bronnen met een bekende duur (Spotify, of JSON `duration`).
- **Rotatie:** track-RT en slogans wisselen elkaar af; duur en slogans instelbaar (min. 5 s; houd het ruim, elke wijziging is een nieuwe RT A/B-flag).
- **Pauze/leeg:** niets sturen, wis-commando of vaste fallbacktekst.
- Tekst: control-tekens (CR/LF) verwijderd, accenten naar ASCII, max 64 tekens (prefix valt eerst weg, daarna afkappen op woordgrens).
- Data: `%LOCALAPPDATA%\AirMeta\` (`settings.json`, `spotify.tokens` DPAPI-beschermd, `bridge.log`). Instellingen en Spotify-koppeling uit oudere mappen (`DBL-Meta`, `GURU852`) worden eenmalig overgenomen.

## Tests
`tests/SelfTest` (console): RT-compositie, bronformaten, migratie, TCP/UDP-kanalen (incl. reconnect), meerdere uitgangen, rotatie, einde van de plaat, pauze, bestand- en HTTP-bron.

## Beperkingen en eerlijke opmerkingen
- **Protocollen:** alleen `DYNRT={text}` voor de 2wcom C04 is gebruikt en dat is een aanname. UECP is niet ingebouwd. Voor DEVA en SmartGen zijn geen commando's meegeleverd; vul ze in aan de hand van de documentatie van de fabrikant.
- **Spotify** geeft de playback van één account, niet de uitzendvolgorde of de FM-audio, en gebruik voor publieke uitzending is volgens de Spotify-voorwaarden niet toegestaan. Gebruik voor uitzendingen liever een playout-bron (bestand, HTTP of netwerk).
- **Timing:** wat op FM te horen is loopt achter op de bron; RDS-ontvangers werken RT traag bij. Houd minimaal 5 à 10 s per tekst aan.
- Draait alleen zolang een gebruiker is aangemeld (geen Windows-service). De EXE is niet ondertekend.
- Dit project is niet gelieerd aan of goedgekeurd door Spotify, 2wcom, DEVA Broadcast of SmartGen; productnamen zijn van hun eigenaren.

## Beveiliging
- Geen wachtwoorden of tokens in de repo. De Spotify-login gebruikt OAuth PKCE met je eigen Client ID (geen client secret); de tokens staan versleuteld (Windows DPAPI) in `%LOCALAPPDATA%\AirMeta\spotify.tokens`.
- De HTTP- en netwerkbron luisteren standaard alleen op `127.0.0.1`. "Alle interfaces" is een bewuste keuze; stel dan een token in en beperk de toegang met een firewall.
- RT-tekst wordt gesaneerd (CR/LF verwijderd) zodat bron-data geen extra commando's in een regelgebaseerd protocol kan injecteren.

## Bijdragen
Meld bugs en protocol-informatie (werkende commando's per apparaat/firmware) via *Issues*. Licentie: [MIT](LICENSE). Gebruik op eigen risico: voor uitzendingen is zorgvuldig testen met jouw apparatuur nodig.

Ontwikkeld door PD1DBL (Luft Media).
