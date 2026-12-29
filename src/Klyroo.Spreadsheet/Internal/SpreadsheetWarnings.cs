using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klyroo.Spreadsheet.Internal;

/// <summary>Says in the log, in Development and once, that an import wizard cannot work on a page without a render mode, and how to fix it.</summary>
internal sealed class SpreadsheetWarnings(ILoggerFactory? loggers, Func<string?> environment)
{
    private readonly ConcurrentDictionary<string, byte> _said = new(StringComparer.Ordinal);

    /// <summary>Only in Development: elsewhere nothing is checked.</summary>
    public bool Enabled { get; } = loggers is not null && string.Equals(environment(), "Development", StringComparison.OrdinalIgnoreCase);

    public static SpreadsheetWarnings Create(IServiceProvider services) => new(
        services.GetService<ILoggerFactory>(),
        () => Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));

    /// <summary>The wizard is on a page without a render mode: it shows its first step, and choosing a file does nothing.</summary>
    public void Static(string? title) => Say($"static|{title}",
        $"KlySpreadsheetImport{(title is null ? "" : $" \"{title}\"")} does not react to the user: its page is rendered statically, so choosing a file does nothing. Add @rendermode InteractiveServer (or InteractiveWebAssembly, InteractiveAuto) to the page.");

    // Once per mistake, and never more than a page of them.
    private void Say(string key, string message)
    {
        if (_said.Count >= 50 || !_said.TryAdd(key, 0)) return;
        loggers!.CreateLogger("Klyroo.Spreadsheet").LogWarning("{Message}", message);
    }
}
