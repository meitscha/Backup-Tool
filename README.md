# BackupTool

Schlankes Windows-Backup-Tool (C# / .NET 10, WPF + WPF-UI) für 1:1-Kopien auf ein NAS oder Laufwerk.

- **1:1-Kopie**, unkomprimiert – Dateien liegen am Ziel direkt lesbar
- Ziel als Netzlaufwerk (`Z:\`) oder UNC-Pfad (`\\IP\Freigabe`), mit Erreichbarkeits- und Schreibprüfung vor dem Start
- Vollständiger Quellpfad wird abgebildet: `C:\Users\Name\Desktop` → `<Ziel>\C\Users\Name\Desktop`
- **Inkrementell** (Größe + Änderungsdatum, ±2 s Toleranz) oder **Vollkopie**
- Gelöschte Dateien wandern flach in `<Ziel>\_Papierkorb\YYYY-MM-DD_HHMM\` (Namenskollisionen werden hochgezählt, keine automatische Leerung)
- Ausnahmen für Unterordner/Dateien innerhalb der Quellen
- Lange Pfade (> 260 Zeichen), sauberer Abbruch ohne halbfertige Dateien (Temp-Datei + Rename)
- Gesperrte Dateien werden übersprungen und am Ende aufgelistet
- Light/Dark-Theme, alle Einstellungen werden unter `%LOCALAPPDATA%\Programs\BackupTool\settings.json` gespeichert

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
dotnet publish src/BackupTool.App -p:PublishProfile=SingleFile
```

Ergebnis: `artifacts/publish/BackupTool.exe` (ca. 61 MB, self-contained für Windows x64 – keine .NET-Installation nötig).

## Getestet

- 118 automatische Tests (Pfad-Mapping, lange Pfade, Papierkorb, Abbruch, gesperrte Dateien, Zeitstempel-Toleranz …)
- Gegen ein echtes NAS per UNC-Pfad: 3.010 Dateien / 1,6 GB, Pfade bis 380 Zeichen, Abbruch mitten in einer großen Datei
  (keine Temp-Reste, alte Version bleibt intakt), Papierkorb mit Namenskollisionen, unveränderter Abgleich in ~1,6 s
