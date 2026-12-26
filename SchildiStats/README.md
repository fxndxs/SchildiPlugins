<img src="icon.png" width="72" height="72" align="right" alt="SchildiStats Icon" />

# SchildiStats

[![Jellyfin](https://img.shields.io/badge/Jellyfin-12.4%2B-00A4DC?style=flat-square&logo=jellyfin&logoColor=white)](https://jellyfin.org)
[![Version](https://img.shields.io/badge/Version-2.8.0-2EA043?style=flat-square)](../manifest.json)
[![Route](https://img.shields.io/badge/API-%2FSchildiStats-F59E0B?style=flat-square)](#wichtige-endpunkte)

Statistik-, Bildschirmzeit-, Lesezeit- und Wrapped-Plugin für Jellyfin-Server (GUID `4b9e2d7c-6a1f-4c83-9e24-7d5a8b1c3f60`).

[← Zurück zur Übersicht](../README.md)

---

## ✨ Funktionen

- **Live-Wiedergabezeit & Lesezeit:** Erfasst unpausierte Wiedergabe über Jellyfins `ISessionManager` (inkl. Mitternachts-Aufteilung und Co-Watching) sowie E-Book-Lesezeit aus `SchildiBooks`.
- **Detaillierte Berichte:** Tagesverläufe, Aufschlüsselung nach Filmen, Serien, Audio und Büchern, Top-Titel, Verlauf und aktive Serien-Streaks.
- **Schildi Wrapped:** Jahres- und Monatsrückblick mit Top-Titeln, Top-Genres, persönlichem Chronotyp (z. B. *Abend-Cineast* / *Nachteule*), Binge-Rekordtag, Streaks und Meilensteinen – dazu Bestenlisten je Medienart (Filme, Serien, Songs, Interpreten, Alben, Bücher), Zeit je Monat und die Zahl verschiedener Titel, Songs und Interpreten für die Wrapped-Story der Apps. Mit `media=video|music|books` gibt es den Rückblick nur für eine Medienart (je Schildi-App einer); `MediaSeconds` nennt immer die Zeit aller drei, damit ein Rückblick auf die anderen verweisen kann.
- **Freiwillige Bestenliste (Opt-in):** Zeigt ausschließlich Nutzer an, die in ihren eigenen Einstellungen aktiv zugestimmt haben.
- **Optionale Tages-Zeitkontingente:** Konfigurierbare tägliche Minuten-Limits je Konto (z. B. für Kinderprofile) inkl. `+15 Min.`-Admin-Bonus.

---

## 🔌 Wichtige Endpunkte

| Methode | Route | Beschreibung |
| :--- | :--- | :--- |
| `GET` | `/SchildiStats/Info` | Plugin-Status, aktive Module & Admin-Flag |
| `GET` / `PUT` | `/SchildiStats/Preferences` | Opt-out für Tracking & Opt-in für Bestenliste |
| `GET` | `/SchildiStats/Report` · `/TopItems` · `/History` | Bildschirmzeit-Berichte, Top-Titel & Verlauf |
| `GET` | `/SchildiStats/Trending?days=30` | „Derzeit beliebt“: Filme und Serien aller Nutzer nach Wiedergabezeit (anonyme Summen, nur sichtbare Titel) |
| `POST` | `/SchildiStats/ReadingSession` | E-Book-Lesezeit aus `SchildiBooks` melden |
| `GET` | `/SchildiStats/Wrapped` | Jahres- oder Monatsrückblick generieren (optional `media=video\|music\|books`) |
| `GET` | `/SchildiStats/Buddy` | Wer im Jahr am ähnlichsten geschaut hat – nur unter Nutzern der Bestenliste, sonst 404 (optional `year`, `media`) |
| `GET` | `/SchildiStats/ServerYear` | Anonymer Gemeinschaftsrückblick aller Nutzer der Bestenliste (ab zwei Beteiligten, sonst 404; optional `year`, `media`) |
| `GET` | `/SchildiStats/Leaderboard` | Freiwillige Server-Bestenliste |
| `POST` | `/SchildiStats/Import/PlaybackReporting` | Admin: Verlauf aus dem offiziellen Playback-Reporting-Plugin übernehmen (Knopf in den Plugin-Einstellungen, wiederholbar ohne Doppelzählung) |
| `POST` | `/SchildiStats/Import/JellyfinPlayed` | Admin: älteren Verlauf aus Jellyfins Gesehen-Status schätzen (je Titel eine Sichtung, endend am Datum der letzten Wiedergabe; in Massen Abgehaktes bleibt draußen; nur vor dem ersten SchildiStats-Eintrag; ein neuer Lauf ersetzt die alte Schätzung) |
| `GET` | `/SchildiStats/Export` | Admin: alle SchildiStats-Daten als JSON-Datei herunterladen |
| `POST` | `/SchildiStats/Import/File` | Admin: alle SchildiStats-Daten durch einen Export ersetzen (Body = Datei; alter Stand bleibt als `stats.json.before-restore`) |
| `GET` / `PUT` / `POST` | `/SchildiStats/Quota` · `/Quotas/{userId}` · `/Bonus` | Tageskontingente prüfen, setzen & Bonusminuten vergeben |
