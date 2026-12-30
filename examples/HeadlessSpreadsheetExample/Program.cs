using Klyroo.Spreadsheet;

// Klyroo.Spreadsheet.Core without a page: a file read into typed rows, checked, corrected and sent in batches,
// as a console tool or a background job does it. Run it with: dotnet run --project examples/HeadlessSpreadsheetExample
var stored = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase) { ["AB-123"] = new() { Sku = "AB-123" } };
var locked = new HashSet<string> { "EF-789" };

var schema = SpreadsheetSchema.For<Product>(s =>
{
    s.Key = "products";
    s.RowKey(s.Column(r => r.Sku, c => c
        .Label("SKU")
        .Example("AB-123")
        .Required()
        .Rule(SpreadsheetRule.Pattern("^[A-Z]{2}-[0-9]{3}$", "Use the form AB-123"))));
    s.Column(r => r.Available, c => c.Default(true));
    s.Column(r => r.Launch, c => c.DateFormats("dd/MM/yyyy"));
    s.Column(r => r.WeightKg, c => c
        .Label("Weight (kg)")
        .Rule(SpreadsheetRule.Max(30d, "Too heavy to ship", SpreadsheetIssueLevel.Warning)));

    // A SKU you already store becomes an update instead of a second product.
    s.ExistingRecords = stored;
    s.ExistingAction = SpreadsheetExistingAction.Update;

    // Two rows at a time. The rows the server refuses come back with their reason.
    s.BatchSize = 2;
    s.OnSubmitAsync = async (rows, cancellationToken) =>
    {
        await Task.Delay(10, cancellationToken); // call your API here
        Console.WriteLine($"  sent {string.Join(", ", rows.Select(r => $"{r.Value.Sku} ({r.Mode})"))}");
        return [.. rows.Where(r => locked.Contains(r.Value.Sku)).Select(r => new SpreadsheetRejectedRow(r.Index, "This product is locked", "Sku"))];
    };
});

var importer = new SpreadsheetImporter<Product>(schema);
importer.LoadText(
    """
    SKU,Available,Launch,Weight (kg)
    AB-123,oui,01/03/2026,12
    CD-456,,15/03/2026,45
    ef-789,no,20/03/2026,3
    """,
    "catalog.csv");

Console.WriteLine($"Importable: {importer.ImportableRows.Count}, Invalid: {importer.InvalidRows.Count}");
foreach (var row in importer.AllRows)
{
    foreach (var issue in row.Issues)
    {
        Console.WriteLine($"  line {row.Index + 2}, {issue.Level}: {issue.Message}"); // Index counts from 0, after the header
    }
}

// A cell is corrected as the review step of the component does it, and its row is checked again.
var wrong = importer.InvalidRows[0];
importer.EditCell(wrong.Index, "Sku", "EF-789");
Console.WriteLine($"After the correction: {importer.InvalidRows.Count} invalid");

Console.WriteLine("Submit");
await importer.SubmitAsync();
Console.WriteLine($"  {importer.ImportedCount} imported, {importer.RejectedCount} rejected: {importer.InvalidRows[0].Issues[0].Message}");

// The reason is gone: only the refused row is sent again.
locked.Clear();
Console.WriteLine("Retry");
await importer.RetryRejectedAsync();
Console.WriteLine($"  {importer.ImportedCount} imported, {importer.RejectedCount} rejected");

public sealed class Product
{
    public string Sku { get; set; } = "";

    public bool Available { get; set; }

    public DateOnly? Launch { get; set; }

    public double? WeightKg { get; set; }
}
