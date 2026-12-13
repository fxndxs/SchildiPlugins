# SchildiLibrary (Jellyfin 12.4 / .NET 10)

Persönliche Mediathek-, Listen- und Sync-Ergänzung für Jellyfin (GUID `7e2d9c4a-5b81-4f32-9a6e-1c4f8d2b6e90`, Route `/SchildiLibrary/...`).

## Module
- **Eigene Watchlist („Später schauen“):** Sauber getrennt von Favoriten, mit optionalem Auto-Entfernen sobald ein Titel als gesehen markiert wird (`IUserDataManager.UserDataSaved`).
- **Synchronisierte & teilbare Timelines:** Voll kompatibel zu Schildis In-Universum-Timelines (MCU, Star Wars usw.) inkl. `universeTime`, Reihenfolge, TMDB-Auflösung (auch für noch fehlende Titel) und Live-Fortschritt – synchron auf iOS, iPadOS, macOS **und Apple TV**.
- **Kollaborative & dynamische Smart-Listen:** Private, geteilte oder gemeinsam bearbeitbare Listen sowie regelbasierte Smart-Listen für Filme, Serien, Musik und Bücher.
- **Konto-Sync ohne Apple-ID-Zwang:** Conflict-free Tombstone-CRDT-Sync für `SchildiBooks`-Markierungen & -Notizen inkl. Markdown-Export sowie generischer Profil-Namespace-Sync (`trackMemory`, `homeLayout`, `musicPresets`).
