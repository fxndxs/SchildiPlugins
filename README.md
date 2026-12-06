# Jellyfin.Plugin.SchildiRating (Jellyfin 12.4)

Ein schlankes Plugin für **Jellyfin 12.4 (.NET 10)**, das **native Jellyfin-Favoriten (Herzchen)** und **native Likes/Dislikes** zwischen den Nutzern eines Servers teilt (*„User X gefällt das auch“*) und zusätzlich **Benutzer-Kommentare** pro Item über eine saubere REST-API bereitstellt.

---

## Architektur-Prinzip: Maximale Nutzung nativer Jellyfin-APIs

- **Favoriten & Likes werden nicht dupliziert:** Clients setzen/entfernen Favoriten und Likes weiterhin direkt über Jellyfins Standard-APIs:
  - Favorit: `POST /UserFavoriteItems/{itemId}` / `DELETE /UserFavoriteItems/{itemId}`
  - Like/Dislike: `POST /UserItems/{itemId}/Rating?likes=true|false` / `DELETE /UserItems/{itemId}/Rating`
- **Lesen über native Manager:** Das Plugin liest diese Daten direkt über Jellyfins `IUserDataManager.GetUserData(...)`, `IUserDataManager.GetUserDataBatch(...)` und `ILibraryManager.GetItemList(...)` (`IsFavorite` / `IsLiked`).
- **Native Authentifizierung & Zugriffsrechte:**
  - Standard-Jellyfin-Auth (`[Authorize]` + `IAuthorizationContext`).
  - Item-Zugriffsprüfung über `ILibraryManager.GetItemById<BaseItem>(itemId, currentUser)` und `InternalItemsQuery(currentUser)` — Nutzer sehen niemals Reaktionen oder Kommentare zu Items, auf die sie keinen Zugriff haben (z. B. Jugendschutz oder gesperrte Bibliotheken).
  - Admin-Moderation nutzt Jellyfins `PermissionKind.IsAdministrator`.
  - Avatare liefern `PrimaryImageTag` aus `IUserManager.GetUserDto(...)` — Clients laden Avatare direkt über `/Users/{userId}/Images/Primary?tag={primaryImageTag}`.
- **Keine Laufzeit-Abhängigkeiten:** Eine einzige DLL (`Jellyfin.Plugin.SchildiRating.dll`). Nur Kommentare (`comments.json`) und optionale Nutzer-Privacy-Overrides (`preferences.json`) werden atomar in Jellyfins offiziellem Plugin-Datenordner (`DataFolderPath`) gespeichert.

---

## Build & Installation auf Jellyfin 12.4

### Option A: Installation über ein eigenes GitHub-Repository *(empfohlen — inkl. Auto-Updates)*

Das Projekt enthält bereits [manifest.json](manifest.json) und den fertigen GitHub-Actions-Workflow [.github/workflows/release.yml](.github/workflows/release.yml).

1. **In Jellyfin eintragen:**
   - Im Jellyfin-Dashboard zu **Plugins → Repositories → `+`** gehen.
   - Als Repository-URL eintragen:
     ```
     https://raw.githubusercontent.com/fxndxs/SchildiRating/main/manifest.json
     ```
   - Im Tab **Katalog** nach **SchildiRating** suchen, installieren und Jellyfin neu starten.
2. **Neue Versionen veröffentlichen:**
   - Einfach einen neuen Git-Tag pushen (z. B. `git tag v1.1.0 && git push origin v1.1.0`) oder im Repo unter **Actions → Release Jellyfin Plugin → Run workflow** auslösen.
   - Der Workflow baut automatisch das .NET-10-Plugin, führt alle Tests aus, erstellt das GitHub Release mit `SchildiRating_<Version>.zip` und aktualisiert `manifest.json` inkl. MD5-Prüfsumme auf `main`.

### Option B: Manuelle Installation (lokaler Build)

```bash
chmod +x package.sh
./package.sh
```

Dadurch entstehen `dist/SchildiRating_1.0.0.0/` (DLL + `meta.json`) und `dist/SchildiRating_1.0.0.0.zip`.

1. Den Ordner `dist/SchildiRating_1.0.0.0/` in das `plugins/`-Verzeichnis deines Jellyfin-Servers kopieren (z. B. `/config/data/plugins/SchildiRating_1.0.0.0/` bei Docker oder `/var/lib/jellyfin/plugins/SchildiRating_1.0.0.0/` unter Linux).
2. Jellyfin-Server neu starten.
3. Im Jellyfin-Dashboard unter **Plugins → SchildiRating** die gewünschten Standard-Einstellungen prüfen.

---

## REST-API Referenz (`/SchildiRating/...`)

### Authentifizierung & JSON-Format (Jellyfin 12.4)

- **Auth-Header:** Alle Endpunkte erfordern reguläre Jellyfin-Authentifizierung:
  ```
  Authorization: MediaBrowser Token="DEIN_ACCESS_TOKEN"
  ```
  *(Bei Aufrufen mit Server-API-Key ohne gebundene User-Session kann optional `?userId={guid}` übergeben werden.)*
- **JSON-Casing:** Das Plugin nutzt Jellyfins globalen JSON-Serializer:
  - Standardmäßig **PascalCase** (wie die übrige Jellyfin-API, z. B. `FavoritedBy`, `PositiveUserCount`).
  - Mit Header `Accept: application/json; profile="CamelCase"` liefert Jellyfin automatisch **camelCase**.
- **GUID-Format:** Sowohl Jellyfins 32-Zeichen-Hex-Format ohne Bindestriche als auch Standard-UUIDs mit Bindestrichen werden akzeptiert.

---

### Endpunkte im Überblick

| Methode | Route | Beschreibung |
|---|---|---|
| `GET` | `/SchildiRating/Info` | Plugin-Erkennung & aktive Feature-Flags |
| `GET` | `/SchildiRating/Items/{itemId}` | Favoriten, Likes, Dislikes, kombinierte Reaktionen & Kommentare für ein Item |
| `POST` | `/SchildiRating/Items/Batch` | Batch-Abfrage für bis zu 100 Items (nutzt nativ `GetUserDataBatch`) |
| `GET` | `/SchildiRating/Items/Popular` | Beliebteste Items auf dem Server (nach nativen Favoriten & Likes) |
| `GET` | `/SchildiRating/Items/{itemId}/Comments` | Kommentare eines Items abrufen |
| `POST` | `/SchildiRating/Items/{itemId}/Comments` | Neuen Kommentar zu einem Item schreiben |
| `PUT` | `/SchildiRating/Comments/{commentId}` | Eigenen Kommentar bearbeiten |
| `DELETE` | `/SchildiRating/Comments/{commentId}` | Eigenen Kommentar (oder als Admin jeden Kommentar) löschen |
| `GET` | `/SchildiRating/Comments/Recent` | Neueste Kommentare auf dem Server (nur sichtbare Items) |
| `GET` | `/SchildiRating/Preferences` | Eigene effektive Privatsphäre-Einstellungen abrufen |
| `PUT` | `/SchildiRating/Preferences` | Eigene Privatsphäre-Einstellungen ändern (Opt-in / Opt-out) |

---

### Beispiele

#### 1. Plugin erkennen (`GET /SchildiRating/Info`)
```bash
curl -H 'Authorization: MediaBrowser Token="TOKEN"' \
  https://jellyfin.example.com/SchildiRating/Info
```

#### 2. „User X gefällt das auch“ + Kommentare für einen Film (`GET /SchildiRating/Items/{itemId}`)
Query-Parameter:
- `includeSelf` (`bool`, Standard `false` — so erhältst du direkt nur die *anderen* Nutzer!)
- `sort` (`newest` | `oldest`, Standard `newest`)

```bash
curl -H 'Authorization: MediaBrowser Token="TOKEN"' \
  "https://jellyfin.example.com/SchildiRating/Items/5f1c2e3a4b5c6d7e8f9a0b1c2d3e4f50?includeSelf=false"
```

Antwort (schematisch):
```json
{
  "ItemId": "5f1c2e3a4b5c6d7e8f9a0b1c2d3e4f50",
  "FavoritedBy": [
    { "UserId": "...", "UserName": "Lisa", "PrimaryImageTag": "a1b2c3..." }
  ],
  "LikedBy": [
    { "UserId": "...", "UserName": "Lisa", "PrimaryImageTag": "a1b2c3..." },
    { "UserId": "...", "UserName": "Max", "PrimaryImageTag": null }
  ],
  "DislikedBy": [],
  "Reactions": [
    { "UserId": "...", "UserName": "Lisa", "PrimaryImageTag": "a1b2c3...", "IsFavorite": true, "Likes": true },
    { "UserId": "...", "UserName": "Max", "PrimaryImageTag": null, "IsFavorite": false, "Likes": true }
  ],
  "Comments": [
    {
      "Id": "...",
      "ItemId": "5f1c2e3a4b5c6d7e8f9a0b1c2d3e4f50",
      "UserId": "...",
      "UserName": "Lisa",
      "PrimaryImageTag": "a1b2c3...",
      "Text": "Mega Soundtrack!",
      "IsSpoiler": false,
      "CreatedAtUtc": "2026-12-06T14:30:00Z",
      "UpdatedAtUtc": null,
      "IsOwnComment": false,
      "CanEdit": false,
      "CanDelete": false
    }
  ],
  "Counts": {
    "FavoriteCount": 1,
    "LikeCount": 2,
    "DislikeCount": 0,
    "PositiveUserCount": 2,
    "CommentCount": 1
  }
}
```

> **Tipp für Clients:** Mit `Reactions` (dedupliziert pro Nutzer) und `Counts.PositiveUserCount` lässt sich direkt *„Lisa und Max gefällt das auch“* bzw. *„Lisa und 3 weiteren gefällt das auch“* anzeigen, ohne dass ein Nutzer doppelt gezählt wird, wenn er sowohl Herz als auch Daumen-hoch gesetzt hat.

#### 3. Batch-Abfrage für Poster-Listen / Home-Screen (`POST /SchildiRating/Items/Batch`)
```bash
curl -X POST \
  -H 'Authorization: MediaBrowser Token="TOKEN"' \
  -H 'Content-Type: application/json' \
  -d '{
    "ItemIds": ["5f1c2e3a4b5c6d7e8f9a0b1c2d3e4f50", "1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d"],
    "IncludeSelf": false,
    "IncludeComments": false
  }' \
  https://jellyfin.example.com/SchildiRating/Items/Batch
```

#### 4. Kommentar schreiben, bearbeiten, löschen
```bash
# Erstellen (201 Created)
curl -X POST \
  -H 'Authorization: MediaBrowser Token="TOKEN"' \
  -H 'Content-Type: application/json' \
  -d '{"Text": "Unbedingt bis nach dem Abspann schauen!", "IsSpoiler": true}' \
  https://jellyfin.example.com/SchildiRating/Items/5f1c2e3a4b5c6d7e8f9a0b1c2d3e4f50/Comments

# Bearbeiten (200 OK, nur eigener Kommentar)
curl -X PUT \
  -H 'Authorization: MediaBrowser Token="TOKEN"' \
  -H 'Content-Type: application/json' \
  -d '{"Text": "Aktualisierter Kommentar", "IsSpoiler": false}' \
  https://jellyfin.example.com/SchildiRating/Comments/{commentId}

# Löschen (204 No Content, eigener Kommentar oder Admin)
curl -X DELETE \
  -H 'Authorization: MediaBrowser Token="TOKEN"' \
  https://jellyfin.example.com/SchildiRating/Comments/{commentId}
```

#### 5. Beliebte Items & Neueste Kommentare
```bash
# Beliebte Filme & Serien auf dem Server
curl -H 'Authorization: MediaBrowser Token="TOKEN"' \
  "https://jellyfin.example.com/SchildiRating/Items/Popular?limit=20&includeItemTypes=Movie,Series"

# Neueste Kommentare auf dem Server
curl -H 'Authorization: MediaBrowser Token="TOKEN"' \
  "https://jellyfin.example.com/SchildiRating/Comments/Recent?limit=20"
```

#### 6. Eigene Privatsphäre-Einstellungen (`GET` / `PUT /SchildiRating/Preferences`)
```bash
# Eigene Favoriten privat halten, Likes weiter teilen (null = Server-Standard nutzen)
curl -X PUT \
  -H 'Authorization: MediaBrowser Token="TOKEN"' \
  -H 'Content-Type: application/json' \
  -d '{"ShareFavorites": false, "ShareLikes": true, "ShareDislikes": null}' \
  https://jellyfin.example.com/SchildiRating/Preferences
```

---

## Tests ausführen

```bash
dotnet test SchildiRating.sln
```

---

## Spätere Erweiterung fürs Jellyfin Web-UI

Die gesamte Geschäftslogik (`ISocialService`) und API (`/SchildiRating/...`) ist komplett entkoppelt. Für eine spätere Web-UI-Integration reicht ein kleines Client-Skript (z. B. über ein weiteres `IHasWebPages`-Asset oder das Jellyfin-File-Transformation-Plugin), das `ApiClient.fetch({ url: ApiClient.getUrl('SchildiRating/Items/' + itemId) })` aufruft.
