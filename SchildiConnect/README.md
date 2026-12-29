<img src="icon.png" width="72" height="72" align="right" alt="SchildiConnect Icon" />

# SchildiConnect

[![Jellyfin](https://img.shields.io/badge/Jellyfin-12.4%2B-00A4DC?style=flat-square&logo=jellyfin&logoColor=white)](https://jellyfin.org)
[![Version](https://img.shields.io/badge/Version-2.5.0-2EA043?style=flat-square)](../manifest.json)
[![Route](https://img.shields.io/badge/API-%2FSchildiConnect-6366F1?style=flat-square)](#wichtige-endpunkte)

Einheitlicher Kommunikations- und Interaktions-Hub für Jellyfin-Server (GUID `9c7a3e51-2b4d-4e86-a1f9-6d2c8e4b7a30`).

[← Zurück zur Übersicht](../README.md)

---

## ✨ Funktionen

- **Direktnachrichten & Quick-Reactions:** Filme, Serien, Staffeln und Folgen an andere Nutzer auf demselben Server empfehlen — mit Notiz, Spoiler-Schutz, optionalem Start-Zeitstempel, nativen `ISessionManager`-Live-Bannern und Ein-Klick-Reaktionen (`Watched`, `Watchlisted`, `Thanks`, `Reply`).
- **Freischalten per QR-Code:** Admins und in den Plugin-Einstellungen ausgewählte Nutzer sperren Filme, Serien, Staffeln oder einzelne Folgen (oder per Schalter `LockNewItems` alles Neue). Gesperrte Titel sehen nur sie; wer den QR-Code scannt und auf „Für alle freischalten“ tippt, macht sie für alle sichtbar. Mehrere Titel können sich einen gemeinsamen Code teilen. In Schildi lässt sich wählen, was der Code öffnet: gleich die App (`schildi://unlock/{code}`) oder diese Seite, eine Kinokarte zum Abreißen, die auch ohne App und ohne Anmeldung geht. Technisch trägt der Titel den Tag `schildigesperrt`, den alle anderen in ihren blockierten Tags haben – Jellyfin selbst blendet ihn überall aus. Bis dahin melden weder Radar noch Wünsche den Titel.
- **Kurz-Links & QR-Code-Bridges:** Datenschutzfreundliche HTML-Weiterleitungen unter `/SchildiConnect/s/{code}` (Medien-Share) und `/SchildiConnect/v/{code}` (Filmabend-Lobby), die ohne Anmeldung keinerlei private Metadaten preisgeben.
- **Filmabend-Abstimmung & Match-Finder:** Gemeinsame Abstimmungsrunden mit manuellen oder automatisch gefilterten Kandidaten (inkl. Zugriffs- und Ungesehen-Prüfung) sowie asynchronem Swipe-Match-Finder.
- **Desk (Probleme, Wünsche, Pinnwand):** Technische Wiedergabe-Fehlermeldungen (inkl. serverseitigem Dateinamen für Admins), schlanke Medienwünsche mit automatischer Erfüllung, sobald ein neuer Titel seine Metadaten hat, und zeitgesteuerte Admin-Ankündigungen.
- **Neuheiten-Radar:** ID-basierte Abos (`Series`, `Person`, `Artist`, `Author`, `Genre`) plus optionales Auto-Tracking geschauter Serien mit 30-Minuten-Bündelung und optionalem Webhook/`ntfy`.

---

## 🔌 Wichtige Endpunkte

| Methode | Route | Beschreibung |
| :--- | :--- | :--- |
| `GET` | `/SchildiConnect/Info` | Plugin-Status, Features & Server-Metadaten |
| `GET` / `PUT` | `/SchildiConnect/Preferences` | Persönliche Privatsphäre- & Radar-Einstellungen |
| `GET` / `POST` | `/SchildiConnect/Messages/Inbox` · `/Messages` | Posteingang, Empfehlungen senden & Quick-Reactions |
| `POST` / `GET` | `/SchildiConnect/Shares` · `/s/{code}` | Kurz-Links erstellen, auflösen & HTML-QR-Bridge |
| `GET` / `POST` | `/SchildiConnect/Vote/Sessions` · `/v/{code}` | Filmabend-Abstimmungen, Votes, Swipes & Matches |
| `GET` / `POST` | `/SchildiConnect/Desk/Issues` · `/Requests` · `/Announcements` | Problem-Meldungen, Medienwünsche & Server-Pinnwand |
| `DELETE` | `/SchildiConnect/Desk/Requests/{id}` | Wunsch zurückziehen (eigene; Admins jeden) |
| `GET` / `POST` | `/SchildiConnect/Releases` | Gesperrte Titel auflisten, Film/Serie/Staffel/Folge sperren (`ItemId`) oder mehrere mit gemeinsamem Code (`ItemIds`) (Admins und ausgewählte Nutzer) |
| `PUT` | `/SchildiConnect/Releases/LockNewItems` | „Neue Titel sperren“ umschalten (Admins und ausgewählte Nutzer) |
| `GET` / `POST` | `/SchildiConnect/u/{code}` | QR-Seite ohne Anmeldung: `GET` zeigt die Karte, erst `POST` (der Knopf) schaltet frei |
| `POST` | `/SchildiConnect/Releases/{code}/Unlock` | Freischalten aus der App, nennt die freigeschalteten Titel |
| `GET` / `POST` | `/SchildiConnect/Radar/Subscriptions` · `/Feed` | Neuheiten-Radar-Abos & gebündelter Benachrichtigungs-Feed |

---

## ⚙️ Konfiguration im Dashboard

Unter **Plugins → SchildiConnect** lassen sich unter anderem die öffentliche Basis-URL (`PublicBaseUrl`) für QR-Links, die Seerr-Adresse (`SeerrUrl`, die Schildi-Apps übernehmen sie automatisch aus `/Info`), Funktionsmodule (Nachrichten, Voting, Desk, Radar), Aufbewahrungsfristen sowie eine optionale Webhook/`ntfy`-URL festlegen.
