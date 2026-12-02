// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

#if NET8_0_OR_GREATER
using System.Text;

namespace AWS.Speech.MEAI;

/// <summary>
/// Removes characters that a text-to-speech engine would vocalize as a name rather than speak — chiefly
/// emoji and other pictographic glyphs (for example, Amazon Polly reads an emoji aloud as "... emoji").
/// Ordinary text, digits, punctuation, and currency/math symbols (for example <c>$</c>, <c>%</c>, <c>€</c>)
/// are preserved. Applied by the VoiceAgent pipeline to spoken text only; it never alters the assistant
/// text surfaced to the caller, and the standalone speech clients remain faithful to their input.
/// </summary>
internal static class SpeechTextSanitizer
{
    /// <summary>Returns <paramref name="text"/> with emoji/pictographic glyphs removed and surrounding whitespace tidied.</summary>
    public static string StripNonSpeakable(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        bool removedAny = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsNonSpeakable(rune))
            {
                removedAny = true;
                continue;
            }

            sb.Append(rune.ToString());
        }

        // Nothing stripped: return the original instance so faithful text is never reallocated or altered.
        return removedAny ? CollapseSpaces(sb.ToString()) : text;
    }

    // Emoji / pictographic Unicode ranges that TTS verbalizes as names. Deliberately excludes letters,
    // digits, ASCII punctuation, and symbols a TTS reads meaningfully (currency, %, (c)/(r)/(tm), math).
    private static bool IsNonSpeakable(System.Text.Rune rune)
    {
        int c = rune.Value;
        return (c >= 0x1F000 && c <= 0x1FAFF)   // misc symbols & pictographs, supplemental, extended-A, flags, skin tones
            || (c >= 0x2600 && c <= 0x26FF)      // miscellaneous symbols
            || (c >= 0x2700 && c <= 0x27BF)      // dingbats
            || (c >= 0x2B00 && c <= 0x2BFF)      // miscellaneous symbols and arrows
            || (c >= 0xFE00 && c <= 0xFE0F)      // variation selectors
            || c == 0x200D                       // zero-width joiner (emoji sequences)
            || c == 0x20E3;                       // combining enclosing keycap
    }

    // Collapse runs of spaces/tabs left where glyphs were removed, and trim; newlines are preserved.
    private static string CollapseSpaces(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool prevSpace = false;
        foreach (char ch in s)
        {
            bool isSpace = ch == ' ' || ch == '\t';
            if (isSpace)
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                }

                prevSpace = true;
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }

        return sb.ToString().Trim();
    }
}
#endif
