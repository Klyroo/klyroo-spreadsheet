using System.Collections.Concurrent;
using System.Globalization;

namespace Klyroo.Spreadsheet.Maui;

/// <summary>
/// The built-in texts of the native wizard, one set per locale of Klyroo.UI: the sets of the Blazor package (<c>Klyroo.Spreadsheet.SpreadsheetLocales</c>), with the
/// texts only the native wizard has. Until your app sets <see cref="SpreadsheetTexts.Current"/>, the wizard uses the set of the UI culture of the app
/// (<see cref="CultureInfo.CurrentUICulture"/>, which <c>KlyCulture.Set</c> of Klyroo.UI.Maui changes), picked by <see cref="Resolve"/>.
/// </summary>
public static partial class SpreadsheetLocales
{
    private static IReadOnlyDictionary<string, SpreadsheetTexts>? _tables;
    private static readonly ConcurrentDictionary<string, SpreadsheetTexts> Resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every set by locale code: the codes of the locales of Klyroo.UI.</summary>
    public static IReadOnlyDictionary<string, SpreadsheetTexts> Tables => _tables ??= new Dictionary<string, SpreadsheetTexts>(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = En,
        ["fr"] = Fr,
        ["de"] = De,
        ["es"] = Es,
        ["it"] = It,
        ["pt"] = Pt,
        ["pt-BR"] = PtBr,
        ["nl"] = Nl,
        ["ja"] = Ja,
        ["zh-Hans"] = ZhCn,
        ["ar"] = Ar,
        ["ru"] = Ru,
    };

    /// <summary>The codes whose texts were reviewed by a native speaker. The other sets are drafts waiting for review.</summary>
    public static IReadOnlyList<string> ReviewedCodes { get; } = (string[])["en", "fr", "de"];

    /// <summary>English.</summary>
    public static SpreadsheetTexts En { get; } = new();

    /// <summary>The set of a culture: the set of its code ("pt-BR"), else of its parent languages ("zh-CN" gets "zh-Hans", "pt-PT" gets "pt"), else English.</summary>
    /// <param name="culture">The culture. The UI culture of the current thread when <see langword="null"/>.</param>
    /// <returns>The texts of the culture.</returns>
    public static SpreadsheetTexts Resolve(CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentUICulture;
        return Resolved.GetOrAdd(culture.Name, static (_, c) => Tables[CodeOf(c)], culture);
    }

    /// <summary>The code of the set a culture gets: its own code or the first of its parents that has a set, else <c>en</c>.</summary>
    internal static string CodeOf(CultureInfo culture)
    {
        for (var current = culture; current.Name.Length > 0; current = current.Parent)
        {
            foreach (var key in Tables.Keys)
            {
                if (string.Equals(key, current.Name, StringComparison.OrdinalIgnoreCase)) return key;
            }
        }
        return "en";
    }

    // A count with its thousands grouped by the separator of the language, without culture data (an app may run with invariant globalization).
    internal static string Grouped(int n, string separator) =>
        n.ToString("N0", CultureInfo.InvariantCulture).Replace(",", separator, StringComparison.Ordinal);

    // Russian plural forms: one (1, 21, 31...), few (2-4, 22-24...), many (the rest, 11-14 included).
    internal static string RussianPlural(int n, string one, string few, string many)
    {
        var mod10 = Math.Abs(n) % 10;
        var mod100 = Math.Abs(n) % 100;
        if (mod10 == 1 && mod100 != 11) return one;
        return mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? few : many;
    }

    // Arabic plural forms after a number: the singular for 1, 2 and 11-99 (the counted noun stays singular), the plural for 0 and 3-10.
    internal static string ArabicPlural(int n, string singular, string plural)
    {
        var mod100 = Math.Abs(n) % 100;
        return mod100 is >= 3 and <= 10 || n == 0 ? plural : singular;
    }
}
