# SchildiStats (Jellyfin 12.4 / .NET 10)

Statistik-, Bildschirmzeit- und Lesezeit-Plugin für Jellyfin (Nachfolger von `SchildiWatchtime`, stabile GUID `4b9e2d7c-6a1f-4c83-9e24-7d5a8b1c3f60`, Route `/SchildiStats/...`).

## Module
- **Live-Tracking & Berichte:** Erfasst unpausierte Wiedergabezeit über `ISessionManager` (inkl. Mitternachts-Split & Co-Watching) sowie E-Book-Lesezeit aus `SchildiBooks` (`POST /SchildiStats/ReadingSession`).
- **Schildi Wrapped:** Jahres- und Monatsrückblick (`/SchildiStats/Wrapped`) mit Top-Titeln, Top-Genres, Chronotyp („Nachteule“), Binge-Rekord, Streaks und Meilensteinen.
- **Opt-in-Bestenliste:** Datenschutzfreundliche Server-Bestenliste (`/SchildiStats/Leaderboard`), nur für aktiv zugestimmte Nutzer.
- **Tages-Zeitkontingente:** Optionale Minuten-Limits je Konto inkl. Admin-Bonus („+15 Min. freigeben“) mit `ISessionManager`-Hinweis.
