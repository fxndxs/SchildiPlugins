<div align="center">

# 🐢 SchildiPlugins

**Die offizielle Vier-Säulen-Plugin-Suite für Jellyfin 12.4+ (.NET 10)**  
*Modular · Zero-Dependency · Datenschutzfreundlich · Vorbereitet für Jellyfin 13.0*

[![Jellyfin](https://img.shields.io/badge/Jellyfin-12.4%2B-00A4DC?style=for-the-badge&logo=jellyfin&logoColor=white)](https://jellyfin.org)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![Jellyfin 13 Ready](https://img.shields.io/badge/Jellyfin%2013-Ready-2EA043?style=for-the-badge)](#jellyfin-124--vorbereitung-auf-jellyfin-130)
[![Plugins](https://img.shields.io/badge/Suite-4%20Plugins-F59E0B?style=for-the-badge)](#die-vier-säulen-im-überblick)
[![Lizenz](https://img.shields.io/badge/Lizenz-GPL--3.0-A42E2B?style=for-the-badge)](LICENSE)

[Installation](#-ein-link-installation-in-jellyfin) · [Die vier Säulen](#-die-vier-säulen-im-überblick) · [Datenschutz & Sicherheit](#-datenschutz--sicherheit-by-design) · [Jellyfin 12.4 & 13](#-jellyfin-124--vorbereitung-auf-jellyfin-130) · [Entwicklung](#-entwicklung--eigene-builds) · [Lizenz](#-lizenz)

</div>

---

## ⚡ Ein-Link-Installation in Jellyfin

Alle vier Plugins werden über **ein einziges Jellyfin-Plugin-Repository** ausgeliefert und automatisch aktualisiert:

1. Im Jellyfin-Dashboard zu **Verwaltung → Plugins → Repositories** wechseln und **`+`** klicken.
2. **Repository-Name:** `SchildiPlugins`
3. **Repository-URL:**
   ```text
   https://raw.githubusercontent.com/fxndxs/SchildiPlugins/main/manifest.json
   ```
4. Im Tab **Katalog** unter **General** die gewünschten Plugins auswählen, installieren und **Jellyfin einmal neu starten**.

> [!TIP]
> Jedes Plugin ist **vollständig eigenständig**. Du kannst alle vier gemeinsam oder gezielt nur die Module installieren, die du auf deinem Server nutzen möchtest.

---

## 🏛️ Die vier Säulen im Überblick

| Säule | Version | API-Route | Schwerpunkte | Details |
| :--- | :---: | :--- | :--- | :---: |
| <img src="SchildiConnect/icon.png" width="24" height="24" alt="SchildiConnect" valign="middle" /> **SchildiConnect** | `2.1.0` | `/SchildiConnect/...` | Direkte Medien-Empfehlungen (+ Quick-Reactions), Kurz-Links & QR-Bridges, Filmabend-Abstimmung & Match-Finder, Problem melden, Mini-Wünsche, Admin-Pinnwand & Neuheiten-Radar | [Doku →](SchildiConnect/README.md) |
| <img src="SchildiSocial/icon.png" width="24" height="24" alt="SchildiSocial" valign="middle" /> **SchildiSocial** | `2.0.1` | `/SchildiSocial/...` | Geteilte native Favoriten/Likes, Server-Beliebtheit (inkl. gestreamter Stunden), Spoiler-Kommentare, Szenen-Momente & Heimkino-Demo-Reel, Post-Credits-Warnung, Kapitel-Overlays & Buchclub-Zitate | [Doku →](SchildiSocial/README.md) |
| <img src="SchildiStats/icon.png" width="24" height="24" alt="SchildiStats" valign="middle" /> **SchildiStats** | `2.1.0` | `/SchildiStats/...` | Live-Bildschirmzeit (`ISessionManager`), `SchildiBooks`-Lesezeit, Jahres-/Monats-**Wrapped**, Serien-Streaks, freiwillige Opt-in-Bestenliste & optionale Tages-Zeitkontingente | [Doku →](SchildiStats/README.md) |
| <img src="SchildiLibrary/icon.png" width="24" height="24" alt="SchildiLibrary" valign="middle" /> **SchildiLibrary** | `1.0.0` | `/SchildiLibrary/...` | Eigene Watchlist („Später schauen“ + Auto-Entfernen), synchronisierte & teilbare In-Universum-Timelines (auch Apple TV), kollaborative & dynamische Smart-Listen, Buch-Highlight-CRDT-Sync (+ Markdown-Export) & Profil-Sync | [Doku →](SchildiLibrary/README.md) |

---

### ✨ Highlights pro Plugin

<details>
<summary><b>📡 SchildiConnect</b> — Empfehlungen, QR-Links, Filmabend, Desk & Neuheiten-Radar</summary>

- **Empfehlungen & Reaktionen:** Filme, Serien, Staffeln und Folgen inkl. Notiz, Spoiler-Schutz und optionalem Zeitstempel an andere Server-Nutzer senden — mit Live-Banner über Jellyfins nativen `ISessionManager` und Ein-Klick-Antworten (`Geschaut`, `Gemerkt`, `Danke`).
- **Datenschutzfreundliche QR- & Kurz-Links:** `/SchildiConnect/s/{code}` (Medien) und `/SchildiConnect/v/{code}` (Filmabend) öffnen direkt in Schildi oder Jellyfin Web, ohne fremden Besuchern private Titel preiszugeben.
- **Filmabend-Abstimmung & Match-Finder:** Gemeinsame Abstimmungen mit Live-QR-Lobby für Apple TV oder asynchrones Swipen gemeinsamer Film-Matches.
- **Desk & Neuheiten-Radar:** Wiedergabeprobleme direkt aus dem Player melden, optionale Mini-Medienwünsche mit Auto-Erfüllung via `ILibraryManager.ItemAdded`, Admin-Ankündigungen sowie ID-basiertes Neuheiten-Radar mit 30-Minuten-Bündelung und optionalem `ntfy`/Webhook.

</details>

<details>
<summary><b>💬 SchildiSocial</b> — Gemeinschaft, Szenen-Momente, Post-Credits & Buchclub</summary>

- **Native Reaktionen & Beliebtheit:** Nutzt Jellyfins eingebaute Favoriten und Likes/Dislikes ohne doppelte Datenhaltung (`IUserDataManager.GetUserDataBatch`) und kombiniert sie optional mit gestreamten Stunden.
- **Kommentare mit Spoiler-Schutz:** Pro Film, Serie, Staffel, Album oder Buch inkl. Server-Aktivitätsfeed.
- **Szenen-Momente & Heimkino Demo-Reel:** Persönliche oder geteilte Lieblingsszenen, Heimkino-Referenzen (`/Moments/DemoReel`), **Post-Credits-Warnungen** sowie Kapitel-Namens-Overlays ohne Remuxing.
- **Buchclub-Zitate:** Geteilte Lieblingsstellen mit Kapitel-/Seitenangabe für `SchildiBooks`.

</details>

<details>
<summary><b>📊 SchildiStats</b> — Bildschirmzeit, Lesezeit, Wrapped, Bestenliste & Kontingente</summary>

- **Exaktes Live-Tracking:** Erfasst aktive, unpausierte Wiedergabe aus `ISessionManager` (inkl. Mitternachts-Split und Co-Watching) sowie E-Book-Lesezeit (`POST /SchildiStats/ReadingSession`).
- **Schildi Wrapped:** Jahres- und Monatsrückblick mit Top-Titeln, Top-Genres, Chronotyp, längster Serie (Streak), Binge-Rekordtag und Meilensteinen.
- **Opt-in-Bestenliste & Zeitkontingente:** Freiwillige Server-Bestenliste (standardmäßig aus) und optionale tägliche Minuten-Limits je Konto inkl. `+15 Min.`-Admin-Bonus.

</details>

<details>
<summary><b>📚 SchildiLibrary</b> — Watchlist, Timelines, Smart-Listen & geräteübergreifender Sync</summary>

- **Eigene Watchlist („Später schauen“):** Sauber getrennt von Favoriten — auf Wunsch automatisches Entfernen beim Markieren als gesehen (`IUserDataManager.UserDataSaved`).
- **Timelines & Listen:** Synchronisierte In-Universum-Timelines (z. B. MCU, Star Wars) mit TMDB-Auflösung für noch fehlende Titel auf iOS, iPadOS, macOS **und Apple TV**, plus kollaborative und regelbasierte Smart-Listen.
- **SchildiBooks & Profil-Sync:** Konfliktfreier Tombstone-CRDT-Sync für Buch-Markierungen & Notizen inkl. Markdown-Export sowie Profil-Namespaces über Server-Konten hinweg.

</details>

---

## 🔒 Datenschutz & Sicherheit by Design

- **100 % Self-Hosted & Zero-Telemetry:** Alle Daten bleiben lokal als atomar geschriebene JSON-Dateien im Jellyfin-Plugin-Datenverzeichnis — keinerlei Cloud-Dienste oder Drittanbieter-Tracker.
- **Rechte- & Bibliotheks-respektierend:** Nutzer sehen ausschließlich Inhalte, auf die ihr eigenes Jellyfin-Konto Zugriff hat.
- **Individuelle Privatsphäre-Kontrolle:** Jedes Konto kann (sofern vom Admin erlaubt) pro Plugin festlegen, ob Favoriten/Likes geteilt, Nachrichten empfangen, Wiedergabezeiten erfasst oder Bestenlisten-Einträge angezeigt werden.
- **Anonyme Bridge-Seiten:** Öffentliche Share-/Vote-Links liefern `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow` und keinerlei private Filmtitel oder Benutzernamen ohne Anmeldung.

---

## 🚀 Jellyfin 12.4 & Vorbereitung auf Jellyfin 13.0

- **Zentrale Steuerung in [`Directory.Build.props`](Directory.Build.props):** `<SchildiTargetFramework>` (`net10.0`) und `<JellyfinPackageVersion>` (`12.4.0`) gelten einheitlich für alle 4 Plugins und 4 Testprojekte. Für kommende Jellyfin-13.0-Builds genügt ein zentraler Parameter-Override:
  ```bash
  dotnet build SchildiPlugins.sln -c Release -p:JellyfinPackageVersion=13.0.0 -p:SchildiTargetFramework=net11.0
  ```
- **Zukunftssichere Jellyfin-APIs:** Keine `[Obsolete]`-Member, konsistente Nutzung von `IUserManager.GetUsers()`, `IUserDataManager.GetUserDataBatch(...)`, ID-basierten Referenzen (`Guid TargetId` für Jellyfin-13-Credits/People-Linking) sowie stabilen öffentlichen `BaseItem`/`InternalItemsQuery`-Verträgen ohne interne Music-/EF-Abhängigkeiten.

---

## 🛠️ Entwicklung & eigene Builds

**Voraussetzungen:** [.NET 10 SDK](https://dotnet.microsoft.com/download)

```bash
# Alle 4 Plugins bauen und sämtliche xUnit-Tests ausführen
dotnet test SchildiPlugins.sln -c Release

# Release-ZIPs für alle 4 Plugins lokal unter dist/ erzeugen
./scripts/package-plugin.sh all

# Oder gezielt ein einzelnes Plugin paketieren
./scripts/package-plugin.sh SchildiConnect
```

### Automatisierte Releases

Neue Versionen werden über GitHub Actions ([`.github/workflows/release.yml`](.github/workflows/release.yml)) per **Workflow Dispatch** oder einzelnem Git-Tag gebaut, getestet, als GitHub Release veröffentlicht und automatisch in [`manifest.json`](manifest.json) eingetragen:

| Plugin | GUID | Tag-Schema |
| :--- | :--- | :--- |
| **SchildiConnect** | `9c7a3e51-2b4d-4e86-a1f9-6d2c8e4b7a30` | `schildiconnect-vX.Y.Z` |
| **SchildiSocial** | `8f3c6a1b-4d2e-4f91-a7b5-3e1c9d8f4a20` | `schildisocial-vX.Y.Z` |
| **SchildiStats** | `4b9e2d7c-6a1f-4c83-9e24-7d5a8b1c3f60` | `schildistats-vX.Y.Z` |
| **SchildiLibrary** | `7e2d9c4a-5b81-4f32-9a6e-1c4f8d2b6e90` | `schildilibrary-vX.Y.Z` |

---

## 📄 Lizenz

Alle vier Plugins stehen unter der [GNU General Public License, Version 3](LICENSE) – auch alle Versionen, die hier vor dieser Datei erschienen sind. Du darfst sie nutzen, verändern und weitergeben. Gibst du eine veränderte Fassung weiter, gehört ihr Quellcode unter derselben Lizenz dazu.

Den Namen „Schildi“ und das Schildkröten-Logo darfst du nicht als eigenes Kennzeichen verwenden: Eine eigene Fassung braucht einen eigenen Namen und ein eigenes Logo. Die genauen Zusatzbedingungen und die Lizenz der mitgelieferten Schrift stehen in [`NOTICE`](NOTICE).
