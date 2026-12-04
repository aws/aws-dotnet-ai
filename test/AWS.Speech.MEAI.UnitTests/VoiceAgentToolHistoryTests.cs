// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

#if NET8_0_OR_GREATER
using Microsoft.Extensions.AI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace AWS.Speech.MEAI;

public class VoiceAgentToolHistoryTests
{
    [Fact]
    [Trait("UnitTest", "Speech")]
    public async Task RunAsync_ToolTurn_PersistsFunctionCallAndResultIntoHistory()
    {
        // Repro for LA-11 (multi-turn tool-agent re-invocation loop). When the caller composes function
        // invocation (IChatClient.AsBuilder().UseFunctionInvocation()), the per-turn response the pipeline
        // streams includes the model's FunctionCallContent (assistant) and the executed FunctionResultContent
        // (tool) as content on updates whose .Text is empty. The pipeline must persist those into the
        // conversation history so the NEXT turn's model sees that the tool already ran. Today ProcessTurnAsync
        // keeps only accumulated TEXT (VoiceAgentPipeline.cs: `if (string.IsNullOrEmpty(delta)) continue;` and
        // `history.Add(new ChatMessage(ChatRole.Assistant, accumulated.ToString()))`), so the tool call/result
        // are dropped. The model then has no record it already filed the claim and re-invokes the tool.
        //
        // This test drives two user turns through the real pipeline with a scripted chat that mirrors exactly
        // what UseFunctionInvocation streams on a tool turn, and asserts that turn 2's history carries the
        // turn-1 tool call + result. Pre-fix those are absent -> RED; the fix persists the full turn -> GREEN.
        var stt = new TwoTurnStt("file a claim for order one two three", "yes that's everything");
        var chat = new ToolTurnChat();
        var tts = new EchoTts();

        var agent = new VoiceAgent(stt, chat, tts,
            new VoiceAgentOptions { Instructions = "You file delivery claims." });
        using var mic = new MemoryStream(new byte[] { 0 });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        await foreach (var _ in agent.RunAsync(mic, timeout.Token))
        {
            // Drain; we assert on what the chat received, not on the emitted updates.
        }

        // The chat was called once per user turn.
        Assert.Equal(2, chat.ReceivedHistories.Count);

        // Turn 2's history (what the model sees on the follow-up) must carry the turn-1 tool exchange.
        var turn2History = chat.ReceivedHistories[1];
        Assert.Contains(turn2History, m => m.Contents.OfType<FunctionCallContent>().Any());
        Assert.Contains(turn2History, m => m.Contents.OfType<FunctionResultContent>().Any());
    }

    // ---- test doubles ----

    // Emits two final user utterances back-to-back, then ends the stream.
    private sealed class TwoTurnStt : ISpeechToTextClient
    {
        private readonly string _first;
        private readonly string _second;

        public TwoTurnStt(string first, string second) { _first = first; _second = second; }

        public Task<SpeechToTextResponse> GetTextAsync(Stream a, SpeechToTextOptions? o, CancellationToken ct) =>
            throw new NotImplementedException();

        public async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
            Stream audioSpeechStream, SpeechToTextOptions? options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new SpeechToTextResponseUpdate(_first) { Kind = SpeechToTextResponseUpdateKind.TextUpdated };
            yield return new SpeechToTextResponseUpdate(_second) { Kind = SpeechToTextResponseUpdateKind.TextUpdated };
            await Task.Yield();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }

    // Mirrors what FunctionInvokingChatClient streams on a tool turn: on turn 1 it surfaces the model's
    // function call and the executed function result as content on text-empty updates, then the final text.
    // On turn 2 it just answers. Records a snapshot of the history it was handed on each call.
    private sealed class ToolTurnChat : IChatClient
    {
        public List<List<ChatMessage>> ReceivedHistories { get; } = new();
        public int CallCount => ReceivedHistories.Count;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> m, ChatOptions? o, CancellationToken ct) =>
            throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            ReceivedHistories.Add(messages.ToList());

            if (CallCount == 1)
            {
                var args = new Dictionary<string, object?> { ["orderNumber"] = "123" };
                yield return new ChatResponseUpdate(ChatRole.Assistant,
                    new List<AIContent> { new FunctionCallContent("call-1", "file_claim", args) });
                yield return new ChatResponseUpdate(ChatRole.Tool,
                    new List<AIContent> { new FunctionResultContent("call-1", "Claim CLM-2500 filed for order 123.") });
                yield return new ChatResponseUpdate(ChatRole.Assistant, "Claim C L M two five zero zero is filed.");
                await Task.Yield();
                yield break;
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, "Great, you're all set.");
            await Task.Yield();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }

    private sealed class EchoTts : ITextToSpeechClient
    {
        public Task<TextToSpeechResponse> GetAudioAsync(string t, TextToSpeechOptions? o, CancellationToken ct) =>
            throw new NotImplementedException();

        public async IAsyncEnumerable<TextToSpeechResponseUpdate> GetStreamingAudioAsync(
            string text, TextToSpeechOptions? options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            yield return new TextToSpeechResponseUpdate(new List<AIContent> { new DataContent(bytes, "audio/lpcm") })
            {
                Kind = TextToSpeechResponseUpdateKind.AudioUpdating,
            };
            await Task.Yield();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }
}
#endif
