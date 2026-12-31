# Contributing to klyroo-spreadsheet

Thanks for helping build Klyroo. This guide takes you from a fresh clone to a merged pull request: what kind of help is most useful, how to get a working build, where the code lives, and what a reviewer looks for. Klyroo is a family of independent repositories, each with its own issues, tests, versions and releases, so a change usually belongs to exactly one of them. This one is **Klyroo.Spreadsheet**, the import engine and wizard.

## Ways to contribute

You do not need to write C# to make a difference here, and none of these needs permission first:

| Contribution | Where to start | Good to know |
| :--- | :--- | :--- |
| Fix a small, well-scoped problem | Issues labelled [good first issue](https://github.com/Klyroo/klyroo-spreadsheet/issues?q=is%3Aopen+label%3A%22good+first+issue%22) | Each one names the files involved and how to check the result. Comment on it to say you are taking it. |
| Review a translation | `src/Klyroo.Spreadsheet/Localization` | Only `en`, `fr` and `de` are listed in `SpreadsheetLocales.ReviewedCodes`; the nine other files are drafts. A native speaker's review of one file, with its code added to that list, is a complete pull request. |
| Improve the docs | `README.md` and `docs/` | Every page of [spreadsheet.klyroo.xyz](https://spreadsheet.klyroo.xyz/) links to its source with "Edit this page". A clearer sentence, a missing step or a fixed example all count. |
| Add a test | `tests/Klyroo.Spreadsheet.Tests` (xUnit and bUnit) | A test that pins down a behavior the docs promise but no test checks is always welcome. |
| Bring the native MAUI wizard closer to Blazor | `src/Klyroo.Spreadsheet.Maui` | Its [README](src/Klyroo.Spreadsheet.Maui/README.md) lists what differs from `KlySpreadsheetImport` (the keyboard grid of the review, Escape in the cell editor). Each item is a good issue to open, then fix. |
| Help someone else | [Discord](https://klyroo.xyz/discord/), [Discussions](https://github.com/Klyroo/klyroo-spreadsheet/discussions) and open issues | Reproducing a reported bug with a small file, or answering a question you know the answer to, saves a maintainer time. |

For anything larger than a bug fix (a new column kind, a new parameter, a change of behavior), open an issue or a discussion first so the design is agreed before you write code. That conversation avoids a pull request that cannot be merged as written.

## Your first pull request

1. **Clone the repository next to its siblings.** Projects reference `klyroo-ui` by relative path (`../klyroo-ui`), the documentation preview needs `klyroo-stack`, and CI checks out every sibling the same way, so the simplest setup is the whole family in one folder:

   ```bash
   mkdir klyroo && cd klyroo
   for r in ui query db table form dashboard display spreadsheet guides agent hotkey stack; do
     git clone https://github.com/klyroo/klyroo-$r.git
   done
   cd klyroo-spreadsheet
   ```

   Fork `klyroo-spreadsheet` on GitHub first if you do not have write access, and clone your fork in its place.

2. **Install the .NET 11 SDK.** `global.json` pins 11.0.100 and rolls forward to a newer major. Install it from [dot.net](https://dot.net). The libraries also target `net10.0`, and CI installs the .NET 10 SDK next to it.

3. **Build and run the tests** to confirm your setup before you change anything:

   ```bash
   dotnet build Klyroo.Spreadsheet.slnx -c Release
   dotnet test Klyroo.Spreadsheet.slnx -c Release --no-build
   ```

   The browser script of the wizard (`src/Klyroo.Spreadsheet/wwwroot/klyroo-spreadsheet.js`: downloads, the keys of the grid mode) has its own tests, which need Node.js 20 or later and nothing to install: `node --test tests/js/*.test.mjs`.

4. **Branch, change, test.** Name the branch after the change (`fix/header-detection-blank-row`, `docs/paste-example`), make the change with a test, and run the tests again.

5. **Format and open the pull request.** Run `dotnet format Klyroo.Spreadsheet.slnx --include src/ tests/` on the files you touched, push, and open a pull request against `main`. The template lists what the reviewer will check.

## How the code is organised

```mermaid
flowchart LR
    SC["Klyroo.Spreadsheet.Core<br/>importer, schema, rules, readers"] --> S["Klyroo.Spreadsheet<br/>Blazor wizard"]
    UI["Klyroo.UI<br/>(klyroo-ui)"] --> S
    SC --> SM["Klyroo.Spreadsheet.Maui<br/>native MAUI wizard"]
    UIM["Klyroo.UI.Maui<br/>(klyroo-ui)"] --> SM
```

`Klyroo.Spreadsheet.Core` has no UI dependency (and no package dependency on `net11.0`) and is checked by the NativeAOT and trimming analyzers in CI, so code there must not use reflection that the trimmer cannot see. It holds every decision of an import. `Klyroo.Spreadsheet` holds one component, `KlySpreadsheetImport`, which renders the state of an importer and calls its methods, and depends on Klyroo.UI for the base component and the styles.

| Path | What lives there |
| :--- | :--- |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetSchema.cs`, `SpreadsheetColumn.cs`, `SpreadsheetRule.cs` | The schema typed by a row class, its columns and options, and the validation rules. |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetModels.cs` | The enums and records of the model, and the main part of `SpreadsheetImporter`: loading a file, parsing delimited text, detecting the sheet and the header row, the steps and the CSV exports. |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetImporter.*.cs` | The rest of the importer, one file per concern: the row pipeline (`Rows`), saved mappings (`Mapping`), the checks that call your server (`AsyncChecks`) and the batched submit (`Submit`). `SpreadsheetImporter.cs` is the typed `SpreadsheetImporter<TRow>`. |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetXlsxReader.cs` | The `.xlsx` reader, with bounded reads of the zip entries. |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetXlsReader.cs`, `CompoundFile.cs`, `BiffWorkbookReader.cs`, `BiffCursor.cs` | The legacy `.xls` reader: the OLE2 compound file, then the BIFF8 records. |
| `src/Klyroo.Spreadsheet.Core/SpreadsheetReadBudget.cs` | The limits a workbook reader enforces on an untrusted file, shared by both readers. |
| `src/Klyroo.Spreadsheet/KlySpreadsheetImport.razor` | The Blazor wizard: the five steps, the review table and the row inspector. |
| `src/Klyroo.Spreadsheet.Core/Localization/` | The messages of the issues, one set per locale, for the two wizards and for apps without one. |
| `src/Klyroo.Spreadsheet/SpreadsheetTexts.cs`, `Localization/` | Every user-visible text of the wizard, and one set per locale in `SpreadsheetLocales.*.cs`. |
| `src/Klyroo.Spreadsheet/wwwroot` | The stylesheet and the download helper (`klyroo-spreadsheet.js`, plain readable source). |
| `build/build-css.sh` | Regenerates `klyroo-spreadsheet.css` from the sources with the Tailwind CLI (see [The stylesheet](#the-stylesheet)). |
| `src/Klyroo.Spreadsheet.Maui` | The native .NET MAUI wizard over `Klyroo.Spreadsheet.Core` and `Klyroo.UI.Maui`, one class per step in `Import/`. It needs the MAUI workload and is not in `Klyroo.Spreadsheet.slnx`. |
| `tests/Klyroo.Spreadsheet.Tests` | xUnit tests of the engine and the readers (including hostile files), and bUnit tests of the component. |
| `tests/Klyroo.Spreadsheet.Maui.Tests` | Tests of the native wizard on the plain `net11.0` target, with no device. |
| `examples/HeadlessSpreadsheetExample` | A console app that uses `Klyroo.Spreadsheet.Core` alone. |
| `docs/` | The pages of [spreadsheet.klyroo.xyz](https://spreadsheet.klyroo.xyz/). `docs/api-reference.md` is generated: do not edit it by hand. |

[Concepts](docs/concepts.md) explains how a file becomes rows, and is the best page to read before a change to the importer.

## Build, test, format

```bash
dotnet build Klyroo.Spreadsheet.slnx -c Release
dotnet test Klyroo.Spreadsheet.slnx -c Release --no-build
dotnet format Klyroo.Spreadsheet.slnx --include src/ tests/   # fix formatting of the files you touched
```

The tests that time the importer compare the same work at two sizes on the same machine (four times the rows must not cost much more than four times the time), so they catch a step that became quadratic without failing on a slow machine. Their few absolute bounds are loose; on a busy shared agent, set `KLYROO_TEST_TIME_SCALE` (for instance `4`) to multiply them and the wait of the component tests.

The build treats warnings as errors and nullable reference types are enabled everywhere: fix a warning instead of suppressing it, and justify any `#pragma` or `[SuppressMessage]` in the code.

## The native MAUI wizard

`src/Klyroo.Spreadsheet.Maui` is built apart from the solution by `.github/workflows/maui.yml`, because it needs the MAUI workloads. Its own `Directory.Build.props` stops it from inheriting the repository settings, and its own `global.json` pins the .NET 11 SDK with `latestFeature`, so run its commands from the project folder as the workflow does:

```bash
cd src/Klyroo.Spreadsheet.Maui
dotnet workload install maui-android
dotnet build -f net11.0 -c Release                                  # the target the tests run on
dotnet build -f net11.0-android -c Release
dotnet run --project ../../tests/Klyroo.Spreadsheet.Maui.Tests -c Release
```

iOS and Mac Catalyst are built on macOS only, and Windows on Windows. A change to the engine that the native wizard shows should be checked there too.

## Translations

The wizard texts live in `SpreadsheetTexts` (English defaults) and in one file per locale in `src/Klyroo.Spreadsheet/Localization`, registered in `SpreadsheetLocales.Tables`. The messages of the issues are the exception: `SpreadsheetIssueTexts` and `SpreadsheetIssueLocales` in `src/Klyroo.Spreadsheet.Core/Localization` hold them once for the Blazor and the native wizard. Every file except English, French and German starts with a comment that marks it as a draft for review. When a native speaker has reviewed a file, remove that comment and the "Needs review" of its summary, add its code to `SpreadsheetLocales.ReviewedCodes`, and update the expected list in `tests/Klyroo.Spreadsheet.Tests/LocalizationTests.cs`, which pins `ReviewedCodes` and checks that every table is complete.

## The stylesheet

`src/Klyroo.Spreadsheet/wwwroot/klyroo-spreadsheet.css` is generated: the Tailwind CSS v4 theme variables and the utility classes that the sources of `src/Klyroo.Spreadsheet` use, so an app needs no Tailwind build of its own. Do not edit it by hand. When your change adds or removes a utility class, run `build/build-css.sh` and commit the stylesheet with the change. The script compiles with the Tailwind CLI 4.3.5 that the Klyroo.UI build caches under `~/.klyroo/tailwind/` (building the documentation site fetches it), and its header explains how to point it at another binary. The one rule written by hand, which hides the text of the polite live region, is part of the script, so a rebuild keeps it.

## Documentation site

`README.md` and the pages of `docs/` are published as a site at https://spreadsheet.klyroo.xyz/ by `.github/workflows/docs.yml`, on every push to `main` that touches them. The site reads the files as they are (the title of a page is its first heading), so edit the Markdown. What the Markdown cannot say is in `docs/site.yml`: the title and tagline of the home page, the install command, the NuGet packages linked from the header, the order and grouping of the pages and the accent color. The site itself is built from the klyroo-stack repository (`docs-site/`, whose README lists every setting).

A few rules keep the README and the site in agreement:

- The site does not render raw HTML, so write plain Markdown.
- The home page reads the `Features` list, the `Packages` table and the `Klyroo ecosystem` table of the README: keep their headings and their shape.
- A line made only of linked images (the badges, the screenshot, the contributors) is shown on GitHub and left out of the site, which has its own header and demonstration.
- Images use absolute `https://` addresses, and an image stored in the repository is linked through `https://raw.githubusercontent.com/...`: the site does not serve files from the repository.

Preview it from the folder that holds this repository, `klyroo-stack` and `klyroo-ui`:

```bash
dotnet run -c Release --project klyroo-stack/docs-site/Klyroo.Docs.Site -- --repo klyroo-spreadsheet   # http://localhost:5000/
```

The build of the site stops on a link, an anchor or a file that leads nowhere, so a link to another page of `docs/` or to a file of the repository has to be right.

## Workflow

1. **Discuss first** for anything larger than a bug fix: open an issue (or comment on an existing one) so the design is agreed before you write code.
2. **Fork and branch** from `main`. Name the branch after the change: `feat/<short-topic>`, `fix/<short-topic>`, `docs/<short-topic>`, `refactor/...`, `test/...`, `ci/...` or `chore/...`.
3. **Commit** with [Conventional Commits](https://www.conventionalcommits.org/):

   ```text
   <type>(<optional scope>): <summary in the imperative, lower case, no period>

   <body: what and why, wrapped at 100 columns>

   BREAKING CHANGE: <what breaks and how to migrate>   # only when it applies
   ```

   Types: `feat`, `fix`, `docs`, `refactor`, `perf`, `test`, `build`, `ci`, `chore`. A `!` after the type (`feat!:`) or a `BREAKING CHANGE:` footer marks a breaking change.
4. **Open a pull request** against `main` and fill in the template. A draft pull request is a good way to ask for early feedback on a direction.

## What a pull request needs

- **One concern per pull request.** Unrelated refactors or reformatting go in their own pull request.
- **Tests.** A bug fix comes with a test that fails without it; a feature comes with tests of its public behavior. Never delete or disable a test to make a build pass: fix the cause, or explain in the pull request why the test was wrong.
- **Public API.** Every public type and member has XML documentation. A change to a public API is called out in the pull request; a breaking one needs a `BREAKING CHANGE:` footer and an entry in `CHANGELOG.md`.
- **Documentation.** Update `README.md` and `docs/` when behavior or usage changes. Examples must compile against the real API: never document an API that does not exist.
- **Changelog.** Add a line under `## [Unreleased]` in `CHANGELOG.md` for any user-visible change.
- **CI is green**: restore, build, tests, NativeAOT/trimming analyzers where they apply, and packaging.

## Review

A maintainer reviews every pull request. Expect questions about the public API, render modes (Static SSR, Interactive Server, WebAssembly, MAUI Blazor Hybrid), accessibility and NativeAOT compatibility: they are the places where a change that works in one app can break another. At least one maintainer approval and a green CI are required; the pull request is squash-merged, so its title must be a valid Conventional Commit. If a review asks for changes, push new commits to the same branch rather than force-pushing, so the reviewer can see what changed since their last pass.

## Versioning and releases

Klyroo.Spreadsheet follows [Semantic Versioning](https://semver.org/). While the version is `0.x`, minor versions may contain breaking changes, always listed in the changelog. [Versioning and migration](https://github.com/Klyroo/klyroo-stack/blob/main/docs/versioning.md) has the full policy: what the promise covers and how an API is removed. The version lives in `build/Version.props` (`VersionPrefix` / `VersionSuffix`) and is the same in the twelve Klyroo repositories, which release together. Maintainers release by bumping it in each of them, moving the `Unreleased` changelog entries under the new version, and running `build/tag-release.sh` from klyroo-stack: it checks that every repository is clean, on an up-to-date `main`, at that version and with a changelog section for it, then `--tag` creates the `v<version>` tags without pushing them. Pushing the tags starts the release workflows. Each one waits for the same tag in the sibling repositories and builds them at that tag, checks that the tag matches the version, builds, tests, packs, and waits for approval before publishing to NuGet and creating the GitHub Release.

## Issues

- **Bug**: use the bug template, with the package version, the render mode or platform, and a minimal reproduction (a small file that shows the problem helps most).
- **Feature**: use the feature template and describe the problem before the solution.
- **Documentation**: use the documentation template, with the page and what is wrong or missing.
- **Security**: never in a public issue; follow [SECURITY.md](./SECURITY.md).
- **Question**: ask on [Discord](https://klyroo.xyz/discord/) for a quick answer, or in [GitHub Discussions](https://github.com/Klyroo/klyroo-spreadsheet/discussions) when the answer should stay findable.

## Recognition

Once your first pull request is merged, your name appears in the [contributor graph](https://github.com/Klyroo/klyroo-spreadsheet/graphs/contributors) of the repository, and in the contributors image of the README the next time contrib.rocks refreshes it.

By contributing you agree that your contribution is licensed under the [MIT License](./LICENSE) and that you follow the [Code of Conduct](./CODE_OF_CONDUCT.md).
