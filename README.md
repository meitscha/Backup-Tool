# BackupTool

Schlankes Windows-Backup-Tool (C# / .NET 10, WPF + WPF-UI) für 1:1-Kopien auf ein NAS oder Laufwerk.

- **1:1-Kopie**, unkomprimiert – Dateien liegen am Ziel direkt lesbar
- Ziel als Netzlaufwerk (`Z:\`) oder UNC-Pfad (`\\IP\Freigabe`), mit Erreichbarkeits- und Schreibprüfung vor dem Start
- Vollständiger Quellpfad wird abgebildet: `C:\Users\Name\Desktop` → `<Ziel>\C\Users\Name\Desktop`
- **Inkrementell** (Größe + Änderungsdatum, ±2 s Toleranz) oder **Vollkopie**
- Gelöschte Dateien wandern flach in `<Ziel>\_Papierkorb\YYYY-MM-DD_HHMM\` (Namenskollisionen werden hochgezählt, keine automatische Leerung)
- Entfernte Quellen: ihre Sicherung wandert beim nächsten Backup in den Papierkorb
- Auf Wunsch PC nach der Sicherung herunterfahren (nur bei Erfolg, auch bei Fehlern oder immer), 60 Sekunden zum Abbrechen
- Ausnahmen für Unterordner/Dateien innerhalb der Quellen
- Lange Pfade (> 260 Zeichen), sauberer Abbruch ohne halbfertige Dateien (Temp-Datei + Rename)
- Gesperrte Dateien werden übersprungen und am Ende aufgelistet
- Optional mitsichern: Lesezeichen (Edge, Chrome, Firefox) und Desktop-Hintergrund, gesammelt in `%USERPROFILE%\BackupTool-Sicherung`
- Betrieb in der Taskleiste, Autostart, Hintergrund-Check und Erinnerung, wenn länger nicht gesichert wurde
- Freier und benötigter Platz am Ziel
- Protokoll filtern (nur Fehler) und exportieren (Ordner `Protokolle`)
- Automatische Update-Prüfung mit Aktualisieren per Knopf
- Helles und dunkles Design

## Installation

`BackupTool.exe` aus dem neuesten Release herunterladen und starten. Nach einer Rückfrage kopiert sich das Programm nach
`%LOCALAPPDATA%\Programs\BackupTool` (dort liegen auch `settings.json` und `Protokolle`) und legt eine
Startmenü-Verknüpfung an. Die heruntergeladene Datei wird danach gelöscht.

Alle Änderungen stehen im [Changelog](CHANGELOG.md).

## Projektstruktur

```
src/BackupTool.Core         Backup-Logik ohne UI (Scanner, Planer, Kopierer, Papierkorb, Fortschritt)
src/BackupTool.App          WPF-Oberfläche (MVVM mit CommunityToolkit.Mvvm, WPF-UI)
tests/BackupTool.Core.Tests xUnit-Tests inkl. Integrationstests mit echten Dateien
```

## Bauen und testen

Voraussetzung: .NET 10 SDK

```powershell
dotnet build BackupTool.slnx
dotnet test BackupTool.slnx
dotnet run --project src/BackupTool.App
```

## Einzelne exe erstellen

```powershell
dotnet publish src/BackupTool.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o artifacts/publish
```

Ergebnis: `artifacts/publish/BackupTool.exe` (ca. 75 MB, self-contained für Windows x64 – keine .NET-Installation nötig).

## Getestet

- 152 automatische Tests (Pfad-Mapping, lange Pfade, Papierkorb, Abbruch, gesperrte Dateien, Zeitstempel-Toleranz …)
- Gegen ein echtes NAS per UNC-Pfad: 3.010 Dateien / 1,6 GB, Pfade bis 380 Zeichen, Abbruch mitten in einer großen Datei
  (keine Temp-Reste, alte Version bleibt intakt), Papierkorb mit Namenskollisionen, unveränderter Abgleich in ~1,6 s
