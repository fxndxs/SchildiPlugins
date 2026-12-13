# SchildiPlugins (Jellyfin 12.4 / .NET 10)

Gemeinsames Plugin-Repository für alle **Schildi-Plugins** für **Jellyfin 12.4 (.NET 10)**. Mit einem einzigen Repository-Link im Jellyfin-Dashboard lassen sich alle Plugins gemeinsam installieren und automatisch aktuell halten.

> Entwickelt von [fxndxs](https://github.com/fxndxs) mit Unterstützung von **Gemini 4**.

---

## Ein-Link-Installation in Jellyfin

1. Im Jellyfin-Dashboard zu **Plugins → Repositories → `+`** gehen.
2. Name: `SchildiPlugins`
3. Repository-URL:
   ```text
   https://raw.githubusercontent.com/fxndxs/SchildiPlugins/main/manifest.json
   ```
4. Im Tab **Katalog** unter **General** die gewünschten Plugins installieren und Jellyfin neu starten.

---

## Enthaltene Plugins

| Plugin | API-Route | Beschreibung | Dokumentation |
|---|---|---|---|
| **SchildiRating** | `/SchildiRating/...` | Teilt native Jellyfin-Favoriten (Herzchen), Likes/Dislikes, Beliebtheit (inkl. gestreamter Stunden) und Benutzer-Kommentare mit Spoiler-Schutz innerhalb deines Servers. | [SchildiRating/README.md](SchildiRating/README.md) |
| **SchildiWatchtime** | `/SchildiWatchtime/...` | Erfasst aktive Wiedergabezeit live über Jellyfins native `ISessionManager`-Events (inkl. Pausen-, Mitternachts-, Multi-User- & Absturz-Handling) und liefert Bildschirmzeit-Berichte, Top-Titel, Verlauf, Privatsphäre und optionalen nativen Backfill. | [SchildiWatchtime/README.md](SchildiWatchtime/README.md) |
| **SchildiMessage** | `/SchildiMessage/...` | Sendet Medien-Empfehlungen (mit persönlichen Worten, Spoiler-Schutz & optionalem Zeitstempel) an andere Nutzer auf dem Server inkl. nativer Live-Hinweise (`ISessionManager`) und erzeugt datenschutzfreundliche Kurz-Links & QR-Code-Bridges (`/SchildiMessage/s/{code}`). | [SchildiMessage/README.md](SchildiMessage/README.md) |

---

## Architektur-Prinzipien

- **Maximale Nutzung nativer Jellyfin-APIs:** Authentifizierung (`IAuthorizationContext`), Benutzer & Rechte (`IUserManager`, `PermissionKind`), Bibliothek & Jugendschutz (`ILibraryManager`, `InternalItemsQuery`), `IUserDataManager`, Live-Sessions (`ISessionManager` + `IHostedService`) und geplante Aufgaben (`IScheduledTask`).
- **Zero-Dependency:** Jedes Plugin besteht aus genau einer eigenen DLL ohne externe Datenbank- oder Laufzeit-Abhängigkeiten. Persistente Daten liegen atomar als JSON in Jellyfins offiziellem `DataFolderPath`.
- **Unabhängige Versionierung:** Alle Plugins haben eigene stabile GUIDs, eigene `build.yaml`-Dateien und können über Git-Tags unabhängig voneinander veröffentlicht werden.

---

## Entwicklung, Tests & Releases

Voraussetzung: **.NET 10 SDK**.

```bash
# Alle Plugins bauen & testen
dotnet test SchildiPlugins.sln

# Einzelnes Plugin oder alle lokal paketieren (erzeugt dist/<Plugin>_<Version>.zip)
./scripts/package-plugin.sh SchildiRating
./scripts/package-plugin.sh SchildiWatchtime
./scripts/package-plugin.sh SchildiMessage
./scripts/package-plugin.sh all
```

### Neue Plugin-Version veröffentlichen

- **SchildiRating:** `git tag schildirating-v1.2.0 && git push origin schildirating-v1.2.0`
- **SchildiWatchtime:** `git tag schildiwatchtime-v1.0.0 && git push origin schildiwatchtime-v1.0.0`
- **SchildiMessage:** `git tag schildimessage-v1.0.0 && git push origin schildimessage-v1.0.0`
- Alternativ manuell unter **GitHub → Actions → Release Jellyfin Plugin → Run workflow** (`SchildiRating`, `SchildiWatchtime`, `SchildiMessage` oder `all`).

Der Workflow führt alle Tests der Solution aus, baut das jeweilige Release-ZIP inkl. `meta.json` & MD5-Prüfsumme, legt das GitHub Release an und aktualisiert automatisch den passenden Eintrag im gemeinsamen [manifest.json](manifest.json).
