<img src="icon.png" width="72" height="72" align="right" alt="SchildiSocial Icon" />

# SchildiSocial

[![Jellyfin](https://img.shields.io/badge/Jellyfin-12.4%2B-00A4DC?style=flat-square&logo=jellyfin&logoColor=white)](https://jellyfin.org)
[![Version](https://img.shields.io/badge/Version-2.0.1-2EA043?style=flat-square)](../manifest.json)
[![Route](https://img.shields.io/badge/API-%2FSchildiSocial-EC4899?style=flat-square)](#wichtige-endpunkte)

Gemeinschafts- und Kuratierungs-Plugin für Jellyfin-Server (GUID `8f3c6a1b-4d2e-4f91-a7b5-3e1c9d8f4a20`).

[← Zurück zur Übersicht](../README.md)

---

## ✨ Funktionen

- **Geteilte Reaktionen & Beliebtheit:** Teilt native Jellyfin-Favoriten, Likes und optional Dislikes über Batch-Abfragen (`IUserDataManager.GetUserDataBatch`) und berechnet Server-Beliebtheit inkl. gestreamter Stunden.
- **Spoiler-geschützte Kommentare:** Kommentare pro Film, Serie, Staffel, Album oder Buch inkl. Server-Aktivitätsfeed (`/Comments/Recent`).
- **Szenen-Momente & Heimkino Demo-Reel:** Persönliche und geteilte Zeitstempel-Markierungen (`FavoriteScene`, `Quote`, `HomeTheaterDemo`, `PostCredits`, `AudiobookBookmark`) inkl. eigenem Demo-Reel-Endpunkt und **Post-Credits-Warnungen**.
- **Kapitel-Namens-Overlays:** Benutzerfreundliche Kapitelnamen ohne Modifikation oder Remuxing der Mediendateien.
- **Buchclub-Zitate:** Geteilte Lieblingszitate mit Kapitel-/Seitenangabe und Spoiler-Schutz für `SchildiBooks`.

---

## 🔌 Wichtige Endpunkte

| Methode | Route | Beschreibung |
| :--- | :--- | :--- |
| `GET` | `/SchildiSocial/Info` | Plugin-Status, Limits & aktive Module |
| `GET` / `PUT` | `/SchildiSocial/Preferences` | Persönliche Freigabe für Favoriten, Likes & Dislikes |
| `GET` / `POST` | `/SchildiSocial/Items/{itemId}` · `/Items/Batch` | Reaktionen, Zähler & Kommentare abrufen |
| `GET` | `/SchildiSocial/Items/Popular` | Beliebteste Titel auf dem Server inkl. gestreamter Stunden |
| `POST` / `PUT` / `DELETE` | `/SchildiSocial/Items/{itemId}/Comments` · `/Comments/{id}` | Kommentare erstellen, bearbeiten & löschen |
| `GET` / `POST` | `/SchildiSocial/Items/{itemId}/Moments` · `/Moments/DemoReel` | Szenen-Momente, Post-Credits & Heimkino Demo-Reel |
| `PUT` | `/SchildiSocial/Items/{itemId}/Chapters` | Kapitel-Namens-Overlays verwalten |
| `GET` / `POST` | `/SchildiSocial/Items/{itemId}/Quotes` | Buchclub-Zitate für `SchildiBooks` |
