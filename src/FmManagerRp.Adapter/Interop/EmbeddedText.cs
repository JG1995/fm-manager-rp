using System;
using System.Text;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// Text as the game hands it over: plain text with links to its records woven in. A link is the
/// character 0x01, base64 data that names the record and carries a hint, 0x02, the visible text,
/// and 0x01 again. A person's name, a club's name and most other names arrive as one such link.
/// </summary>
/// <remarks>
/// The format was established live by the Sensible Shortlists project, whose parser this follows,
/// and seen again in this plugin's trace of 2026-12-31.
/// </remarks>
internal static class EmbeddedText
{
    private const char LinkEdge = '\u0001';
    private const char DataEnd = '\u0002';

    /// <summary>The text a reader sees: every link replaced by its visible text, everything else as it is.</summary>
    public static string Plain(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        if (text.IndexOf(LinkEdge) < 0)
        {
            return text;
        }

        var plain = new StringBuilder(text.Length);
        var position = 0;
        while (position < text.Length)
        {
            var start = text.IndexOf(LinkEdge, position);
            var dataEnd = start < 0 ? -1 : text.IndexOf(DataEnd, start + 1);
            var end = dataEnd < 0 ? -1 : text.IndexOf(LinkEdge, dataEnd + 1);
            if (end < 0)
            {
                // No complete link is left; what remains is text.
                break;
            }

            // An edge with another edge before its data ends opens no link; the next one may.
            var nextEdge = text.IndexOf(LinkEdge, start + 1);
            if (nextEdge < dataEnd)
            {
                plain.Append(text, position, nextEdge - position);
                position = nextEdge;
                continue;
            }

            plain.Append(text, position, start - position).Append(text, dataEnd + 1, end - dataEnd - 1);
            position = end + 1;
        }

        return plain.Append(text, position, text.Length - position).ToString();
    }
}
