# Klyroo.Spreadsheet

A .NET library that imports CSV, TSV, Excel (`.xlsx` and `.xls`) and pasted spreadsheet data into your application, with column mapping, value mapping and row validation, for developers who build onboarding and bulk-edit screens.

[![CI](https://github.com/klyroo/klyroo-spreadsheet/actions/workflows/ci.yml/badge.svg)](https://github.com/klyroo/klyroo-spreadsheet/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/Klyroo.Spreadsheet.svg)](https://www.nuget.org/packages/Klyroo.Spreadsheet)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/klyroo/klyroo-spreadsheet/blob/main/LICENSE) [![Docs](https://img.shields.io/badge/docs-spreadsheet.klyroo.xyz-14b8a6)](https://spreadsheet.klyroo.xyz/) [![Discord](https://img.shields.io/badge/discord-join%20the%20community-5865F2?logo=discord&logoColor=white)](https://klyroo.xyz/discord/) [![Good first issues](https://img.shields.io/github/issues/Klyroo/klyroo-spreadsheet/good%20first%20issue?label=good%20first%20issues&color=7057ff)](https://github.com/Klyroo/klyroo-spreadsheet/issues?q=is%3Aopen+label%3A%22good+first+issue%22)

[![The Klyroo.Spreadsheet playground: the five-step import wizard on a messy product CSV whose column names are on row 3, the schema rules on the left, the row issues below the wizard and the Razor code on the right](https://raw.githubusercontent.com/Klyroo/klyroo-spreadsheet/main/.github/assets/playground-light.png)](https://klyroo.xyz/playground/spreadsheet/)

**[Documentation](https://spreadsheet.klyroo.xyz/)** · **[Open the playground](https://klyroo.xyz/playground/spreadsheet/)** · [Getting started](docs/getting-started.md) · [Guides](docs/guides.md) · [Contributing](CONTRIBUTING.md) · **[Discord](https://klyroo.xyz/discord/)**

User files rarely match your model: the header is on row 3, a column is named differently, a status says "Gold" where you expect "pro". Klyroo.Spreadsheet puts the engine that deals with this in a headless package you can unit test, and adds a Blazor wizard on top of it. The engine runs anywhere .NET 10 or .NET 11 runs, and the wizard runs in Blazor Web Apps and .NET MAUI Blazor Hybrid.

## Why Klyroo.Spreadsheet

A schema typed by your row class and one `SpreadsheetImporter` give you the import screen you would otherwise write from scratch, including the parts that decide whether users finish an import or give up:

- **It finds the header where users left it.** The importer scans the first 20 rows of each sheet for the header row and compares headers ignoring case, accents, extra spaces, a trailing `*` and a trailing `(required)`, against the column label and the aliases you list, so a title row above the header or "Prix HT" instead of "Unit price" does not send the user back to edit the file.
- **One answer fixes every row with the same unknown value.** A choice cell that matches no option ("Gold" when your list has `pro`) becomes a question the user answers once (map it, leave it empty, skip the rows or create the value), and the answer applies to every row that has that value.
- **Users correct the data where they see the errors.** Each cell is parsed to its type and checked by your rules, and the review lets users edit a cell, leave rows out and filter by issue without touching the source file, so the person who has the data fixes it instead of exporting the file again.
- **Refused rows stay in the wizard.** Importable rows go to your callback in batches, the rows your server refuses come back as errors on those rows, and a retry sends only them, so a partial failure never imports an accepted row twice.
- **Files are read as untrusted input.** The `.xlsx` and `.xls` readers use the base class library only, refuse a workbook of more than 2,000,000 cells or 32 Mi (33,554,432) characters of text, and throw an `InvalidDataException` on a damaged file, and the template and invalid rows exports guard against CSV formula injection, so an upload endpoint does not need a third-party parser.
- **The engine is plain C# you can test.** Everything the wizard does is a method of the importer, so you can unit test a schema with xUnit alone and build your own screen on the same state.

The [playground](https://klyroo.xyz/playground/spreadsheet/) runs the real wizard in your browser on a bundled product file with a banner, French headers and bad rows (as CSV or as a two-sheet Excel workbook), or on a file of your own: switch the schema rules and watch the row issues, the typed rows and the Razor code follow.

## What you can build

| You want | Start with |
| :--- | :--- |
| A contact import that accepts exports with a title row and renamed headers | [Cope with banners, renamed headers and wrong sheets](docs/guides.md#cope-with-banners-renamed-headers-and-wrong-sheets) |
| A catalog import where the values of the file map to your own codes | [Resolve unknown select values](docs/guides.md#resolve-unknown-select-values) |
| A bulk edit that updates the records you already store instead of duplicating them | [Handle duplicates and existing records](docs/guides.md#handle-duplicates-and-existing-records) |
| An import that saves rows through your API in batches and retries the refused ones | [Submit in batches and retry rejected rows](docs/guides.md#submit-in-batches-and-retry-rejected-rows) |
| A monthly upload of the same export, mapped once and reused | [Remember a column mapping](docs/guides.md#remember-a-column-mapping) |
| Rows pasted from Excel or Google Sheets instead of a file | [Let users paste rows in Blazor](docs/guides.md#let-users-paste-rows-in-blazor) |
| Workbooks with several sheets, in `.xlsx` or legacy `.xls` | [Read an Excel file](docs/guides.md#read-an-excel-file) |
| Unit tests of your schema and your import page | [Test an import](docs/guides.md#test-an-import) |

## Features

- **Header and sheet detection**: scans the first 20 rows of a sheet and picks the row where most schema columns match, so title rows above the header are skipped.
- **Forgiving column matching**: compares headers ignoring case, accents, extra spaces, a trailing `*` and a trailing `(required)`, against the column key, its label and any aliases you list.
- **Column suggestions**: when a required column has no match, proposes an unused file column if at least 80% of up to 30 sampled cells parse and pass the rules, and applies it only when you call `AssignColumn`.
- **Typed parsing and rules**: text, number (either decimal mark), date, boolean and select columns, with built-in `Email`, `Pattern`, `Min`, `Max` and `Between` rules, custom rules and a cross-field `ValidateRow` callback.
- **Unknown value questions**: turns select cells that match no option into questions you answer by mapping, leaving empty, skipping the rows or creating the value, or resolves them automatically with a per-column policy.
- **Duplicates and existing records**: detects repeated keys inside the file, keeps the first or last, and marks rows whose key already exists as updates, skips or errors.
- **Inline correction**: edits cells, replaces a value in a whole column (`ReplaceInColumn`, or the opt-in `FindAndReplace` panel of the review), discards and restores rows, filters the review by tab, severity, issue and text, all without touching the source file. With `KeyboardNavigation="Grid"` the review is an ARIA grid edited like a spreadsheet: arrows, Enter or F2, type to replace, Enter and Tab to commit and move.
- **12 languages**: the wizard, its validation messages and its screen reader announcements follow the Klyroo.UI locale (English, French and German reviewed, nine drafts), and any text can be changed per locale.
- **Large files**: parses a file once and then updates only the rows a change concerns, so editing a cell of a 50,000-row file takes milliseconds, and the wizard pages its review table and caps an import at 10,000 rows by default.
- **Saved mappings**: stores the column mapping and value answers of an import as JSON (source-generated, AOT-safe) and applies them automatically to the next file with the same headers.
- **Batched submit with retry**: sends importable rows to your callback in batches, shows the rows the server refused as errors on those rows, and sends only them again. Each submit returns a report per batch, and an opt-in `OnRollbackAsync` removes the batches already saved when a later one fails.

## Packages

| Package | Description |
| :--- | :--- |
| [`Klyroo.Spreadsheet.Core`](https://www.nuget.org/packages/Klyroo.Spreadsheet.Core) | The import engine: parsing, matching, validation and submit. No UI dependency. |
| [`Klyroo.Spreadsheet`](https://www.nuget.org/packages/Klyroo.Spreadsheet) | The `KlySpreadsheetImport` wizard for Blazor and .NET MAUI Blazor Hybrid, built on [Klyroo.UI](https://github.com/klyroo/klyroo-ui). Includes the Core package. |

For native .NET MAUI apps without a `BlazorWebView`, the repository also includes [`Klyroo.Spreadsheet.Maui`](src/Klyroo.Spreadsheet.Maui/README.md) (built from source over `Klyroo.Spreadsheet.Core` and `Klyroo.UI.Maui`).

## Prerequisites

To use the library in an app:

- **The .NET 10 or .NET 11 SDK**, and an app that targets `net10.0` or `net11.0`. The packages are prereleases, so every `dotnet add package` command needs `--prerelease`.
- **`Klyroo.Spreadsheet.Core`** alone (the importer and the `.xlsx` and `.xls` readers) runs in any .NET 10 or .NET 11 app. It has no package dependency on .NET 11, and brings `Microsoft.Extensions.Logging.Abstractions` on .NET 10.
- **A Blazor app** for `Klyroo.Spreadsheet`: a Blazor Web App or a .NET MAUI Blazor Hybrid app. The wizard, including the file picker, needs an interactive render mode (Interactive Server, WebAssembly or Auto). In a WebAssembly or Auto app, register the services in the server project and in the `.Client` project.
- **Klyroo.UI set up in the app.** `Klyroo.Spreadsheet` brings the Klyroo.UI package, and `AddKlyrooSpreadsheet()` registers its services, but the layout still needs the Klyroo.UI stylesheets in `<head>` and `<KlyApp>` around the body, as described in the [Klyroo.UI installation](https://github.com/klyroo/klyroo-ui#installation).
- **A browser with the native popover API**, which Klyroo.UI uses: Chrome and Edge 114, Safari 17 or Firefox 125, or later. In a .NET MAUI app, that means iOS or Mac Catalyst 17, or an Android System WebView 114 or later.
- **Network access on the first build** only if your app self-hosts web fonts (`KlyrooFont`), uses icons outside the built-in set, or compiles Tailwind (`KlyrooTailwind`): the build downloads them once and caches them under `obj/klyroo`. Node.js is not needed.

To build this repository you need the .NET 11 SDK (a newer SDK works too, see `global.json`) and a clone of `klyroo-ui` in the same parent folder: some projects reference it by relative path (`../klyroo-ui/...`). See [Contributing](https://github.com/klyroo/klyroo-spreadsheet/blob/main/CONTRIBUTING.md).

## Installation

```bash
dotnet add package Klyroo.Spreadsheet.Core --prerelease   # engine only
dotnet add package Klyroo.Spreadsheet --prerelease        # engine and Blazor wizard
```

For the Blazor wizard, register the services in `Program.cs` (or `MauiProgram.cs`), import the namespace in `_Imports.razor`, and load the stylesheets after the ones of Klyroo.UI:

```csharp
using Klyroo.Spreadsheet;

builder.Services.AddKlyrooSpreadsheet();
```

```razor
@using Klyroo.Spreadsheet
```

```razor
<link rel="stylesheet" href="@Assets["_content/Klyroo.UI/klyroo.preflight.css"]" />
<link rel="stylesheet" href="@Assets["_content/Klyroo.UI/klyroo.css"]" />
<link rel="stylesheet" href="@Assets["_content/Klyroo.Spreadsheet/klyroo-spreadsheet.css"]" />
```

## Quick start

Headless, with `Klyroo.Spreadsheet.Core`:

```csharp
using Klyroo.Spreadsheet;

var schema = SpreadsheetSchema.For<PriceRow>(s =>
{
    s.Column(r => r.Sku, c => c.Label("SKU").Required());
    s.Column(r => r.Price, c => c.Label("Unit price").DecimalSeparator(',').Required().Rule(SpreadsheetRule.Min(0m)));
    s.Column(r => r.Currency, c => c.Options(
    [
        new SpreadsheetOption<Currency>(Currency.Eur, "Euro", ["€"]),
        new SpreadsheetOption<Currency>(Currency.Usd, "US dollar", ["$"]),
    ]));
    s.OnSubmit = rows =>
    {
        foreach (var row in rows)
        {
            Console.WriteLine($"{row.Value.Sku}: {row.Value.Price} {row.Value.Currency}");
        }
        return Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(null);
    };
});

var importer = new SpreadsheetImporter<PriceRow>(schema);
importer.LoadText("SKU;Unit price;Currency\nA-1;12,50;€\nA-2;-3;USD", "prices.csv");

Console.WriteLine(importer.ImportableRows.Count); // 1
Console.WriteLine(importer.InvalidRows.Count);    // 1: A-2 has a negative price

await importer.SubmitAsync();

public enum Currency { Eur, Usd }

public sealed class PriceRow
{
    public string? Sku { get; set; }
    public decimal Price { get; set; }
    public Currency Currency { get; set; }
}
```

The schema is typed by a row class. Each column is a property picked with a member expression, and its kind follows the property type: text for `string`, a number for `int`, `decimal` and the other numeric types, yes or no for `bool`, a date for `DateOnly`, `DateTime` and `DateTimeOffset`, and a choice for an enum or for any column with `Options`. A property that cannot hold an empty cell (`decimal`, `bool`, an enum) is required, so use `decimal?` when the cell may stay empty. The callbacks receive `SpreadsheetRow<PriceRow>`, which carries the parsed row in `Value`.

In Blazor, give the same importer to `KlySpreadsheetImport`. Users choose or drop a CSV, TSV, `.xlsx` or `.xls` file on its first step (the extensions of the schema's `Accept`, those four by default), or paste rows copied from a spreadsheet:

```razor
@page "/prices/import"
@rendermode InteractiveServer

<KlySpreadsheetImport Importer="_importer" Title="Import prices" />

@code {
    private SpreadsheetImporter<PriceRow> _importer = default!;

    protected override void OnInitialized()
    {
        _importer = new SpreadsheetImporter<PriceRow>(SpreadsheetSchema.For<PriceRow>(s =>
        {
            s.Column(r => r.Sku, c => c.Label("SKU").Required());
            s.Column(r => r.Price, c => c.Required());
            s.OnSubmit = SaveAsync;
        }));
    }

    private Task<IReadOnlyList<SpreadsheetRejectedRow>?> SaveAsync(IReadOnlyList<SpreadsheetRow<PriceRow>> rows)
    {
        // Persist rows.Select(r => r.Value) here. Return the rows the server refused, or null.
        return Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(null);
    }
}
```

`KlySpreadsheetImport` takes the non-generic `SpreadsheetImporter`, because it reads and edits cells as text and never touches your row type, so a `SpreadsheetImporter<PriceRow>` is passed as it is.

## Documentation

| | |
| :--- | :--- |
| [Getting started](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/getting-started.md) | Step-by-step first integration |
| [Guides](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/guides.md) | Task-oriented recipes |
| [Concepts](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/concepts.md) | How the library works |
| [Platforms](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/platforms.md) | Render modes, .NET MAUI, NativeAOT |
| [API reference](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/api-reference.md) | Every public type and member |
| [FAQ](https://github.com/klyroo/klyroo-spreadsheet/blob/main/docs/faq.md) | Troubleshooting and limitations |

## Compatibility

- .NET 10 and .NET 11: the packages target `net10.0` and `net11.0`, and building this repository needs the .NET 11 SDK (`global.json`).
- `Klyroo.Spreadsheet.Core` has no package dependencies on `net11.0` (on `net10.0` it depends on `Microsoft.Extensions.Logging.Abstractions`) and is marked `IsTrimmable` and `IsAotCompatible`.
- `Klyroo.Spreadsheet` needs an interactive render mode (Interactive Server, WebAssembly or Auto): the component handles events through Blazor, so under Static SSR it renders but does not respond.
- `Klyroo.Spreadsheet` declares the `browser`, `ios`, `android`, `maccatalyst` and `windows` platforms for .NET MAUI Blazor Hybrid.
- Delimited text (CSV, TSV, semicolon-separated), `.xlsx` workbooks and legacy `.xls` workbooks (Excel 97 to 2003) are read. Formulas are not evaluated, and password-protected or Excel 5.0/95 `.xls` files are refused.

## Klyroo ecosystem

Klyroo is a family of independent .NET libraries that compose. Each one has its own repository, versions and releases.

| Library | Description |
| :--- | :--- |
| [Klyroo.UI](https://github.com/klyroo/klyroo-ui) | Accessible Blazor components for the web and .NET MAUI Blazor Hybrid, styled with Tailwind CSS v4 |
| [Klyroo.Query](https://github.com/klyroo/klyroo-query) | Typed query model, URL state sync, and IQueryable / EF Core execution |
| [Klyroo.Table](https://github.com/klyroo/klyroo-table) | Data lists with table and card-grid layouts, filters, selection and actions |
| [Klyroo.Form](https://github.com/klyroo/klyroo-form) | Schema-driven forms, validation and wizards |
| [Klyroo.Dashboard](https://github.com/klyroo/klyroo-dashboard) | Dashboard controller, filters and Blazor blocks: stats, gauges, charts, tables and feeds |
| [Klyroo.Display](https://github.com/klyroo/klyroo-display) | Code highlighting, secret and file list components, media player controls and file preview |
| **[Klyroo.Spreadsheet](https://github.com/klyroo/klyroo-spreadsheet)** | Import wizard for CSV, TSV, Excel and pasted data, with column and value mapping |
| [Klyroo.Guides](https://github.com/klyroo/klyroo-guides) | In-app guides: step-by-step tours across pages, a getting started checklist and progress per user |
| [Klyroo.Agent](https://github.com/klyroo/klyroo-agent) | Bridge that lets AI agents read and act on Klyroo forms, dashboards and imports |
| [Klyroo.Hotkey](https://github.com/klyroo/klyroo-hotkey) | Server-side .NET client for Hotkey cloud browsers, human handoffs and signed webhooks |
| [Klyroo.Stack](https://github.com/klyroo/klyroo-stack) | Meta-package, MCP documentation server and `dotnet new` templates |

## Contributing

Klyroo.Spreadsheet is built in the open, and a contribution of any size helps, from a typo in a guide to a new column type. A few places to start:

- **Pick a [good first issue](https://github.com/Klyroo/klyroo-spreadsheet/issues?q=is%3Aopen+label%3A%22good+first+issue%22).** Each one names the files to touch and how to check the result, and you can ask questions on the issue itself.
- **Review a translation.** Only the English, French and German texts of the wizard have been reviewed by a native speaker (`SpreadsheetLocales.ReviewedCodes`). If you read Arabic, Chinese, Dutch, Italian, Japanese, Portuguese (Portugal or Brazil), Russian or Spanish, a review of one file in `src/Klyroo.Spreadsheet/Localization` is a complete pull request.
- **Bring the native MAUI wizard closer to the Blazor one.** The [Klyroo.Spreadsheet.Maui README](src/Klyroo.Spreadsheet.Maui/README.md) lists the differences: there is no keyboard grid in the review, and Escape does not cancel a cell edit, for example.
- **Join the community on [Discord](https://klyroo.xyz/discord/).** Ask for help, show what you build with Klyroo, and talk with the people who write it.
- **Improve the documentation.** Every page of [spreadsheet.klyroo.xyz](https://spreadsheet.klyroo.xyz/) has an "Edit this page" link to its Markdown file in `docs/`, and a question in [Discussions](https://github.com/Klyroo/klyroo-spreadsheet/discussions) shows us where the docs fall short.

[CONTRIBUTING.md](https://github.com/klyroo/klyroo-spreadsheet/blob/main/CONTRIBUTING.md) walks you from a fresh clone to an open pull request, with a map of the code. Please follow the [code of conduct](https://github.com/klyroo/klyroo-spreadsheet/blob/main/CODE_OF_CONDUCT.md), and report security issues privately as described in [SECURITY.md](https://github.com/klyroo/klyroo-spreadsheet/blob/main/SECURITY.md).

The [contributor graph](https://github.com/Klyroo/klyroo-spreadsheet/graphs/contributors) lists everyone who has helped build Klyroo.Spreadsheet.

[![Contributors to Klyroo.Spreadsheet](https://contrib.rocks/image?repo=Klyroo/klyroo-spreadsheet)](https://github.com/Klyroo/klyroo-spreadsheet/graphs/contributors)

## License

[MIT](https://github.com/klyroo/klyroo-spreadsheet/blob/main/LICENSE)
