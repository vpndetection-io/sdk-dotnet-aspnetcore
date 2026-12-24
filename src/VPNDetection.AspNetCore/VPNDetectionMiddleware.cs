using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using VPNDetection.Middleware;

namespace VPNDetection.AspNetCore;

/// <summary>How the ASP.NET Core middleware behaves.</summary>
/// <remarks>
/// Everything <see cref="MiddlewareOptions{TRequest}"/> has, plus how a blocked request is
/// answered. <see cref="MiddlewareOptions{TRequest}.AllowBots"/> sends each request's own
/// <c>User-Agent</c> header with its lookup.
/// </remarks>
public sealed class VPNDetectionOptions : MiddlewareOptions<HttpContext>
{
    /// <summary>
    /// Answers a request the condition matched. Defaults to <c>403</c> with a JSON body; the
    /// endpoint never runs either way.
    /// </summary>
    public Func<HttpContext, Lookup, Task>? OnBlocked { get; set; }
}

/// <summary>
/// Classifies the visitor behind each request and optionally refuses it.
/// </summary>
/// <remarks>
/// Without a <c>BlockCondition</c> this only enriches: the answer lands on
/// <c>HttpContext.Items</c>, read with <see cref="HttpContextExtensions.GetVPNDetection"/>, and
/// what it means is your endpoint's decision.
/// <para>
/// A lookup refused because the organization's quota is spent (<c>quota_exceeded</c>, a 429) is a
/// failed one: the request passes with the failure on <see cref="Lookup.Error"/> and no answer
/// attached, and <c>FailClosed</c> refuses it. The app's logger records an error naming
/// <c>quota_exceeded</c> at most once a minute, unless <c>OnError</c> names another place, and an
/// answer whose <c>cap_reached</c> is true (none is today) is raised and logged the same way.
/// </para>
/// </remarks>
public sealed class VPNDetectionMiddleware
{
    /// <summary>The <c>HttpContext.Items</c> key the answer is stored under.</summary>
    public const string ItemKey = "vpndetection";

    private static readonly JsonSerializerOptions Refusal =
        new() { WriteIndented = false };

    private readonly RequestDelegate next;
    private readonly Core<HttpContext> core;
    private readonly Func<HttpContext, Lookup, Task> onBlocked;

    public VPNDetectionMiddleware(
        RequestDelegate next, VPNDetectionOptions options, ILogger<VPNDetectionMiddleware>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // The app's own logger, unless the caller said where a message goes. Set before the core is
        // built, which warns when there is no key.
        if (logger is not null)
        {
            options.OnError ??= message => logger.LogError("{Message}", message);
            options.OnWarn ??= message => logger.LogWarning("{Message}", message);
        }
        this.next = next;
        this.core = new Core<HttpContext>(options, IpSelectors.Default);
        this.onBlocked = options.OnBlocked ?? RefuseAsync;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // RequestAborted, so a visitor who hangs up does not hold a lookup open behind them. The
        // request's own User-Agent goes to the core, which sends it only with AllowBots on.
        Lookup? found = await core.EvaluateAsync(
                context, context.Request.Headers.UserAgent.ToString(), context.RequestAborted)
            .ConfigureAwait(false);
        if (found is null)
        {
            await next(context).ConfigureAwait(false);
            return;
        }
        context.Items[ItemKey] = found;
        if (found.Blocked)
        {
            await onBlocked(context, found).ConfigureAwait(false);
            return;
        }
        await next(context).ConfigureAwait(false);
    }

    private static Task RefuseAsync(HttpContext context, Lookup lookup)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(
            JsonSerializer.Serialize(new { error = "access denied" }, Refusal));
    }
}
