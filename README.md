# SchildiPlugins — Vier-Säulen-Suite (Jellyfin 12.4 / .NET 10, vorbereitet für 13.0)

Gemeinsames Plugin-Repository für alle vier **Schildi-Plugins** für **Jellyfin 12.4 (.NET 10)** – modular, Zero-Dependency und über `Directory.Build.props` zentral auf das kommende **Jellyfin 13.0** (ID-basiertes Linking, keine `[Obsolete]`-APIs, zentrale TargetFramework-/NuGet-Steuerung) vorbereitet.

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

## Die vier Säulen

| Plugin | API-Route | Beschreibung | Dokumentation |
|---|---|---|---|
| **SchildiConnect** | `/SchildiConnect/...` | Direkte Empfehlungen (+ Reaktionen), Kurz-/QR-Links (`/s/{code}`, `/v/{code}`), Filmabend-Abstimmung & Match-Finder, Problem melden, Mini-Wünsche (mit `ItemAdded`-Auto-Erfüllung), Admin-Pinnwand & gebündelter Neuheiten-Radar. | [SchildiConnect/README.md](SchildiConnect/README.md) |
| **SchildiSocial** | `/SchildiSocial/...` | Geteilte native Favoriten/Likes, Server-Beliebtheit (inkl. gestreamter Stunden), Spoiler-Kommentare, Szenen-Momente (Kaleidescape, Heimkino-Demos, Post-Credits-Warnung), Kapitel-Overlays & SchildiBooks Buchclub-Zitate. | [SchildiSocial/README.md](SchildiSocial/README.md) |
| **SchildiStats** | `/SchildiStats/...` | Live-Bildschirmzeit (`ISessionManager`), SchildiBooks-Lesezeit, Jahres-/Monats-**Wrapped** (Genres, Chronotyp, Streaks, Meilensteine), Opt-in-Bestenliste & optionale Tages-Zeitkontingente inkl. Admin-Bonus. | [SchildiStats/README.md](SchildiStats/README.md) |
| **SchildiLibrary** | `/SchildiLibrary/...` | Eigene Watchlist („Später schauen“, Auto-Entfernen nach Wiedergabe), synchronisierte & teilbare In-Universum-Timelines (auch Apple TV), kollaborative & dynamische Smart-Listen, SchildiBooks-Markierungen-Sync (+ Markdown-Export) & Konto-Namespace-Sync. | [SchildiLibrary/README.md](SchildiLibrary/README.md) |

---

## Jellyfin 12.4 & Vorbereitung auf Jellyfin 13.0

- **Zentrales Target in `Directory.Build.props`:** `<SchildiTargetFramework>` (`net10.0`) und `<JellyfinPackageVersion>` (`12.4.0`) gelten für alle 4 Plugins & 4 Testprojekte. Beim Erscheinen von Jellyfin 13.0 reicht ein zentraler Override (`-p:JellyfinPackageVersion=13.0.0 -p:SchildiTargetFramework=net11.0`).
- **Zukunftssichere API-Nutzung:** Keine `[Obsolete]`-Member, `IUserManager.GetUsers()`, `IUserDataManager.GetUserDataBatch(...)`, ID-basierte Entitäts-Abos (`Guid TargetId`, passend zu Jellyfin-13-Credits/People-Refactor), reine öffentliche `BaseItem`-Verträge ohne Musik-/EF-Interna.

---

## Entwicklung, Tests & Releases

```bash
# Alle 4 Plugins bauen & testen
dotnet test SchildiPlugins.sln -c Release

# Alle 4 Plugins lokal paketieren
./scripts/package-plugin.sh all
```

### Releases per Git-Tag
- `schildiconnect-v2.0.0`
- `schildisocial-v2.0.0`
- `schildistats-v2.0.0`
- `schildilibrary-v1.0.0`
