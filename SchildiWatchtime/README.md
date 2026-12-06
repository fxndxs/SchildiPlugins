# SchildiWatchtime (`Jellyfin.Plugin.SchildiWatchtime`)

Ein schlankes Plugin für **Jellyfin 12.4 (.NET 10)**, das aktive Wiedergabezeiten direkt aus Jellyfins nativen Sitzungs-Events (`ISessionManager`) erfasst und pro Nutzer Bildschirmzeit-Berichte, Top-Titel, Verlauf sowie Privatsphäre-Einstellungen über eine offene REST-API (`/SchildiWatchtime/...`) bereitstellt.

> Dieses Plugin wurde mit Unterstützung von **Gemini 4** entwickelt.

---

## Funktionsumfang & unterstützte Clients

- **Automatische Live-Erfassung für alle Jellyfin-Clients:** Nutzt Jellyfins native `Sessions/Playing`-Events – jeder Client (Schildi iOS/iPadOS/macOS/tvOS, Schildi Music, Jellyfin Web, Infuse, Swiftfin …) wird ohne zusätzliche Client-Telemetrie erfasst.
- **Präzises Wanduhr-Tracking:** Pausen (`IsPaused`) werden nicht gezählt, Vorspulen bläht die Zeit nicht auf, Sitzungen über Mitternacht werden exakt auf beide Tage aufgeteilt, Verbindungsabbrüche/Ruhezustand werden gekappt (`MaxProgressGapSeconds`) und abgestürzte Clients sauber abgeschlossen (`SessionEnded` + Stale-Session-Sweep).
- **Sauberes Rechtemodell:** Normale Nutzer sehen ausschließlich ihre eigene Bildschirmzeit (keine Admin-Rechte nötig); Server-Administratoren können per `?userId=` andere Konten einsehen (*„Als … ansehen“*).
- **Privatsphäre pro Nutzer:** Nutzer können (wenn vom Admin erlaubt) das Tracking für ihr Konto über `PUT /SchildiWatchtime/Preferences` pausieren und ihre eigene Historie über `DELETE /SchildiWatchtime/History` löschen.
- **Optionaler nativer Backfill:** Über Jellyfins native *Geplante Aufgaben* lässt sich einmalig eine historische Startbasis aus Jellyfins `UserData` (`LastPlayedDate` + Laufzeit) importieren, ohne jemals live erfasste Tage zu überschreiben.

---

## Architektur-Prinzip: Maximale Nutzung nativer Jellyfin-APIs

- **Live-Tracking:** `IHostedService` auf `ISessionManager` (`PlaybackStart`, `PlaybackProgress`, `PlaybackStopped`, `SessionEnded`, `Sessions`) inkl. `AdditionalUsers`.
- **Authentifizierung & Rechte:** `[Authorize]` + `IAuthorizationContext`, `IUserManager`, `PermissionKind.IsAdministrator` / `IsDisabled` / `IsHidden`.
- **Bibliothek & Jugendschutz:** Native `BaseItemKind`-Klassifizierung (`Movie`, `Episode`, `Audio`, `AudioBook`, `TvChannel`, …) sowie strikte Sichtbarkeitsprüfung über `ILibraryManager.GetItemList(new InternalItemsQuery(currentUser))` bei `TopItems` und `History`.
- **Geplante Aufgaben:** Native `IScheduledTask`-Implementierungen für Session-Bereinigung (`SchildiWatchtimeMaintenance`) und optionalen Backfill (`SchildiWatchtimeNativeBackfill`).
- **Keine Laufzeit-Abhängigkeiten:** Eine einzige DLL (`Jellyfin.Plugin.SchildiWatchtime.dll`), keine SQLite-Treiber-Abhängigkeiten. Persistenz atomar in Jellyfins `DataFolderPath` als jahres-/monatspartitionierte JSON-Dateien (`daily-YYYY.json`, `sessions-YYYY-MM.json`, `preferences.json`).

---

## Installation auf Jellyfin 12.4

### Option A: Über das gemeinsame `SchildiPlugins`-Repository *(empfohlen)*

1. Im Jellyfin-Dashboard zu **Plugins → Repositories → `+`** gehen.
2. Name: `SchildiPlugins`
3. Repository-URL:
   ```text
   https://raw.githubusercontent.com/fxndxs/SchildiPlugins/main/manifest.json
   ```
4. Im Tab **Katalog** unter **General** das Plugin **SchildiWatchtime** installieren und Jellyfin neu starten.

### Option B: Manuelle Installation (lokaler Build)

```bash
./scripts/package-plugin.sh SchildiWatchtime
```

Den entstandenen Ordner `dist/SchildiWatchtime_1.0.0.0/` in das Jellyfin-`plugins/`-Verzeichnis kopieren und Jellyfin neu starten.

---

## REST-API Referenz (`/SchildiWatchtime/...`)

Alle Endpunkte nutzen Standard-Jellyfin-Authentifizierung (`Authorization: MediaBrowser Token="..."`) sowie Jellyfins globalen JSON-Serializer (Standard PascalCase; camelCase über `Accept: application/json; profile="CamelCase"`).

| Methode | Route | Beschreibung |
|---|---|---|
| `GET` | `/SchildiWatchtime/Info` | Plugin-Erkennung & aktive Feature-Flags |
| `GET` | `/SchildiWatchtime/Report` | Lückenloser Tagesbericht + Aufschlüsselung (Filme, Serien, Audio, Sonstiges, `ByItemType`). Query: `days`, `from`, `to`, `includeItemTypes`, `timeZone`, `utcOffsetMinutes`, `userId` *(Admin)* |
| `GET` | `/SchildiWatchtime/TopItems` | Meistgesehene/-gehörte Titel im Zeitraum (mit Episoden→Serien- und Audio→Album-Rollup). Query: `days`, `limit`, `includeItemTypes`, `rollupSeries`, `rollupAlbums`, `userId` *(Admin)* |
| `GET` | `/SchildiWatchtime/History` | Paginierter Wiedergabeverlauf (nur sichtbare Items). Query: `startIndex`, `limit`, `days`, `includeItemTypes`, `userId` *(Admin)* |
| `DELETE` | `/SchildiWatchtime/History` | Eigenen Verlauf (oder als Admin den eines anderen Nutzers) löschen. Query: `onlyBackfill`, `userId` *(Admin)* |
| `GET` | `/SchildiWatchtime/Preferences` | Eigene effektive Tracking-Einstellung abrufen |
| `PUT` | `/SchildiWatchtime/Preferences` | Eigene Tracking-Einstellung ändern (`{"TrackingEnabled": false}` oder `null` für Server-Standard) |

### Beispiel: Bildschirmzeit der letzten 30 Tage (`GET /SchildiWatchtime/Report?days=30`)

```bash
curl -H 'Authorization: MediaBrowser Token="TOKEN"' \
  "https://jellyfin.example.com/SchildiWatchtime/Report?days=30"
```

---

## Tests ausführen

```bash
dotnet test ../SchildiPlugins.sln
```
