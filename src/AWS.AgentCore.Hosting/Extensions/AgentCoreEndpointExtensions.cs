// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

using AWS.AgentCore.Hosting;
using AWS.AgentCore.Hosting.Internal;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Extension methods for mapping AgentCore endpoints on <see cref="IEndpointRouteBuilder"/>.
/// </summary>
public static class AgentCoreEndpointExtensions
{
    /// <summary>
    /// Maps the required AgentCore Runtime endpoints onto the application's route table.
    /// This is the main entry point for handling agent invocations from the AgentCore Runtime.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The AgentCore Runtime communicates with your application using a simple HTTP-based service contract.
    /// This method registers two endpoints that satisfy that contract:
    /// </para>
    /// <list type="bullet">
    ///   <item>
    ///     <term><c>POST /invocations</c></term>
    ///     <description>
    ///     Called by the AgentCore Runtime to invoke your agent. The request body is deserialized as
    ///     <typeparamref name="TRequest"/> and passed to the <paramref name="handler"/>. Additional
    ///     parameters on the handler are resolved automatically using Minimal API-style binding:
    ///     <see cref="AgentCoreRuntimeContext"/> from AgentCore headers, <see cref="CancellationToken"/>
    ///     from the request, <see cref="HttpContext"/> directly, and any other type from the DI container.
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <term><c>GET /ping</c></term>
    ///     <description>
    ///     A health-check endpoint used by the AgentCore Runtime to verify the application is running.
    ///     Returns <c>{"status":"Healthy","time_of_last_update":&lt;unix_timestamp&gt;}</c> by default.
    ///     Supply a custom <paramref name="pingHandler"/> to override this behavior.
    ///     </description>
    ///   </item>
    /// </list>
    /// <para>
    /// The handler's return type determines the response format:
    /// </para>
    /// <list type="bullet">
    ///   <item><description>
    ///     <c>Task&lt;string&gt;</c> or <c>string</c> — JSON response: <c>{"message":"...","timestamp":"..."}</c>
    ///   </description></item>
    ///   <item><description>
    ///     <c>IAsyncEnumerable&lt;string&gt;</c> — SSE streaming: each chunk sent as
    ///     <c>data: {"chunk":"..."}\n\n</c>, followed by a final
    ///     <c>data: {"message":"...","done":true}\n\n</c>
    ///   </description></item>
    /// </list>
    /// <para>
    /// The <paramref name="handler"/> delegate uses Minimal API-style parameter binding.
    /// Each parameter is resolved automatically based on its type:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><typeparamref name="TRequest"/> — deserialized from the JSON request body.</description></item>
    ///   <item><description><see cref="AgentCoreRuntimeContext"/> — populated from AgentCore HTTP headers.</description></item>
    ///   <item><description><see cref="CancellationToken"/> — the request's cancellation token.</description></item>
    ///   <item><description><see cref="HttpContext"/> — the raw HTTP context.</description></item>
    ///   <item><description>Any other type — resolved from the DI container via <c>RequestServices</c>.</description></item>
    /// </list>
    /// <para>
    /// Parameters can appear in any order and are all optional — include only what you need.
    /// </para>
    /// <para>
    /// Pair this method with <c>AddAgentCore</c> which registers
    /// the required services (<see cref="AgentCoreOptions"/>) and configures the listening port.
    /// </para>
    /// <para>
    /// See <see href="https://docs.aws.amazon.com/bedrock-agentcore/latest/devguide/runtime-http-protocol-contract.html">AgentCore Runtime service contract</see>
    /// for the full specification of the endpoints and expected behavior.
    /// </para>
    /// </remarks>
    /// <typeparam name="TRequest">
    /// The type to deserialize the request body into (e.g., <c>record PromptRequest(string? Prompt)</c>).
    /// </typeparam>
    /// <param name="app">The endpoint route builder.</param>
    /// <param name="handler">
    /// An asynchronous handler delegate. Return <see cref="Task{String}"/> for a JSON response,
    /// or <see cref="IAsyncEnumerable{String}"/> for SSE streaming.
    /// Parameters are bound from the request body, AgentCore headers, DI container, or the HTTP context.
    /// </param>
    /// <param name="pingHandler">
    /// An optional delegate for the <c>GET /ping</c> health-check endpoint. When <c>null</c>
    /// (the default), a built-in handler returns <c>{"status":"Healthy","time_of_last_update":...}</c>.
    /// When provided, the delegate uses the same Minimal API-style DI binding as <paramref name="handler"/>
    /// (except <typeparamref name="TRequest"/> and <see cref="AgentCoreRuntimeContext"/> are
    /// not available). The return value is serialized as JSON.
    /// </param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for further chaining.</returns>
    /// <example>
    /// <code>
    /// // Non-streaming — returns JSON
    /// app.MapAgentCore&lt;PromptRequest&gt;(async (PromptRequest request, IChatClient chatClient, CancellationToken ct) =>
    /// {
    ///     var response = await chatClient.GetResponseAsync(request.Prompt, ct);
    ///     return response.Text;
    /// });
    ///
    /// // Streaming — returns SSE
    /// app.MapAgentCore&lt;PromptRequest&gt;(async IAsyncEnumerable&lt;string&gt;
    ///     (PromptRequest request, IChatClient chatClient, [EnumeratorCancellation] CancellationToken ct) =>
    /// {
    ///     await foreach (var chunk in chatClient.StreamAsync(request.Prompt, ct))
    ///         yield return chunk;
    /// });
    ///
    /// // Custom ping handler
    /// app.MapAgentCore&lt;PromptRequest&gt;(
    ///     handler: async (PromptRequest request) => "response",
    ///     pingHandler: () => new { status = "Healthy", time_of_last_update = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
    /// </code>
    /// </example>
    [RequiresUnreferencedCode("This overload uses reflection-based parameter binding and DynamicInvoke. For NativeAOT, use the strongly-typed overload with JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    [RequiresDynamicCode("This overload uses reflection-based parameter binding and DynamicInvoke. For NativeAOT, use the strongly-typed overload with JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    public static IEndpointRouteBuilder MapAgentCore<TRequest>(
        this IEndpointRouteBuilder app,
        Delegate handler,
        Delegate? pingHandler = null)
    {
        var bindingPlan = ParameterBindingPlan.Create<TRequest>(handler);

        app.MapPost("/invocations", async (HttpContext httpContext) =>
        {
            var request = await JsonSerializer.DeserializeAsync<TRequest>(httpContext.Request.Body, JsonSerializerOptions.Web, httpContext.RequestAborted);
            if (request is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonErrorResponse("Invalid request body."),
                    AgentCoreJsonContext.Default.JsonErrorResponse);
                return;
            }

            var context = AgentCoreRuntimeContext.FromHttpContext(httpContext);
            httpContext.RequestServices.GetService<SnapshotRestoreGuard>()?.OnInvocation(context.SessionId);
            AgentCoreRuntimeContextProvider.CurrentContext = context;
            using var activity = AgentCoreActivitySource.StartInvocation(context.SessionId);
            var stopwatch = Stopwatch.StartNew();
            string? errorType = null;

            try
            {
                var args = bindingPlan.ResolveArguments(request, httpContext);

                if (bindingPlan.IsStreaming)
                {
                    await StreamingResponseWriter.WriteStreamingResponseAsync(httpContext, handler, args);
                }
                else
                {
                    var result = await bindingPlan.InvokeAsync(handler, args);
                    await httpContext.Response.WriteAsJsonAsync(
                        new JsonMessageResponse(result, DateTime.UtcNow),
                        AgentCoreJsonContext.Default.JsonMessageResponse);
                }
            }
            catch (Exception ex)
            {
                errorType = ex.GetType().FullName;
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                activity?.AddException(ex);
                throw;
            }
            finally
            {
                AgentCoreMetrics.RecordInvocationDuration(
                    stopwatch.Elapsed.TotalSeconds, errorType);
            }
        });

        if (pingHandler is not null)
        {
            var pingBindingPlan = PingBindingPlan.Create(pingHandler);

            app.MapGet("/ping", async (HttpContext httpContext) =>
            {
                var args = pingBindingPlan.ResolveArguments(httpContext);
                var result = await pingBindingPlan.InvokeAsync(pingHandler, args);
                await httpContext.Response.WriteAsJsonAsync(result);
            });
        }
        else
        {
            app.MapGet("/ping", () => Results.Json(
                new PingResponse("Healthy", DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
                AgentCoreJsonContext.Default.PingResponse));
        }

        MapInfoEndpoint(app);

        return app;
    }

    /// <summary>
    /// Maps the required AgentCore Runtime endpoints with a strongly-typed handler signature.
    /// This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload
    /// that accepts <see cref="JsonSerializerContext"/>.
    /// </summary>
    /// <typeparam name="TRequest">The type to deserialize the request body into.</typeparam>
    /// <param name="app">The endpoint route builder.</param>
    /// <param name="handler">
    /// A strongly-typed handler that receives the request, runtime context, service provider, and cancellation token.
    /// </param>
    /// <param name="pingHandler">Optional custom ping handler. When <c>null</c>, returns the default healthy response.</param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for further chaining.</returns>
    [RequiresUnreferencedCode("This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload that accepts JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    [RequiresDynamicCode("This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload that accepts JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    public static IEndpointRouteBuilder MapAgentCore<TRequest>(
        this IEndpointRouteBuilder app,
        Func<TRequest, AgentCoreRuntimeContext, IServiceProvider, CancellationToken, Task<string>> handler,
        Func<IServiceProvider, CancellationToken, Task<object?>>? pingHandler = null)
    {
        app.MapPost("/invocations", async (HttpContext httpContext) =>
        {
            var request = await JsonSerializer.DeserializeAsync<TRequest>(httpContext.Request.Body, JsonSerializerOptions.Web, httpContext.RequestAborted);
            if (request is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonErrorResponse("Invalid request body."),
                    AgentCoreJsonContext.Default.JsonErrorResponse);
                return;
            }

            var context = AgentCoreRuntimeContext.FromHttpContext(httpContext);
            httpContext.RequestServices.GetService<SnapshotRestoreGuard>()?.OnInvocation(context.SessionId);
            AgentCoreRuntimeContextProvider.CurrentContext = context;

            using var activity = AgentCoreActivitySource.StartInvocation(context.SessionId);
            var stopwatch = Stopwatch.StartNew();
            string? errorType = null;

            try
            {
                var result = await handler(request, context, httpContext.RequestServices, httpContext.RequestAborted);
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonMessageResponse(result, DateTime.UtcNow),
                    AgentCoreJsonContext.Default.JsonMessageResponse);
            }
            catch (Exception ex)
            {
                errorType = ex.GetType().FullName;
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                activity?.AddException(ex);
                throw;
            }
            finally
            {
                AgentCoreMetrics.RecordInvocationDuration(
                    stopwatch.Elapsed.TotalSeconds, errorType);
            }
        });

        MapPingEndpoint(app, pingHandler);
        MapInfoEndpoint(app);

        return app;
    }

    /// <summary>
    /// Maps the required AgentCore Runtime endpoints with a strongly-typed handler signature.
    /// This overload is NativeAOT-compatible — no reflection or dynamic invocation is used.
    /// </summary>
    /// <typeparam name="TRequest">
    /// The type to deserialize the request body into.
    /// </typeparam>
    /// <param name="app">The endpoint route builder.</param>
    /// <param name="handler">
    /// A strongly-typed handler that receives the request, runtime context, service provider, and cancellation token.
    /// Use <c>services.GetRequiredService&lt;T&gt;()</c> to resolve dependencies.
    /// </param>
    /// <param name="jsonContext">
    /// A source-generated <see cref="JsonSerializerContext"/> annotated with
    /// <c>[JsonSerializable(typeof(TRequest))]</c>. Used for NativeAOT-compatible JSON deserialization.
    /// </param>
    /// <param name="pingHandler">Optional custom ping handler that writes the response directly. When <c>null</c>, returns the default healthy response.</param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for further chaining.</returns>
    /// <example>
    /// <code>
    /// app.MapAgentCore&lt;PromptRequest&gt;(
    ///     async (request, context, services, ct) =>
    ///     {
    ///         var chatClient = services.GetRequiredService&lt;IChatClient&gt;();
    ///         return "response";
    ///     },
    ///     AppJsonContext.Default);
    /// </code>
    /// </example>
    public static IEndpointRouteBuilder MapAgentCore<TRequest>(
        this IEndpointRouteBuilder app,
        Func<TRequest, AgentCoreRuntimeContext, IServiceProvider, CancellationToken, Task<string>> handler,
        JsonSerializerContext jsonContext,
        Func<IServiceProvider, CancellationToken, Task<object?>>? pingHandler = null)
    {
        var requestTypeInfo = (JsonTypeInfo<TRequest>)jsonContext.GetTypeInfo(typeof(TRequest))!;

        app.MapPost("/invocations", async (HttpContext httpContext) =>
        {
            var request = await JsonSerializer.DeserializeAsync(httpContext.Request.Body, requestTypeInfo, httpContext.RequestAborted);
            if (request is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonErrorResponse("Invalid request body."),
                    AgentCoreJsonContext.Default.JsonErrorResponse);
                return;
            }

            var context = AgentCoreRuntimeContext.FromHttpContext(httpContext);
            httpContext.RequestServices.GetService<SnapshotRestoreGuard>()?.OnInvocation(context.SessionId);
            AgentCoreRuntimeContextProvider.CurrentContext = context;

            using var activity = AgentCoreActivitySource.StartInvocation(context.SessionId);
            var stopwatch = Stopwatch.StartNew();
            string? errorType = null;

            try
            {
                var result = await handler(request, context, httpContext.RequestServices, httpContext.RequestAborted);
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonMessageResponse(result, DateTime.UtcNow),
                    AgentCoreJsonContext.Default.JsonMessageResponse);
            }
            catch (Exception ex)
            {
                errorType = ex.GetType().FullName;
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                activity?.AddException(ex);
                throw;
            }
            finally
            {
                AgentCoreMetrics.RecordInvocationDuration(
                    stopwatch.Elapsed.TotalSeconds, errorType);
            }
        });

        MapPingEndpoint(app, pingHandler);
        MapInfoEndpoint(app);

        return app;
    }

    /// <summary>
    /// Maps the required AgentCore Runtime endpoints with a strongly-typed streaming handler.
    /// This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload
    /// that accepts <see cref="JsonSerializerContext"/>.
    /// </summary>
    /// <typeparam name="TRequest">The type to deserialize the request body into.</typeparam>
    /// <param name="app">The endpoint route builder.</param>
    /// <param name="handler">
    /// A strongly-typed handler that returns <see cref="IAsyncEnumerable{String}"/> for SSE streaming.
    /// </param>
    /// <param name="pingHandler">Optional custom ping handler. When <c>null</c>, returns the default healthy response.</param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for further chaining.</returns>
    [RequiresUnreferencedCode("This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload that accepts JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    [RequiresDynamicCode("This overload uses reflection-based JSON deserialization. For NativeAOT, use the overload that accepts JsonSerializerContext, or the [AgentCoreHandler] source generator.")]
    public static IEndpointRouteBuilder MapAgentCoreStreaming<TRequest>(
        this IEndpointRouteBuilder app,
        Func<TRequest, AgentCoreRuntimeContext, IServiceProvider, CancellationToken, IAsyncEnumerable<string>> handler,
        Func<IServiceProvider, CancellationToken, Task<object?>>? pingHandler = null)
    {
        app.MapPost("/invocations", async (HttpContext httpContext) =>
        {
            var request = await JsonSerializer.DeserializeAsync<TRequest>(httpContext.Request.Body, JsonSerializerOptions.Web, httpContext.RequestAborted);
            if (request is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonErrorResponse("Invalid request body."),
                    AgentCoreJsonContext.Default.JsonErrorResponse);
                return;
            }

            var context = AgentCoreRuntimeContext.FromHttpContext(httpContext);
            httpContext.RequestServices.GetService<SnapshotRestoreGuard>()?.OnInvocation(context.SessionId);
            AgentCoreRuntimeContextProvider.CurrentContext = context;

            using var activity = AgentCoreActivitySource.StartInvocation(context.SessionId);
            var stopwatch = Stopwatch.StartNew();
            string? errorType = null;

            try
            {
                var stream = handler(request, context, httpContext.RequestServices, httpContext.RequestAborted);
                await StreamingResponseWriter.WriteStreamingResponseAsync(httpContext, stream);
            }
            catch (Exception ex)
            {
                errorType = ex.GetType().FullName;
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                activity?.AddException(ex);
                throw;
            }
            finally
            {
                AgentCoreMetrics.RecordInvocationDuration(
                    stopwatch.Elapsed.TotalSeconds, errorType);
            }
        });

        MapPingEndpoint(app, pingHandler);
        MapInfoEndpoint(app);

        return app;
    }

    /// <summary>
    /// Maps the required AgentCore Runtime endpoints with a strongly-typed streaming handler.
    /// This overload is NativeAOT-compatible — no reflection or dynamic invocation is used.
    /// </summary>
    /// <typeparam name="TRequest">
    /// The type to deserialize the request body into.
    /// </typeparam>
    /// <param name="app">The endpoint route builder.</param>
    /// <param name="handler">
    /// A strongly-typed handler that returns <see cref="IAsyncEnumerable{String}"/> for SSE streaming.
    /// Use <c>services.GetRequiredService&lt;T&gt;()</c> to resolve dependencies.
    /// </param>
    /// <param name="jsonContext">
    /// A source-generated <see cref="JsonSerializerContext"/> annotated with
    /// <c>[JsonSerializable(typeof(TRequest))]</c>. Used for NativeAOT-compatible JSON deserialization.
    /// </param>
    /// <param name="pingHandler">Optional custom ping handler. When <c>null</c>, returns the default healthy response.</param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for further chaining.</returns>
    /// <example>
    /// <code>
    /// app.MapAgentCoreStreaming&lt;PromptRequest&gt;(
    ///     (request, context, services, ct) =>
    ///     {
    ///         var chatClient = services.GetRequiredService&lt;IChatClient&gt;();
    ///         return StreamChunks(chatClient, request.Prompt, ct);
    ///     },
    ///     AppJsonContext.Default);
    /// </code>
    /// </example>
    public static IEndpointRouteBuilder MapAgentCoreStreaming<TRequest>(
        this IEndpointRouteBuilder app,
        Func<TRequest, AgentCoreRuntimeContext, IServiceProvider, CancellationToken, IAsyncEnumerable<string>> handler,
        JsonSerializerContext jsonContext,
        Func<IServiceProvider, CancellationToken, Task<object?>>? pingHandler = null)
    {
        var requestTypeInfo = (JsonTypeInfo<TRequest>)jsonContext.GetTypeInfo(typeof(TRequest))!;

        app.MapPost("/invocations", async (HttpContext httpContext) =>
        {
            var request = await JsonSerializer.DeserializeAsync(httpContext.Request.Body, requestTypeInfo, httpContext.RequestAborted);
            if (request is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new JsonErrorResponse("Invalid request body."),
                    AgentCoreJsonContext.Default.JsonErrorResponse);
                return;
            }

            var context = AgentCoreRuntimeContext.FromHttpContext(httpContext);
            httpContext.RequestServices.GetService<SnapshotRestoreGuard>()?.OnInvocation(context.SessionId);
            AgentCoreRuntimeContextProvider.CurrentContext = context;

            using var activity = AgentCoreActivitySource.StartInvocation(context.SessionId);
            var stopwatch = Stopwatch.StartNew();
            string? errorType = null;

            try
            {
                var stream = handler(request, context, httpContext.RequestServices, httpContext.RequestAborted);
                await StreamingResponseWriter.WriteStreamingResponseAsync(httpContext, stream);
            }
            catch (Exception ex)
            {
                errorType = ex.GetType().FullName;
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                activity?.AddException(ex);
                throw;
            }
            finally
            {
                AgentCoreMetrics.RecordInvocationDuration(
                    stopwatch.Elapsed.TotalSeconds, errorType);
            }
        });

        MapPingEndpoint(app, pingHandler);
        MapInfoEndpoint(app);

        return app;
    }

    private static void MapInfoEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/", (HttpContext httpContext) =>
        {
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            return httpContext.Response.WriteAsync(InfoPageHtml);
        });
    }

    private const string InfoPageHtml = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <title>AWS Bedrock AgentCore — Agent Instance</title>
            <style>
                * { margin: 0; padding: 0; box-sizing: border-box; }
                body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: #f8f9fa; color: #1a1a2e; min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 2rem; }
                .card { background: #fff; border-radius: 12px; box-shadow: 0 2px 12px rgba(0,0,0,0.08); max-width: 640px; width: 100%; padding: 2.5rem; }
                h1 { font-size: 1.5rem; margin-bottom: 0.5rem; }
                .subtitle { color: #6c757d; margin-bottom: 1.5rem; }
                h2 { font-size: 1.1rem; margin-bottom: 0.75rem; color: #495057; }
                .endpoints { list-style: none; margin-bottom: 1.5rem; }
                .endpoints li { padding: 0.6rem 0; border-bottom: 1px solid #f0f0f0; display: flex; align-items: baseline; gap: 0.75rem; }
                .endpoints li:last-child { border-bottom: none; }
                .method { font-weight: 600; font-size: 0.75rem; padding: 0.15rem 0.5rem; border-radius: 4px; text-transform: uppercase; }
                .method-get { background: #d4edda; color: #155724; }
                .method-post { background: #cce5ff; color: #004085; }
                code { font-family: 'SF Mono', Menlo, monospace; font-size: 0.9rem; }
                .desc { color: #6c757d; font-size: 0.85rem; margin-left: 0.5rem; }
                .footer { margin-top: 1.5rem; padding-top: 1rem; border-top: 1px solid #f0f0f0; font-size: 0.8rem; color: #adb5bd; }
                a { color: #0d6efd; text-decoration: none; }
                a:hover { text-decoration: underline; }
            </style>
        </head>
        <body>
            <div class="card">
                <h1>AWS Bedrock AgentCore — Agent Instance</h1>
                <p class="subtitle">This is a running AgentCore agent. It responds to the AgentCore Runtime service contract.</p>
                <h2>Available Endpoints</h2>
                <ul class="endpoints">
                    <li>
                        <span class="method method-post">POST</span>
                        <code>/invocations</code>
                        <span class="desc">Invoke the agent with a JSON payload</span>
                    </li>
                    <li>
                        <span class="method method-get">GET</span>
                        <code>/ping</code>
                        <span class="desc">Health check — returns status and last update time</span>
                    </li>
                </ul>
                <h2>Try It</h2>
                <p style="font-size:0.9rem; color:#495057; margin-bottom:0.5rem;">Check the agent's health:</p>
                <code style="display:block; background:#f8f9fa; padding:0.75rem; border-radius:6px; font-size:0.85rem;">curl <span id="ping-url"></span>/ping</code>
            </div>
            <script>document.getElementById('ping-url').textContent = window.location.origin;</script>
        </body>
        </html>
        """;

    /// <summary>
    /// Registers the <c>GET /ping</c> endpoint with either a custom or default handler.
    /// Shared by the AOT-safe overloads.
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL2026:RequiresUnreferencedCode",
        Justification = "The MapGet lambdas only use AOT-safe types (PingResponse with source-generated JsonTypeInfo).")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "The MapGet lambdas only use AOT-safe types (PingResponse with source-generated JsonTypeInfo).")]
    private static void MapPingEndpoint(IEndpointRouteBuilder app, Func<IServiceProvider, CancellationToken, Task<object?>>? pingHandler)
    {
        if (pingHandler is not null)
        {
            app.MapGet("/ping", async (HttpContext httpContext) =>
            {
                var result = await pingHandler(httpContext.RequestServices, httpContext.RequestAborted);
                if (result is string jsonString)
                {
                    // Pre-serialized JSON string — write directly
                    httpContext.Response.ContentType = "application/json";
                    await httpContext.Response.WriteAsync(jsonString);
                }
                else if (result is not null)
                {
                    // Object — serialize via ASP.NET Core's configured JsonOptions
                    await httpContext.Response.WriteAsJsonAsync(result);
                }
            });
        }
        else
        {
            app.MapGet("/ping", () => Results.Json(
                new PingResponse("Healthy", DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
                AgentCoreJsonContext.Default.PingResponse));
        }
    }
}
