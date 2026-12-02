// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

#if NET8_0_OR_GREATER
using System.Text;

namespace AWS.Speech.MEAI;

/// <summary>
/// Finds clause boundaries in streaming assistant text so the pipeline can send completed clauses to
/// text-to-speech while the model is still writing later ones. This keeps time-to-first-audio low.
/// </summary>
internal static class ClauseChunker
{
    /// <summary>Minimum clause length in characters; guards against flushing single-word fragments.</summary>
    internal const int MinClauseLength = 12;

    /// <summary>
    /// Returns the length of the prefix of <paramref name="buffer"/> that should be flushed as a clause,
    /// or 0 if no boundary meets the minimum length yet.
    /// </summary>
    /// <remarks>
    /// Walks from <see cref="MinClauseLength"/> - 1 onwards so short fragments never trigger a flush.
    /// Returns at the first boundary that qualifies so first-audio latency stays low.
    /// </remarks>
    public static int NextClauseBoundary(StringBuilder buffer)
    {
        for (int i = MinClauseLength - 1; i < buffer.Length; i++)
        {
            switch (buffer[i])
            {
                case '?':
                case '!':
                case ';':
                case '\n':
                    // Sentence/clause terminators are always boundaries.
                    return i + 1;
                case '.':
                case ',':
                case ':':
                    // Only a boundary when NOT inside a token: the punctuation must be followed by
                    // whitespace or a closing quote/bracket. This keeps numbers (2,000 / 3.14 / 3:30),
                    // currency ($1,234.56), abbreviations/acronyms (U.S., i.e.) and URLs/emails
                    // (example.com, a@b.com) intact, while still flushing genuine clause and sentence
                    // boundaries, which carry a trailing space. When the terminator is the last char
                    // buffered so far we wait for the next character rather than risk splitting a token
                    // mid-stream; VoiceAgentPipeline flushes any remaining tail at end of turn.
                    if (i + 1 < buffer.Length && IsBoundaryFollower(buffer[i + 1]))
                    {
                        return i + 1;
                    }

                    break;
            }
        }
        return 0;
    }

    /// <summary>
    /// A <c>.</c>, <c>,</c>, or <c>:</c> is a real clause boundary only when the next character ends the
    /// token: whitespace, or a closing quote/bracket. Otherwise the punctuation is inside a token
    /// (number, abbreviation, URL) and must not trigger a flush.
    /// </summary>
    private static bool IsBoundaryFollower(char c) =>
        char.IsWhiteSpace(c) || c is '"' or '\'' or ')' or ']' or '}';
}
#endif
