using System;
using System.Globalization;

namespace FmManagerRp.Adapter.Interop;

/// <summary>
/// FM names reference pairs and record members with four-character codes stored as numbers, the
/// first character in the highest byte ("dref" is 1685218662).
/// </summary>
public static class FourCharacterCode
{
    public static uint Of(string code)
    {
        if (code is null || code.Length != 4)
        {
            throw new ArgumentException("A four-character code has exactly four characters.", nameof(code));
        }

        uint value = 0;
        foreach (var character in code)
        {
            if (character > 0x7F)
            {
                throw new ArgumentException("A four-character code is ASCII.", nameof(code));
            }

            value = (value << 8) | character;
        }

        return value;
    }

    /// <summary>The code as text when every byte is printable, otherwise the number.</summary>
    public static string Describe(uint value)
    {
        Span<char> characters = stackalloc char[4];
        for (var index = 0; index < 4; index++)
        {
            var character = (char)((value >> (24 - (8 * index))) & 0xFF);
            if (character < 0x20 || character > 0x7E)
            {
                return value.ToString(CultureInfo.InvariantCulture);
            }

            characters[index] = character;
        }

        return new string(characters);
    }
}
