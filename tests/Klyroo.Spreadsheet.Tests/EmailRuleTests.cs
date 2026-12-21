using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class EmailRuleTests
{
    // The expression the rule used to run: the check must accept exactly what it accepted.
    private static readonly Regex Reference = new(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$");

    [Theory]
    [InlineData("ada@example.com")]
    [InlineData("a@b.cc")]
    [InlineData("a.b+c@sub.example.org")]
    [InlineData("a@b.c")]
    [InlineData("a@.cc")]
    [InlineData("a@b..")]
    [InlineData("a@b.cc.")]
    [InlineData("a@bcc")]
    [InlineData("@b.cc")]
    [InlineData("a@")]
    [InlineData("a@@b.cc")]
    [InlineData("a@b@c.dd")]
    [InlineData("a b@c.dd")]
    [InlineData("a@b.c d")]
    [InlineData("a@b.cc\n")]
    [InlineData("a@b.cc\n\n")]
    [InlineData("a@b.cc\t")]
    [InlineData("a@b\u00A0.cc")]
    [InlineData("a@b.\u2028cc")]
    [InlineData("é@ü.日本")]
    [InlineData("")]
    [InlineData("a@b...cc")]
    [InlineData("a@.b.cc")]
    public void It_accepts_what_the_former_expression_accepted(string text)
    {
        Assert.Equal(Reference.IsMatch(text), SpreadsheetRule.Email().Check(text));
    }

    [Fact]
    public void A_long_hostile_cell_is_checked_in_linear_time()
    {
        // The former expression backtracked quadratically on this shape: about 10 s for 16,000 characters, hours for a megabyte.
        var cell = "a@" + new string('.', 1_000_000) + "@";
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Email, c => c.Label("Email").Rule(SpreadsheetRule.Email()))));

        var watch = Stopwatch.StartNew();
        importer.LoadText("Email\n" + cell);

        Assert.True(watch.Elapsed < TimeBudget.Of(TimeSpan.FromSeconds(30)), $"The check took {watch.Elapsed}.");
        Assert.Equal("email", Assert.Single(importer.AllRows[0].Issues).Code);
    }
}
