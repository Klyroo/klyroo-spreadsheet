using System.Globalization;

namespace Klyroo.Spreadsheet;

/// <summary>
/// The messages of the issues the library writes, in the languages of Klyroo.UI. The Blazor and the native wizard both take them from here, and an app without either
/// (an API that answers with the errors of a file) can use them too. The other texts of a wizard are in its own package.
/// </summary>
public static class SpreadsheetIssueLocales
{
    private static IReadOnlyDictionary<string, SpreadsheetIssueTexts>? _tables;

    /// <summary>Every set by locale code: the codes of the locales of Klyroo.UI.</summary>
    public static IReadOnlyDictionary<string, SpreadsheetIssueTexts> Tables => _tables ??= new Dictionary<string, SpreadsheetIssueTexts>(StringComparer.OrdinalIgnoreCase)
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

    /// <summary>The set of a culture: the set of its code ("pt-BR"), else of its parent languages ("zh-CN" gets "zh-Hans", "pt-PT" gets "pt"), else English.</summary>
    /// <param name="culture">The culture. The UI culture of the current thread when <see langword="null"/>.</param>
    /// <returns>The messages in that language.</returns>
    public static SpreadsheetIssueTexts Resolve(CultureInfo? culture = null)
    {
        for (var current = culture ?? CultureInfo.CurrentUICulture; current.Name.Length > 0; current = current.Parent)
        {
            if (Tables.TryGetValue(current.Name, out var texts)) return texts;
        }
        return En;
    }

    /// <summary>English.</summary>
    public static SpreadsheetIssueTexts En { get; } = new();

    /// <summary>Français (fr). Reviewed.</summary>
    public static SpreadsheetIssueTexts Fr { get; } = new()
    {
        Required = "Valeur obligatoire manquante",
        Number = text => $"« {text} » n’est pas un nombre",
        Boolean = text => $"« {text} » n’est ni oui ni non",
        Date = text => $"« {text} » n’est pas une date que cette colonne sait lire",
        ValueUnknown = text => $"« {text} » n’est pas une valeur connue · choisissez-la à l’étape Valeurs",
        ValueNotFound = text => $"« {text} » n’est pas une valeur connue",
        ValueSkipped = text => $"La valeur «\u00a0{text}\u00a0» est configurée pour exclure ses lignes",
        RowDuplicate = number => $"Même clé que la ligne {number}",
        RowExists = "Déjà enregistrée",
        RowFailed = "Cette ligne n’a pas pu être vérifiée",
        PatternTimeout = "Le format n’a pas pu être vérifié dans le temps imparti",
        Email = "Ce n’est pas une adresse e-mail",
        Pattern = "Format inattendu",
        Min = min => $"La valeur est inférieure à {min}",
        Max = max => $"La valeur est supérieure à {max}",
        Between = (min, max) => $"La valeur n’est pas comprise entre {min} et {max}",
        ExcelError = text => $"Le fichier contient l’erreur {text}",
        FormulaUncached = "Le fichier ne contient pas la valeur de cette formule",
    };

    /// <summary>Deutsch (de). Reviewed.</summary>
    public static SpreadsheetIssueTexts De { get; } = new()
    {
        Required = "Pflichtwert fehlt",
        Number = text => $"„{text}“ ist keine Zahl",
        Boolean = text => $"„{text}“ ist weder Ja noch Nein",
        Date = text => $"„{text}“ ist kein gültiges Datum für diese Spalte",
        ValueUnknown = text => $"„{text}“ ist kein bekannter Wert · im Schritt „Werte“ zuordnen",
        ValueNotFound = text => $"„{text}“ ist kein bekannter Wert",
        ValueSkipped = text => $"Ausgelassen: Zeilen mit „{text}“ werden nicht importiert",
        RowDuplicate = number => $"Gleicher Schlüssel wie Zeile {number}",
        RowExists = "Bereits gespeichert",
        RowFailed = "Diese Zeile konnte nicht geprüft werden",
        PatternTimeout = "Das Format konnte nicht rechtzeitig geprüft werden",
        Email = "Keine E-Mail-Adresse",
        Pattern = "Unerwartetes Format",
        Min = min => $"Wert liegt unter {min}",
        Max = max => $"Wert liegt über {max}",
        Between = (min, max) => $"Wert liegt nicht zwischen {min} und {max}",
        ExcelError = text => $"Die Datei enthält den Fehler {text}",
        FormulaUncached = "Die Datei enthält keinen Wert für diese Formel",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Español (es). Needs review.</summary>
    public static SpreadsheetIssueTexts Es { get; } = new()
    {
        Required = "Falta un valor obligatorio",
        Number = text => $"«{text}» no es un número",
        Boolean = text => $"«{text}» no es sí ni no",
        Date = text => $"«{text}» no es una fecha que esta columna lea",
        ValueUnknown = text => $"«{text}» no es un valor conocido · elígelo en Valores",
        ValueNotFound = text => $"«{text}» no es un valor conocido",
        ValueSkipped = text => $"Excluida: «{text}» está configurado para omitir sus filas",
        RowDuplicate = number => $"Misma clave que la fila {number}",
        RowExists = "Ya está guardada",
        RowFailed = "No se pudo comprobar esta fila",
        PatternTimeout = "No se pudo comprobar el formato a tiempo",
        Email = "No es una dirección de correo electrónico",
        Pattern = "Formato inesperado",
        Min = min => $"El valor es inferior a {min}",
        Max = max => $"El valor es superior a {max}",
        Between = (min, max) => $"El valor no está entre {min} y {max}",
        ExcelError = text => $"El archivo contiene el error {text}",
        FormulaUncached = "El archivo no contiene el valor de esta fórmula",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Italiano (it). Needs review.</summary>
    public static SpreadsheetIssueTexts It { get; } = new()
    {
        Required = "Valore obbligatorio mancante",
        Number = text => $"«{text}» non è un numero",
        Boolean = text => $"«{text}» non è né sì né no",
        Date = text => $"«{text}» non è una data che questa colonna sa leggere",
        ValueUnknown = text => $"«{text}» non è un valore noto · sceglilo in Valori",
        ValueNotFound = text => $"«{text}» non è un valore noto",
        ValueSkipped = text => $"Esclusa: «{text}» è impostato per ignorare le sue righe",
        RowDuplicate = number => $"Stessa chiave della riga {number}",
        RowExists = "Già registrata",
        RowFailed = "Non è stato possibile controllare questa riga",
        PatternTimeout = "Non è stato possibile verificare il formato in tempo",
        Email = "Non è un indirizzo e-mail",
        Pattern = "Formato imprevisto",
        Min = min => $"Il valore è inferiore a {min}",
        Max = max => $"Il valore è superiore a {max}",
        Between = (min, max) => $"Il valore non è compreso tra {min} e {max}",
        ExcelError = text => $"Il file contiene l’errore {text}",
        FormulaUncached = "Il file non contiene il valore di questa formula",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Português (pt). Needs review.</summary>
    public static SpreadsheetIssueTexts Pt { get; } = new()
    {
        Required = "Falta um valor obrigatório",
        Number = text => $"«{text}» não é um número",
        Boolean = text => $"«{text}» não é sim nem não",
        Date = text => $"«{text}» não é uma data que esta coluna leia",
        ValueUnknown = text => $"«{text}» não é um valor conhecido · escolha-o em Valores",
        ValueNotFound = text => $"«{text}» não é um valor conhecido",
        ValueSkipped = text => $"Excluída: «{text}» está definido para ignorar as suas linhas",
        RowDuplicate = number => $"Mesma chave que a linha {number}",
        RowExists = "Já está guardada",
        RowFailed = "Não foi possível verificar esta linha",
        PatternTimeout = "Não foi possível verificar o formato a tempo",
        Email = "Não é um endereço de e-mail",
        Pattern = "Formato inesperado",
        Min = min => $"O valor é inferior a {min}",
        Max = max => $"O valor é superior a {max}",
        Between = (min, max) => $"O valor não está entre {min} e {max}",
        ExcelError = text => $"O ficheiro contém o erro {text}",
        FormulaUncached = "O ficheiro não contém o valor desta fórmula",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Português do Brasil (pt-BR). Needs review.</summary>
    public static SpreadsheetIssueTexts PtBr { get; } = new()
    {
        Required = "Falta um valor obrigatório",
        Number = text => $"“{text}” não é um número",
        Boolean = text => $"“{text}” não é sim nem não",
        Date = text => $"“{text}” não é uma data que esta coluna lê",
        ValueUnknown = text => $"“{text}” não é um valor conhecido · escolha-o em Valores",
        ValueNotFound = text => $"“{text}” não é um valor conhecido",
        ValueSkipped = text => $"Deixada de fora: “{text}” está configurado para ignorar suas linhas",
        RowDuplicate = number => $"Mesma chave da linha {number}",
        RowExists = "Já está salva",
        RowFailed = "Não foi possível verificar esta linha",
        PatternTimeout = "Não foi possível verificar o formato a tempo",
        Email = "Não é um endereço de e-mail",
        Pattern = "Formato inesperado",
        Min = min => $"O valor é menor que {min}",
        Max = max => $"O valor é maior que {max}",
        Between = (min, max) => $"O valor não está entre {min} e {max}",
        ExcelError = text => $"O arquivo contém o erro {text}",
        FormulaUncached = "O arquivo não contém o valor desta fórmula",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Nederlands (nl). Needs review.</summary>
    public static SpreadsheetIssueTexts Nl { get; } = new()
    {
        Required = "Verplichte waarde ontbreekt",
        Number = text => $"‘{text}’ is geen getal",
        Boolean = text => $"‘{text}’ is geen ja of nee",
        Date = text => $"‘{text}’ is geen datum die deze kolom leest",
        ValueUnknown = text => $"‘{text}’ is geen bekende waarde · kies hem bij Waarden",
        ValueNotFound = text => $"‘{text}’ is geen bekende waarde",
        ValueSkipped = text => $"Overgeslagen: ‘{text}’ staat ingesteld om zijn rijen over te slaan",
        RowDuplicate = number => $"Dezelfde sleutel als rij {number}",
        RowExists = "Al opgeslagen",
        RowFailed = "Deze rij kon niet worden gecontroleerd",
        PatternTimeout = "Het formaat kon niet op tijd worden gecontroleerd",
        Email = "Geen e-mailadres",
        Pattern = "Onverwacht formaat",
        Min = min => $"Waarde is lager dan {min}",
        Max = max => $"Waarde is hoger dan {max}",
        Between = (min, max) => $"Waarde ligt niet tussen {min} en {max}",
        ExcelError = text => $"Het bestand bevat de fout {text}",
        FormulaUncached = "Het bestand bevat geen waarde voor deze formule",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>日本語 (ja). Needs review.</summary>
    public static SpreadsheetIssueTexts Ja { get; } = new()
    {
        Required = "必須の値がありません",
        Number = text => $"「{text}」は数値ではありません",
        Boolean = text => $"「{text}」は「はい」でも「いいえ」でもありません",
        Date = text => $"「{text}」はこの列で読み取れる日付ではありません",
        ValueUnknown = text => $"「{text}」は未知の値です · 「値」の手順で選択してください",
        ValueNotFound = text => $"「{text}」は未知の値です",
        ValueSkipped = text => $"除外: 「{text}」はその行をスキップする設定です",
        RowDuplicate = number => $"{number}行目と同じキーです",
        RowExists = "すでに保存されています",
        RowFailed = "この行を確認できませんでした",
        PatternTimeout = "形式を時間内に確認できませんでした",
        Email = "メールアドレスではありません",
        Pattern = "想定外の形式です",
        Min = min => $"値が{min}未満です",
        Max = max => $"値が{max}を超えています",
        Between = (min, max) => $"値が{min}から{max}の範囲外です",
        ExcelError = text => $"ファイルにエラー {text} が含まれています",
        FormulaUncached = "この数式の値がファイルに保存されていません",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>简体中文 (zh-Hans). Needs review.</summary>
    public static SpreadsheetIssueTexts ZhCn { get; } = new()
    {
        Required = "缺少必填值",
        Number = text => $"“{text}”不是数字",
        Boolean = text => $"“{text}”不是“是”或“否”",
        Date = text => $"“{text}”不是此列可识别的日期",
        ValueUnknown = text => $"“{text}”不是已知的值 · 请在“值”步骤中选择",
        ValueNotFound = text => $"“{text}”不是已知的值",
        ValueSkipped = text => $"已排除：“{text}”被设置为跳过其所在的行",
        RowDuplicate = number => $"与第 {number} 行的键相同",
        RowExists = "已存在",
        RowFailed = "无法检查此行",
        PatternTimeout = "无法在规定时间内检查格式",
        Email = "不是电子邮件地址",
        Pattern = "格式不符合预期",
        Min = min => $"值小于 {min}",
        Max = max => $"值大于 {max}",
        Between = (min, max) => $"值不在 {min} 到 {max} 之间",
        ExcelError = text => $"文件中包含错误 {text}",
        FormulaUncached = "文件中没有此公式的值",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>العربية (ar). Needs review.</summary>
    public static SpreadsheetIssueTexts Ar { get; } = new()
    {
        Required = "قيمة إلزامية مفقودة",
        Number = text => $"«{text}» ليس رقمًا",
        Boolean = text => $"«{text}» ليس نعم أو لا",
        Date = text => $"«{text}» ليس تاريخًا يقرأه هذا العمود",
        ValueUnknown = text => $"«{text}» ليست قيمة معروفة · اخترها في خطوة القيم",
        ValueNotFound = text => $"«{text}» ليست قيمة معروفة",
        ValueSkipped = text => $"مستبعد: تم ضبط «{text}» على تخطي صفوفه",
        RowDuplicate = number => $"المفتاح نفسه في الصف {number}",
        RowExists = "محفوظ بالفعل",
        RowFailed = "تعذر التحقق من هذا الصف",
        PatternTimeout = "تعذر التحقق من الصيغة في الوقت المناسب",
        Email = "ليس عنوان بريد إلكتروني",
        Pattern = "صيغة غير متوقعة",
        Min = min => $"القيمة أقل من {min}",
        Max = max => $"القيمة أكبر من {max}",
        Between = (min, max) => $"القيمة ليست بين {min} و{max}",
        ExcelError = text => $"يحتوي الملف على الخطأ {text}",
        FormulaUncached = "لا يحتوي الملف على قيمة لهذه الصيغة",
    };

    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Русский (ru). Needs review.</summary>
    public static SpreadsheetIssueTexts Ru { get; } = new()
    {
        Required = "Не указано обязательное значение",
        Number = text => $"«{text}» не является числом",
        Boolean = text => $"«{text}» не является значением «да» или «нет»",
        Date = text => $"«{text}» не является датой, которую читает этот столбец",
        ValueUnknown = text => $"Неизвестное значение «{text}» · выберите его на шаге «Значения»",
        ValueNotFound = text => $"Неизвестное значение «{text}»",
        ValueSkipped = text => $"Исключена: для «{text}» выбран пропуск строк",
        RowDuplicate = number => $"Тот же ключ, что в строке {number}",
        RowExists = "Уже сохранено",
        RowFailed = "Не удалось проверить эту строку",
        PatternTimeout = "Не удалось проверить формат за отведённое время",
        Email = "Это не адрес электронной почты",
        Pattern = "Неожиданный формат",
        Min = min => $"Значение меньше {min}",
        Max = max => $"Значение больше {max}",
        Between = (min, max) => $"Значение не входит в диапазон от {min} до {max}",
        ExcelError = text => $"В файле содержится ошибка {text}",
        FormulaUncached = "В файле нет значения этой формулы",
    };
}
