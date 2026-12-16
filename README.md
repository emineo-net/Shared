# Shared

Gemeinsame Bibliotheken (.NET 11) für LetterLoom (`NetAi.Vacancy`), `SmartMediaOrganizer` und die Website
(`emineo-net.github.io`).

| Projekt | Rolle |
|---|---|
| `RclShared` | Razor Class Library: gemeinsame Komponenten, CSS und die zentrale `Resources.resx` |
| `LocalizationCatalog` | Metadaten aller Locales, Plural- und Fallback-Logik |

Dieses Repo muss als Ordner `Shared` **neben** den drei anderen Repos liegen. Sie binden die Projekte über
`..\..\Shared\...` ein, eine Änderung hier wirkt also sofort in allen drei Lösungen.

Das Repo ist öffentlich: keine Secrets und keine API-Keys einchecken (auch nicht in `aitranssettings.json`).
Paketversionen stehen in der eigenen `Directory.Packages.props`.
