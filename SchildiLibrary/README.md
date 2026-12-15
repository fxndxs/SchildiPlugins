<img src="icon.png" width="72" height="72" align="right" alt="SchildiLibrary Icon" />

# SchildiLibrary

[![Jellyfin](https://img.shields.io/badge/Jellyfin-12.4%2B-00A4DC?style=flat-square&logo=jellyfin&logoColor=white)](https://jellyfin.org)
[![Version](https://img.shields.io/badge/Version-1.0.0-2EA043?style=flat-square)](../manifest.json)
[![Route](https://img.shields.io/badge/API-%2FSchildiLibrary-06B6D4?style=flat-square)](#wichtige-endpunkte)

Persönliche Mediathek-, Watchlist-, Listen- und Sync-Ergänzung für Jellyfin-Server (GUID `7e2d9c4a-5b81-4f32-9a6e-1c4f8d2b6e90`).

[← Zurück zur Übersicht](../README.md)

---

## ✨ Funktionen

- **Eigene Watchlist („Später schauen“):** Sauber getrennt von Favoriten — auf Wunsch automatisches Entfernen beim Markieren als gesehen über `IUserDataManager.UserDataSaved`.
- **Synchronisierte In-Universum-Timelines:** Speichert und teilt Film-/Serien-Timelines (z. B. MCU, Star Wars) inklusive `UniverseTime`, Reihenfolge, TMDB-Auflösung für fehlende Titel und Fortschritt — synchron auf iOS, iPadOS, macOS und Apple TV.
- **Eigene, kollaborative & Smart-Listen:** Private, geteilte oder gemeinsam bearbeitbare Sammlungen sowie dynamische Smart-Listen auf Basis stabiler Jellyfin-`InternalItemsQuery`-Filter (Typ, Genre, Laufzeit, Bewertung, ungesehen).
- **SchildiBooks Highlight-Sync & Markdown-Export:** Konfliktfreier Tombstone-CRDT-Merge für Buch-Markierungen und Notizen plus direkter Markdown-Export.
- **Profil-Namespace-Sync:** Generische Schlüssel-Wert-Namespaces pro Jellyfin-Konto zur Synchronisation über verschiedene Apple-IDs und Plattformen hinweg.

---

## 🔌 Wichtige Endpunkte

| Methode | Route | Beschreibung |
| :--- | :--- | :--- |
| `GET` | `/SchildiLibrary/Info` | Plugin-Status, Limits & aktive Module |
| `GET` / `POST` / `DELETE` | `/SchildiLibrary/Watchlist` · `/Watchlist/{itemId}` | Watchlist abrufen, hinzufügen & entfernen |
| `GET` / `POST` / `PUT` / `DELETE` | `/SchildiLibrary/Lists` · `/Lists/{id}` | Timelines, eigene & Smart-Listen verwalten |
| `GET` | `/SchildiLibrary/Lists/{id}/Resolve` | Liste live gegen die Server-Mediathek & Fortschritt auflösen |
| `POST` / `GET` | `/SchildiLibrary/Sync/Books/{itemId}/Highlights/Merge` · `/Export` | CRDT-Merge & Markdown-Export für `SchildiBooks` |
| `GET` / `PUT` | `/SchildiLibrary/Sync/Namespaces/{namespace}` | Konto-gebundener Profil-Sync |
