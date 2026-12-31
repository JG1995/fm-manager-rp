using System;

namespace FmManagerRp.Adapter.Interop;

/// <summary>Why a call into the game failed, fit to show to the user.</summary>
internal static class GameFailure
{
    /// <summary>
    /// The reason in one line. A call made by reflection wraps what the game threw, and the message
    /// of a game exception goes on with its native stack trace.
    /// </summary>
    public static string Reason(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = (exception.InnerException ?? exception).Message;
        var firstLineEnd = message.IndexOfAny(new[] { '\r', '\n' });
        return firstLineEnd < 0 ? message : message[..firstLineEnd];
    }
}
