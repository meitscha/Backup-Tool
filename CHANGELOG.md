# Changelog

## 3.4.5 – 2027-01-02

### Neu
- Bei der Erstinstallation wird gefragt, ob BackupTool installiert werden soll; danach wird die heruntergeladene Datei gelöscht

### Geändert
- Das X legt das Fenster ab wie beim Minimieren, ein laufendes Backup läuft weiter; beendet wird über das Symbol neben der Uhr
- Eigene Protokolle werden nie mitgesichert

### Behoben
- Nach einer Sicherung zeigte die Anzeige weiter die alten geänderten Dateien

## 3.4.4 – 2026-12-27

### Neu
- Ein Klick auf „neue/geänderte Dateien“ zeigt die betroffenen Ordner mit Änderungen und Größe

### Behoben
- Meldungsfenster erscheinen über dem Programmfenster statt immer auf dem Hauptbildschirm

## 3.4.3 – 2026-12-27

### Geändert
- „Mit Windows starten“ startet immer unsichtbar im Infobereich neben der Uhr
- Ein Klick auf die Version oben rechts sucht nach Updates und meldet das Ergebnis (die Info-Seite bleibt im Menü)
- Die Info-Seite zeigt jede Rubrik in einer eigenen Karte

### Behoben
- Der Autostart funktionierte nicht (falscher Registry-Pfad); ein vorhandener Eintrag wird automatisch umgezogen

## 3.4.2 – 2026-12-25

### Geändert
- Die Info-Seite zeigt den Ordner für Lesezeichen und Desktop-Hintergrund allgemein an (ohne das eigene Ziel)

## 3.4.1 – 2026-12-25

### Neu
- Die Info-Seite erklärt, was das Programm macht und wo Lesezeichen und Desktop-Hintergrund am Ziel liegen
- Die Info-Seite ist breiter und lässt sich scrollen

## 3.4.0 – 2026-12-25

### Neu
- „Danach PC herunterfahren“ (unter dem Protokoll), wahlweise nur bei Erfolg, auch bei Fehlern oder immer; mit 60 Sekunden Countdown zum Abbrechen
- Knopf beim Ziel, der den Sicherungsordner im Explorer öffnet
- Linke Spalte (Quellen, Ausnahmen, Ziel) ist breiter

### Geändert
- Änderungen und Ziel werden gleich beim Programmstart geprüft (statt erst nach 5 Minuten), oben steht dabei „Änderungen werden ermittelt …“; ist es dann noch nicht erreichbar, folgt nach 5 Minuten ein neuer Versuch

## 3.3.0 – 2026-12-25

### Neu
- Größe des Papierkorbs am Ziel wird unter dem Ziel angezeigt
- Solange ein Wert noch nicht feststeht, steht dort „wird ermittelt …“

### Geändert
- Wird eine Quelle aus der Liste entfernt, wandert ihre Sicherung beim nächsten Backup in den Papierkorb am Ziel

## 3.2.2 – 2026-12-25

### Neu
- Platzangabe unter dem Ziel („Frei · benötigt“), rot und mit Warnung im Protokoll, wenn der Platz knapp sein könnte
- Umschalter „Nur Fehler“ beim Protokoll (zeigt Fehler und Warnungen)
- Version mit Update-Status neben dem Menü
- Update-Prüfung bei jedem Programmstart
- Sicherheitsabfrage vor dem Aktualisieren; ein laufendes Backup wird erst nach dem Download abgebrochen
- Einmalige Frage, ob eine Desktop-Verknüpfung angelegt werden soll

### Geändert
- Überschrift heißt „BackupTool“, mehr Abstand zur Statuszeile
- Protokoll: „Ordner öffnen“ nur noch als Symbol, „Automatisch scrollen“ unten rechts

## 3.2.1 – 2026-12-25

### Neu
- Einstellungen → „Was soll mitgesichert werden?“: Lesezeichen (Edge, Chrome, Firefox; ohne Passwörter und Verlauf)
  und das aktuelle Desktop-Hintergrundbild (Kopie von Windows)
- Das Angehakte wird in `%USERPROFILE%\BackupTool-Sicherung` gesammelt und von dort mitgesichert

### Geändert
- Überschrift weiter oben, Status in drei Kärtchen (letztes Backup, Ziel, offene Änderungen)
- Info-Seite: Version und Copyright als Links statt Knöpfe

## 3.2.0 – 2026-12-25

### Neu
- Menü (☰) mit den Seiten „Einstellungen“ und „Info“
- Automatische Update-Prüfung (alle 6 Stunden und per Klick auf die Version), Aktualisieren per Knopf
- Das Programm kopiert sich beim ersten Start nach `%LOCALAPPDATA%\Programs\BackupTool` und legt eine
  Startmenü-Verknüpfung an; bisherige Einstellungen werden übernommen
- Knopf „Ordner öffnen“ beim Protokoll

### Geändert
- Inkrementell, Autostart, Taskleiste und Design liegen in den Einstellungen
- Versionsnummer steht nur noch auf der Info-Seite

### Behoben
- Scrollbalken überdeckt in den Listen keine Einträge mehr

## 3.1.2 – 2026-12-25
- Das Forgejo-Release übernimmt die auf GitHub gebaute EXE

## 3.1.1 – 2026-12-25
- Release-Build auf GitHub korrigiert (erste veröffentlichte EXE mit den Neuerungen aus 3.1.0)

## 3.1.0 – 2026-12-25 (ohne Release)
- Protokoll als Textdatei exportieren
- Quellen, Ausnahmen und Ziel ein- und ausklappbar, Listen einzeilig
- Dunkles Design als Standard
- Versionsnummer im Programm
- Automatische Releases über GitHub

## 3.0.0 – 2026-12-20
- Betrieb in der Taskleiste, Autostart, Hintergrund-Check, Erinnerung nach 5 Tagen und Fehlerprotokoll

## 1.0.0 – 2026-12-05
- Erste Version: 1:1-Backup auf NAS oder Laufwerk, inkrementell oder als Vollkopie, mit Papierkorb
