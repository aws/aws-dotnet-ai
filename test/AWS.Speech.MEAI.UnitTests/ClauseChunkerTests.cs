// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

#if NET8_0_OR_GREATER
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace AWS.Speech.MEAI;

public class ClauseChunkerTests
{
    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_EmptyBuffer_ReturnsZero()
    {
        Assert.Equal(0, ClauseChunker.NextClauseBoundary(new StringBuilder()));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_ShortBoundaryBelowMinimum_ReturnsZero()
    {
        // Comma at index 5 (6 chars) is below MinClauseLength = 12; no flush yet.
        Assert.Equal(0, ClauseChunker.NextClauseBoundary(new StringBuilder("Hello,")));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_FirstQualifyingBoundary_FlushesThroughIt()
    {
        var buffer = new StringBuilder("Hello, world. How are you?");
        // '.' sits at index 12; MinClauseLength = 12, so first qualifying boundary is at position 12.
        Assert.Equal(13, ClauseChunker.NextClauseBoundary(buffer));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_NoPunctuation_ReturnsZero()
    {
        Assert.Equal(0, ClauseChunker.NextClauseBoundary(new StringBuilder("a much longer buffer with no punctuation")));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_Newline_CountsAsBoundary()
    {
        // Newline at index 15 qualifies as a clause boundary.
        var buffer = new StringBuilder("first clause is\nnext clause");
        Assert.Equal(16, ClauseChunker.NextClauseBoundary(buffer));
    }

    // --- In-token punctuation must NOT split a token (numbers, times, currency, abbreviations, URLs) ---

    [Theory]
    [Trait("UnitTest", "Speech")]
    [InlineData("Founded over 2,000 years ago today.", "2,000")]       // thousands separator
    [InlineData("The value of pi is 3.14 exactly here.", "3.14")]      // decimal
    [InlineData("Meet me at 3:30 in the afternoon please.", "3:30")]   // time (colon)
    [InlineData("The total budget is $1,234.56 this year.", "$1,234.56")] // currency (comma + period)
    [InlineData("Please visit example.com for more details.", "example.com")] // URL
    [InlineData("Email me at a@b.com whenever you can.", "a@b.com")]   // email
    [InlineData("A team from the U.S. attended the summit.", "U.S.")]  // acronym with periods
    public void Chunk_KeepsInTokenPunctuationWhole(string text, string token)
    {
        // The token must appear intact within a single clause — never split across a boundary.
        Assert.Contains(Chunk(text), clause => clause.Contains(token));
    }

    // --- Real clause/sentence boundaries must STILL flush (regression guards) ---

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void Chunk_StillSplitsRealProseCommas()
    {
        var clauses = Chunk("Paris is famous for painting, literature, and philosophy worldwide.");
        // Commas followed by a space are genuine boundaries and must still produce multiple clauses.
        Assert.True(clauses.Count >= 3);
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void Chunk_StillSplitsRealSentenceBoundary()
    {
        var clauses = Chunk("That is the capital. The next topic is food.");
        Assert.Contains(clauses, clause => clause.TrimEnd().EndsWith("capital."));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void Chunk_FlushesWhenPeriodFollowedByClosingQuote()
    {
        var clauses = Chunk("She said \"the work is done.\" Then she left the office.");
        // A period before a closing quote still ends the clause (the quote char is silent in TTS and
        // may land on the next clause; what matters is that the sentence flushed rather than running on).
        Assert.True(clauses.Count >= 2);
        Assert.Contains(clauses, clause => clause.Contains("is done."));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void NextClauseBoundary_TrailingTerminatorAsLastChar_WaitsForNextChar()
    {
        // A '.' that is the last char buffered so far must not flush (could be mid-token, e.g. "3.");
        // the pipeline's end-of-turn tail flush handles a true end-of-text.
        Assert.Equal(0, ClauseChunker.NextClauseBoundary(new StringBuilder("The capital is Paris.")));
    }

    // Mirrors how VoiceAgentPipeline drains the chunker: flush at each boundary, then the tail at end of turn.
    private static List<string> Chunk(string text)
    {
        var buffer = new StringBuilder();
        var clauses = new List<string>();
        foreach (var ch in text)
        {
            buffer.Append(ch);
            int flush;
            while ((flush = ClauseChunker.NextClauseBoundary(buffer)) > 0)
            {
                clauses.Add(buffer.ToString(0, flush));
                buffer.Remove(0, flush);
            }
        }
        if (buffer.Length > 0)
        {
            clauses.Add(buffer.ToString());
        }

        return clauses;
    }
}
#endif
