using Microsoft.Extensions.Logging;

namespace Klyroo.Spreadsheet;

internal static partial class SpreadsheetLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "Spreadsheet import: {Source} threw on {Count} row(s) in this pass (stopped for the rest of the read: {Stopped}). Each of those rows got a row.failed issue with a generic message. The first exception follows.")]
    public static partial void HostCallbackFailed(ILogger logger, string source, int count, bool stopped, Exception exception);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Spreadsheet import: the submit callback threw. The submit stopped, the rows accepted before stay accepted, and the uploader sees a generic message.")]
    public static partial void SubmitFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Spreadsheet import: an async check callback threw. The checks stopped, and the uploader sees a generic message.")]
    public static partial void CheckFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Spreadsheet import: the rollback callback did not finish (cancelled: {Cancelled}). The {Count} row(s) it had to remove stay accepted and are not sent again; what is left of them on the server is not known.")]
    public static partial void RollbackFailed(ILogger logger, bool cancelled, int count, Exception exception);
}
