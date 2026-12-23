# RclShared (Razor Class Library)

Wird von zwei WPF-Hybrid-Apps (LetterLoom, SmartMediaOrganizer) **und** der Website in Blazor WebAssembly genutzt
(`SupportedPlatform browser`). Jede Änderung wirkt sofort in allen drei Lösungen.

## Regeln

- **Plattformneutral bleiben:** keine Referenz auf `NetAi.LetterLoom*` oder `SmartMediaOrganizer*`, WPF/Windows-APIs, EF Core,
  Dateisystem- oder Prozesszugriffe. Erlaubt sind nur `LocalizationCatalog` und
  `Microsoft.AspNetCore.Components.Web` / `Microsoft.Extensions.Localization*`.
- **Hostspezifisches Verhalten** über Interfaces in `Services/` abbilden, die jeder Host selbst implementiert
  und registriert. Vorbild ist `IContactFormService`: Desktop nutzt `MailtoContactFormService`, Web nutzt
  `HttpContactFormService`.
- **`Localization/Resources*.resx` ist die einzige Textquelle der Blazor-UI aller drei Anwendungen.** Keys sind der
  englische Quelltext. Ein neuer Key muss in `Resources.resx` und in jeder Sprachdatei angelegt werden, dabei
  keine doppelten `<data name>`-Einträge erzeugen (prüfen mit `scripts/find-duplicates.ps1` im App-Projekt).
- **Keine Escape-Sequenzen in resx-Dateien** (`&amp;`, `&gt;`, `&lt;`, `&quot;`, `&#...;`), weder im Key noch im
  Wert, auch nicht in `WpfResources*.resx`. Die Zeichen `&`, `<`, `>` deshalb gar nicht verwenden, auch nicht
  per CDATA, denn Visual Studio schreibt sie beim Speichern wieder als Escape. Stattdessen umformulieren:
  `&` als "and"/"und", Menüpfade mit `→` ("Setup → Personal data"), `> 3 GB` als "over 3 GB", Platzhalter als
  `[YourProject]`. In Keys einfache statt doppelte Anführungszeichen (`'{0}'`); in Werten ist `"` erlaubt.
  Key und `Loc["..."]`-Aufruf müssen zeichengenau gleich sein.
- **Key und englischer Wert sind identisch**, in `Resources.resx` und `Resources.en.resx`. Englische Keys werden niemals
  übersetzt oder umformuliert, sondern 1:1 als Wert übernommen. Soll der englische Text anders lauten, wird der Key umbenannt.
- **Niemals doppelte Keys**, auch nicht mit anderer Groß-/Kleinschreibung (`free`/`Free`): .NET behandelt sie als denselben
  Key und ignoriert einen davon. `UniqueResxKeys.targets` prüft das bei jeder Änderung und bricht den Build mit `RESX001` ab.
  Bei anderer Bedeutung den englischen Text eindeutig formulieren (`free` und `free of charge`).
- **Ein Key hat genau eine Bedeutung.** Vor dem Wiederverwenden eines kurzen Keys prüfen, wofür er schon steht: `Open` ist der
  Button, der Status heißt `Not classified`. Kurze oder mehrdeutige neue Texte bekommen in `Resources.resx` einen `<comment>`
  mit der Bedeutung. Typische Fallen stehen in `ambiguous.txt` des Skills `translate-resx`.
- **Fremde CSS-/JS-Bibliotheken liegen nur in `wwwroot/lib`** (Versionen und Lizenzen in `lib/LICENSES.md`), nicht im
  Host-Projekt und nicht per CDN. Die Hosts binden sie über `_content/RclShared/lib/...` ein. Ausnahme: `paddle.js` der
  Website, das Paddle nur vom eigenen Server erlaubt.
- **Keine Rechtstexte hier:** Impressum, Datenschutz, AGB und Widerruf liegen nur in der Website
  (`NetAi.LetterLoom.Web/Components/Pages/Legal`). Die Apps verlinken über `LegalLinks` dorthin.
- **Sprachen** sind in allen Anwendungen gleich (`AppLocales.SupportedLanguages`).
- **Formulare** nutzen `LocalizedDataAnnotationsValidator`; die `ErrorMessage` der Attribute ist der englische Loc-Key.
- **Neue Sprache:** resx-Datei anlegen, `AppLocales.SupportedLanguages` erweitern, `EmbeddedResource`-Zeile in
  `RclShared.csproj` ergänzen (siehe `ADDNEWRESX.md`). Der Locale-Vorrat liegt in `LocalizationCatalog`
  und wird dort nicht für App-Auswahl gepflegt.
- `Resources.Designer.cs` wird von `PublicResXFileCodeGenerator` (Visual Studio) erzeugt und nicht von Hand
  editiert. Die Komponenten nutzen ohnehin `IStringLocalizer<Resources>` mit String-Keys.

## Bekannte Ausnahmen

- `Resources.it.resx` fehlt hier, obwohl `WpfResources` it hat.
  `AppLocales.SupportedLanguagesXXXXXXXXXXXXX` ist eine geparkte Liste und nicht in Gebrauch.
- Bei `Components/Auth/*` und `Components/User/*` ist der API-Aufruf nur simuliert (`Task.Delay`).
