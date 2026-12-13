# SchildiConnect (Jellyfin 12.4 / .NET 10)

Einheitlicher Kommunikations- und Interaktions-Hub für Jellyfin-Server (Nachfolger von `SchildiMessage`, stabile GUID `9c7a3e51-2b4d-4e86-a1f9-6d2c8e4b7a30`, Route `/SchildiConnect/...`).

## Module
- **Direktnachrichten & Reaktionen:** Medien-Empfehlungen an Server-Nutzer mit persönlicher Notiz, Spoiler-Schutz, optionalem Start-Zeitstempel, nativen `ISessionManager`-Live-Hinweisen und Quick-Reactions (`Watched`, `Watchlisted`, `Thanks`, `Reply`).
- **Kurz-Links & QR-Code-Bridges:** Datenschutzfreundliche HTML-Seiten unter `/SchildiConnect/s/{code}` (Medien-Share) und `/SchildiConnect/v/{code}` (Filmabend-Abstimmung) ohne Preisgabe privater Metadaten.
- **Filmabend-Abstimmung & Match-Finder:** Live-Abstimmungen (manuelle oder auto-gefilterte Kandidaten mit Rechte-/Ungesehen-Prüfung für alle Teilnehmer) sowie asynchroner Swipe-Match-Finder.
- **Desk (Problem melden, Mini-Wünsche, Pinnwand):** Technische Wiedergabe-/Datei-Fehlermeldungen, optionale Medienwünsche mit Auto-Erfüllung via `ILibraryManager.ItemAdded` und zeitgesteuerte Admin-Ankündigungen.
- **Neuheiten-Radar:** ID-basierte Abos (Serie, Person, Künstler, Autor, Genre) + Auto-Tracking geschauter Serien mit 30-Minuten-Bündelung und optionalem Webhook/`ntfy`-Ausgang.
