using Bunit;

namespace Klyroo.Spreadsheet.Tests;

/// <summary>
/// The bUnit context of the tests that render <see cref="KlySpreadsheetImport"/>: the browser side of the review grid is set up and starts at once, as in a browser,
/// so the tests run with the defaults of the component.
/// </summary>
public abstract class SpreadsheetComponentTests : BunitContext
{
    protected const string ModulePath = "./_content/Klyroo.Spreadsheet/klyroo-spreadsheet.js";

    protected SpreadsheetComponentTests()
    {
        Module = JSInterop.SetupModule(ModulePath);
        Module.SetupVoid("gridNavigation", _ => true).SetVoidResult();
    }

    /// <summary>The JavaScript module of the package.</summary>
    protected BunitJSModuleInterop Module { get; }
}
