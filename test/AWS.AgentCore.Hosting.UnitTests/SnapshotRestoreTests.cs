// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.Http.Json;
using AWS.AgentCore.Hosting.Internal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace AWS.AgentCore.Hosting.UnitTests;

public class SnapshotRestoreTests
{
    [Fact]
    public void Guard_ReseedsOncePerSession()
    {
        var reseeds = 0;
        var guard = new SnapshotRestoreGuard(() => { reseeds++; return true; });

        guard.OnInvocation("session-a");
        guard.OnInvocation("session-a");
        Assert.Equal(1, reseeds);

        guard.OnInvocation("session-b");
        Assert.Equal(2, reseeds);
    }

    [Fact]
    public void Guard_WithoutSessionId_DoesNotReseed()
    {
        var reseeds = 0;
        var guard = new SnapshotRestoreGuard(() => { reseeds++; return true; });

        guard.OnInvocation(null);

        Assert.Equal(0, reseeds);
    }

    [Fact]
    public async Task Guard_ConcurrentFirstRequests_WaitForTheReseed()
    {
        var reseeds = 0;
        var reseedDone = false;
        var guard = new SnapshotRestoreGuard(() =>
        {
            Interlocked.Increment(ref reseeds);
            Thread.Sleep(100);
            reseedDone = true;
            return true;
        });

        var callers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            guard.OnInvocation("session-a");
            return reseedDone;
        }));
        var seenDone = await Task.WhenAll(callers);

        Assert.Equal(1, reseeds);
        Assert.All(seenDone, Assert.True);
    }

    [Fact]
    public void OpenSslRandom_OnLinux_Reseeds()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "OpenSSL reseeding only applies on Linux.");

        Assert.True(OpenSslRandom.TryReseed());
    }

    [Fact]
    public void TraceIdGenerator_IsInstalledWhenUnset_AndProducesUniqueIds()
    {
        var original = Activity.TraceIdGenerator;
        try
        {
            Activity.TraceIdGenerator = null;
            SnapshotSafeTraceIdGenerator.InstallIfUnset();

            Assert.NotNull(Activity.TraceIdGenerator);
            var ids = Enumerable.Range(0, 1000).Select(_ => Activity.TraceIdGenerator!().ToHexString()).ToHashSet();
            Assert.Equal(1000, ids.Count);
            Assert.DoesNotContain(new string('0', 32), ids);
        }
        finally
        {
            Activity.TraceIdGenerator = original;
        }
    }

    [Fact]
    public void TraceIdGenerator_KeepsGeneratorTheApplicationSet()
    {
        var original = Activity.TraceIdGenerator;
        try
        {
            Func<ActivityTraceId> custom = () => ActivityTraceId.CreateRandom();
            Activity.TraceIdGenerator = custom;

            SnapshotSafeTraceIdGenerator.InstallIfUnset();

            Assert.Same(custom, Activity.TraceIdGenerator);
        }
        finally
        {
            Activity.TraceIdGenerator = original;
        }
    }

    [Fact]
    public async Task InvocationsEndpoint_ReseedsOnFirstRequestOfASession()
    {
        var ct = TestContext.Current.CancellationToken;
        var reseeds = 0;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(new Mock<IChatClient>().Object);
        builder.Services.AddLogging();
        builder.Services.AddSingleton(new SnapshotRestoreGuard(() => { reseeds++; return true; }));
        await using var app = builder.Build();
        app.MapAgentCore<TestRequest>((TestRequest request) => Task.FromResult("ok"));
        await app.StartAsync(ct);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        async Task InvokeAsync(string sessionId)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "/invocations")
            {
                Content = JsonContent.Create(new TestRequest("hi"))
            };
            message.Headers.Add("X-Amzn-Bedrock-AgentCore-Runtime-Session-Id", sessionId);
            (await client.SendAsync(message, ct)).EnsureSuccessStatusCode();
        }

        await InvokeAsync("session-a");
        await InvokeAsync("session-a");
        Assert.Equal(1, reseeds);

        await InvokeAsync("session-b");
        Assert.Equal(2, reseeds);
    }
}
