using Bunit;
using Klyroo.Spreadsheet.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

/// <summary>What the log tells a developer about a mistake that renders without an error.</summary>
public class SpreadsheetWarningsTests
{
    private sealed class LogLines : ILoggerFactory, ILogger
    {
        public List<string> Lines { get; } = [];
        public void AddProvider(ILoggerProvider provider) { }
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add($"{logLevel}: {formatter(state, exception)}");
        }
    }

    private static (BunitContext Context, LogLines Log) Start(bool interactive, string environment = "Development")
    {
        var log = new LogLines();
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new SpreadsheetWarnings(log, () => environment));
        context.Services.AddKlyrooSpreadsheet();
        context.SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        return (context, log);
    }

    private sealed class PriceRow
    {
        public string? Sku { get; set; }
    }

    private static SpreadsheetImporter NewImporter() => new SpreadsheetImporter<PriceRow>(SpreadsheetSchema.For<PriceRow>(s => s.Column(r => r.Sku)));

    [Fact]
    public async Task A_wizard_on_a_static_page_is_said_once()
    {
        var (context, log) = Start(interactive: false);
        await using var _ = context;
        for (var i = 0; i < 2; i++) context.Render<KlySpreadsheetImport>(p => p.Add(c => c.Importer, NewImporter()).Add(c => c.Title, "Prices"));
        var line = Assert.Single(log.Lines);
        Assert.StartsWith("Warning: KlySpreadsheetImport \"Prices\" does not react to the user", line);
        Assert.Contains("@rendermode InteractiveServer", line);
    }

    [Theory]
    [InlineData(true, false, "Development")]
    [InlineData(false, true, "Development")]
    [InlineData(false, false, "Production")]
    public async Task A_page_that_is_or_becomes_interactive_and_production_say_nothing(bool interactive, bool prerendered, string environment)
    {
        var (context, log) = Start(interactive, environment);
        await using var _ = context;
        context.Render<KlySpreadsheetImport>(p =>
        {
            if (prerendered) p.SetAssignedRenderMode(RenderMode.InteractiveServer);
            p.Add(c => c.Importer, NewImporter());
        });
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task A_missing_registration_names_the_call()
    {
        await using var context = new BunitContext();
        context.SetRendererInfo(new RendererInfo("Static", false));
        Assert.Contains("AddKlyrooSpreadsheet()", Assert.Throws<InvalidOperationException>(() => context.Render<KlySpreadsheetImport>(p => p.Add(c => c.Importer, NewImporter()))).Message);
    }
}
