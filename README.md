# Shared

Gemeinsame Bibliotheken (.NET 11) für LetterLoom (`NetAi.Vacancy`), `MediaLoom` und die Website
(`emineo-net.github.io`).

| Projekt | Rolle |
|---|---|
| `RclShared` | Razor Class Library: gemeinsame Komponenten, CSS und die zentrale `Resources.resx` |
| `LocalizationCatalog` | Metadaten aller Locales, Plural- und Fallback-Logik |
| `NetAi.LlmCore` | LLM-Angebot der Desktop-Apps ohne UI (`net11.0-windows`): Hardware-Erkennung, die drei Stufen (`LlmTierAdvisor`), Wahl des llama.cpp-Builds, gepinnte Downloads (`llm-downloads.json`), API-Einträge mit Anbieter-Vorlagen (`llm-providers.json`) und DPAPI-Key, Strata-CLI, gemeinsame Nutzung eines laufenden Strata-Servers (`StrataSharing`) |
| `NetAi.LlmCore.Tests` | xUnit-Tests für `NetAi.LlmCore` |
| `NetAi.LlmUi` | Razor-Komponenten dazu: Stufen-Karten, Empfehlung, Liste der API-Einträge. Benutzt `Resources.resx` aus `RclShared` |

Abhängigkeiten: `NetAi.LlmUi` → `NetAi.LlmCore` und `RclShared`. `RclShared` darf **nicht** auf `NetAi.LlmCore` oder
`NetAi.LlmUi` verweisen, weil die WebAssembly-Website `RclShared` einbindet.

Die drei Stufen (gleich in LetterLoom und MediaLoom):

1. **Strata + Inkling 2 Mini** auf NVIDIA RTX oder AMD Radeon RX 7000/9000 mit mindestens 4 GB VRAM.
2. **llama-server + Qwen3.5 4B** (Q4_K_M, mit `mmproj` für Bilder) auf jedem anderen PC. Der Build (CUDA, Vulkan, CPU)
   folgt aus GPU und Treiber (`LlamaBuildSelector`).
3. **Eigene API**: Liste gespeicherter Einträge, einer aktiv, Key per DPAPI (CurrentUser) verschlüsselt. Ist der Key
   nicht lesbar (Portable auf einem anderen PC), gilt er als fehlend.

Schwellwerte stehen als Konstanten in `LlmTierAdvisor`, die Texte der Gründe als `LlmText` (englischer Key, Argumente
getrennt); die Apps übersetzen sie über `Resources.resx`. Neue Download-Versionen nur in `llm-downloads.json` eintragen
(Größe und SHA-256, URL mit Release-Tag oder Commit, nie `latest`/`main`). MediaLoom hält eine Kopie dieser
Einträge in seinem `download-manifest.json` (Offline-Paket, Mobile-App), ein Test dort vergleicht beide.

Ein Modell lädt jeder PC nur einmal: `SharedModelLocator` (`Downloads/`) findet ein gepinntes Modell, das eine andere App
oder eine portable Kopie schon hat (Datenordner der installierten Apps mit `Models\` und `settings.json`, portable
Nachbarordner, `VerifiedModelStore`). Es zählt nur mit der gepinnten Größe, der SHA-256 wird einmal geprüft und gemerkt
(`%LocalAppData%\NetAi.LlmCore\verified-models.json`, portabel in der eigenen Datei). Die Apps zeigen das Angebot mit
`ExistingModelChoice` aus `NetAi.LlmUi` und verweisen auf die Datei, statt sie zu kopieren. `UsersOf` sagt, welche andere
App eine Datei benutzt: so eine Datei nie löschen.

Dieses Repo muss als Ordner `Shared` **neben** den drei anderen Repos liegen. Sie binden die Projekte über
`..\..\Shared\...` ein, eine Änderung hier wirkt also sofort in allen drei Lösungen.

Das Repo ist öffentlich: keine Secrets und keine API-Keys einchecken (auch nicht in `aitranssettings.json`).
Paketversionen stehen in der eigenen `Directory.Packages.props`.
