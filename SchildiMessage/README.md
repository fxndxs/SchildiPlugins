# SchildiMessage (`Jellyfin.Plugin.SchildiMessage`)

Ein schlankes Plugin für **Jellyfin 12.4 (.NET 10)**, mit dem Benutzer auf demselben Server einander Medien-Empfehlungen (Filme, Serien, Staffeln, Folgen, Bücher, Musik usw.) samt persönlicher Nachricht, Spoiler-Schutz und optionalem Start-Zeitstempel schicken sowie datenschutzfreundliche Kurz-Links & QR-Code-Bridges unter `/SchildiMessage/...` erstellen können.

> Dieses Plugin wurde mit Unterstützung von **Gemini 4** entwickelt.

---

## Funktionsumfang & unterstützte Clients

- **Direkte Medien-Empfehlungen auf dem Server:** Empfehlungen an einen oder mehrere Nutzer auf demselben Jellyfin-Server senden – mit optionalen Worten, Spoiler-Markierung und optionaler Startposition (`StartPositionTicks`).
- **Native Live-Benachrichtigungen:** Sendet über Jellyfins natives `ISessionManager.SendGeneralCommand` (`DisplayMessage`) sofortige Hinweise an aktive Sitzungen des Empfängers (kompatibel mit Schildi iOS/iPadOS/macOS/tvOS, Jellyfin Web, Swiftfin …).
- **Kurz-Links & QR-Code-Bridge (`/SchildiMessage/s/{code}`):** Kompakte, klickbare HTTPS-Links (ideal für WhatsApp, iMessage, Mail & QR-Codes) mit mobiler Bridge-Seite (*„In Schildi öffnen“* / *„In Jellyfin Web öffnen“*).
- **Datenschutz & Jugendschutz by Design:**
  - Die anonyme Bridge-Seite `/SchildiMessage/s/{code}` gibt **keine** Titel, Poster, Absender oder Nachrichten ohne Anmeldung preis.
  - Sowohl beim Senden als auch beim Öffnen prüft der Server streng über Jellyfins `ILibraryManager.GetItemById<BaseItem>(itemId, user)` Bibliotheksfreigaben und Altersbeschränkungen.
- **Privatsphäre pro Nutzer:** Jeder Nutzer kann (sofern vom Admin erlaubt) über `PUT /SchildiMessage/Preferences` den Empfang von Empfehlungen oder Live-Hinweisen individuell abschalten.
- **Automatisches Aufräumen:** Native `IScheduledTask` (`SchildiMessageMaintenance`) bereinigt täglich abgelaufene Share-Links und alte Nachrichten.

---

## Architektur-Prinzip: Maximale Nutzung nativer Jellyfin-APIs

- **Authentifizierung & Rechte:** `[Authorize]` + `IAuthorizationContext`, `IUserManager` (`PermissionKind.IsAdministrator`, `IsDisabled`, `IsHidden`), Avatare nativ über `/UserImage?userId={userId}&tag={primaryImageTag}`.
- **Server-Identität & Bibliothek:** `IServerApplicationHost` (`SystemId`, `FriendlyName`), `ILibraryManager.GetItemById<BaseItem>(itemId, user)` für strikte Sichtbarkeits- & Jugendschutzprüfung.
- **Live-Signale & Wartung:** `ISessionManager.SendGeneralCommand` (`GeneralCommandType.DisplayMessage`) und `IScheduledTask`.
- **Zero-Dependency:** Eine einzige DLL (`Jellyfin.Plugin.SchildiMessage.dll`). Persistente Daten liegen atomar als JSON (`messages.json`, `shares.json`, `preferences.json`) in Jellyfins offiziellem `DataFolderPath`.

---

## Installation auf Jellyfin 12.4

### Option A: Über das gemeinsame `SchildiPlugins`-Repository *(empfohlen)*

1. Im Jellyfin-Dashboard zu **Plugins → Repositories → `+`** gehen.
2. Name: `SchildiPlugins`
3. Repository-URL:
   ```text
   https://raw.githubusercontent.com/fxndxs/SchildiPlugins/main/manifest.json
   ```
4. Im Tab **Katalog** unter **General** das Plugin **SchildiMessage** installieren und Jellyfin neu starten.

### Option B: Manuelle Installation (lokaler Build)

```bash
./scripts/package-plugin.sh SchildiMessage
```

Den entstandenen Ordner `dist/SchildiMessage_1.0.0.0/` in das Jellyfin-`plugins/`-Verzeichnis kopieren und Jellyfin neu starten.

---

## REST-API Referenz (`/SchildiMessage/...`)

Alle API-Endpunkte (außer der anonymen HTML-Bridge `/SchildiMessage/s/{code}`) erfordern reguläre Jellyfin-Authentifizierung (`Authorization: MediaBrowser Token="..."`) und nutzen Jellyfins globalen JSON-Serializer.

| Methode | Route | Beschreibung |
|---|---|---|
| `GET` | `/SchildiMessage/Info` | Plugin-Erkennung, `ServerId`, `ServerName`, `PublicBaseUrl` & aktive Feature-Flags |
| `GET` | `/SchildiMessage/Recipients` | Erreichbare Empfänger auf dem Server (optional `?itemId={guid}` prüft Item-Zugriff pro Nutzer) |
| `POST` | `/SchildiMessage/Messages` | Empfehlung an 1..N Nutzer senden (`ItemId`, `RecipientUserIds`, optional `Text`, `IsSpoiler`, `StartPositionTicks`) |
| `GET` | `/SchildiMessage/Messages/Inbox` | Eigener Posteingang (`?unreadOnly=`, `?startIndex=`, `?limit=`) inkl. `UnreadCount` |
| `GET` | `/SchildiMessage/Messages/Sent` | Selbst verschickte Empfehlungen |
| `POST` | `/SchildiMessage/Messages/{messageId}/Read` | Einzelne Empfehlung als gelesen markieren |
| `POST` | `/SchildiMessage/Messages/ReadAll` | Alle ungelesenen Empfehlungen als gelesen markieren |
| `DELETE` | `/SchildiMessage/Messages/{messageId}` | Als Empfänger aus dem Posteingang entfernen; als Absender/Admin komplett zurückziehen |
| `POST` | `/SchildiMessage/Shares` | Kurz-Share-Link anlegen (`ItemId`, optional `Text`, `IsSpoiler`, `StartPositionTicks`, `ExpiresInDays`) |
| `GET` | `/SchildiMessage/Shares` | Eigene aktive Share-Links auflisten |
| `GET` | `/SchildiMessage/Shares/{code}` | Share-Link authentifiziert auflösen (prüft Ablauf & Item-Zugriff) |
| `DELETE` | `/SchildiMessage/Shares/{code}` | Eigenen Share-Link (oder als Admin jeden) widerrufen |
| `GET` | `/SchildiMessage/s/{code}` | *(Anonym, HTML)* Datenschutzfreundliche Bridge-Seite („In Schildi öffnen“ / „In Jellyfin Web öffnen“) |
| `GET` / `PUT` | `/SchildiMessage/Preferences` | Eigene Privatsphäre-Einstellungen (`AcceptMessages`, `ReceiveLiveNotifications`) |

---

## Tests ausführen

```bash
dotnet test ../SchildiPlugins.sln
```
