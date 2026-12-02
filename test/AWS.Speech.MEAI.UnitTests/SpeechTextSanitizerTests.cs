// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

#if NET8_0_OR_GREATER
using Xunit;

namespace AWS.Speech.MEAI;

public class SpeechTextSanitizerTests
{
    [Fact]
    [Trait("UnitTest", "Speech")]
    public void StripNonSpeakable_RemovesEmoji_KeepsWords()
    {
        // \U0001F5FC = Tokyo tower, \U0001F950 = croissant.
        var result = SpeechTextSanitizer.StripNonSpeakable("Paris \U0001F5FC is lovely \U0001F950!");
        Assert.DoesNotContain("\U0001F5FC", result);
        Assert.DoesNotContain("\U0001F950", result);
        Assert.Contains("Paris", result);
        Assert.Contains("lovely", result);
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void StripNonSpeakable_RemovesMiscSymbolsAndDingbats()
    {
        // ✨ = sparkles, ❤ = heavy heart.
        var result = SpeechTextSanitizer.StripNonSpeakable("Great ✨ job ❤ team");
        Assert.DoesNotContain("✨", result);
        Assert.DoesNotContain("❤", result);
        Assert.Contains("Great", result);
        Assert.Contains("team", result);
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void StripNonSpeakable_RemovesSkinToneAndZwjSequences()
    {
        // thumbs-up + skin tone, and a ZWJ family sequence.
        var result = SpeechTextSanitizer.StripNonSpeakable("\U0001F44D\U0001F3FD nice \U0001F468‍\U0001F469 done");
        Assert.Contains("nice", result);
        Assert.Contains("done", result);
        foreach (var rune in result.EnumerateRunes())
        {
            Assert.True(rune.Value < 0x1F000, $"unexpected pictographic rune U+{rune.Value:X} survived");
        }
    }

    [Theory]
    [Trait("UnitTest", "Speech")]
    [InlineData("The budget is $1,234.56 total.")]       // currency + decimal
    [InlineData("Up 2.5% from last year.")]              // percent
    [InlineData("Meet at 3:30 p.m. sharp.")]             // time
    [InlineData("It costs €50 or £40 abroad.")] // euro / pound currency symbols
    [InlineData("Hello, world. It works!")]              // plain punctuation
    public void StripNonSpeakable_LeavesSpeakableTextUnchanged(string text)
    {
        Assert.Equal(text, SpeechTextSanitizer.StripNonSpeakable(text));
    }

    [Fact]
    [Trait("UnitTest", "Speech")]
    public void StripNonSpeakable_CollapsesSpacesLeftByRemovedGlyphs()
    {
        Assert.Equal("a b", SpeechTextSanitizer.StripNonSpeakable("a \U0001F5FC b"));
    }

    [Theory]
    [Trait("UnitTest", "Speech")]
    [InlineData("")]
    [InlineData(null)]
    public void StripNonSpeakable_NullOrEmpty_ReturnsInput(string? text)
    {
        Assert.Equal(text, SpeechTextSanitizer.StripNonSpeakable(text!));
    }
}
#endif
