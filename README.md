# [<img src="https://s3.vpndetection.io/vpndetection-public/brand/mark.svg" alt="VPNDetection" height="28"/>](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) VPNDetection ASP.NET Core Middleware

[![NuGet](https://img.shields.io/nuget/v/VPNDetection.AspNetCore.svg)](https://www.nuget.org/packages/VPNDetection.AspNetCore)
[![license](https://img.shields.io/github/license/vpndetection-io/sdk-dotnet-aspnetcore.svg)](LICENSE)

ASP.NET Core middleware that puts on HttpContext what a visitor hides behind: a VPN, Tor, a proxy or a relay, for every kind of endpoint. It asks [VPNDetection](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) about the visitor's IP address before your endpoint runs, and refuses nobody until you say whom.

## Getting Started

```bash
dotnet add package VPNDetection.AspNetCore
```

This runs on .NET 8 and newer. Set `VPNDETECTION_API_KEY` in the environment, or on your own machine with `dotnet user-secrets`. [A free key](https://app.vpndetection.io/auth/signup?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) is enough for everything in this first example, and takes no card.

You run an auction, and a seller would like a better price. With a second account and a VPN they can bid on their own lot, and to you the two look like strangers. So this app takes a bid from behind a VPN only once the bidder has typed in a code:

```csharp
using Microsoft.AspNetCore.HttpOverrides;
using VPNDetection.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseForwardedHeaders(new() { ForwardedHeaders = ForwardedHeaders.XForwardedFor });
app.UseVPNDetection(o => o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"]
    ?? throw new InvalidOperationException("VPNDETECTION_API_KEY is not set"));

app.MapPost("/lots/{lot}/bids", (int lot, HttpContext context) =>
{
    var bidder = context.GetVPNDetection();
    var outcome = bidder?.Result switch
    {
        null => "record",             // no answer came: take the bid, and look at it tomorrow
        { IsRelay: true } => "allow", // an iPhone on Private Relay, or somebody at the office
        { IsTor: true } => "refuse",
        { IsVpn: true } => "ask",     // for the code we text to the number on file
        _ => "allow",
    };
    if (outcome == "record")
    {
        app.Logger.LogWarning("Bid on lot {Lot} not checked: {Kind}", lot, bidder?.Error?.Kind);
    }
    return Results.Json(new { lot, outcome }, statusCode: outcome == "refuse" ? 403 : 200);
});

app.Run();
```

`UseForwardedHeaders` believes a proxy on the same machine, and your own `curl` passes for one. So bid as three different people:

```bash
for ip in 146.70.236.144 104.28.208.7 171.25.193.25; do
    curl -X POST -H "X-Forwarded-For: $ip" http://localhost:5000/lots/12/bids; echo
done
```

```text
{"lot":12,"outcome":"ask"}
{"lot":12,"outcome":"allow"}
{"lot":12,"outcome":"refuse"}
```

They are a VPN in Singapore, somebody on Cloudflare WARP, which is a relay, and a Tor node. (`dotnet run` prints your app's own port, if it isn't 5000.)

Keep the `null` arm. A lookup that failed leaves `Result` empty, and an endpoint that goes straight to `bidder!.Result!.IsVpn` answers `500` to every bidder on the day your quota is used.

In a controller or a Razor Page it's `HttpContext.GetVPNDetection()`. A SignalR hub has `Context.GetHttpContext()?.GetVPNDetection()`, the answer from when that connection was opened.

## Put it after what it depends on

The order of the lines decides what the middleware sees:

```csharp
app.UseForwardedHeaders(/* ... */); // first, or it looks up your own proxy
app.UseStaticFiles();               // a stylesheet needs no lookup
app.UseVPNDetection(/* ... */);
app.UseRateLimiter();               // anything from here on can read the answer
app.MapControllers();
```

If you've set up authentication and authorization, a `WebApplication` runs both ahead of all these, unless you place `UseAuthentication` and `UseAuthorization` yourself. So a page for members sends a stranger to the login form before any lookup, and you can leave out the people you already know: `o.Skip = context => context.User.Identity?.IsAuthenticated == true`.

## Whose address gets looked up

It takes `Connection.RemoteIpAddress`, which behind a proxy is the proxy. `UseForwardedHeaders` replaces that with the visitor's own, as long as it knows who is telling it. Out of the box it knows this machine. Name a proxy that runs anywhere else:

```csharp
using System.Net;

app.UseForwardedHeaders(new()
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor,
    KnownProxies = { IPAddress.Parse("10.0.0.5") },
});
```

- **In a cluster**, where the proxy's address changes, give its range in `KnownNetworks`. .NET 10 calls that `KnownIPNetworks`.
- **With a CDN in front of the proxy** there are two hops, and it reads one. Set `ForwardLimit = 2`, and add the CDN's ranges as well, since it stops at the first address it doesn't know. Get this wrong and every visitor is the CDN.
- **With Cloudflare straight in front of the app**, read the header it writes: `o.IpSelector = IpSelectors.Header("CF-Connecting-IP")`. Anyone who can reach the app without Cloudflare can write it too, so let only Cloudflare's addresses in.
- **`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`** does it all without code, and believes whoever connects. Use it only where nobody but the proxy can reach the app.

To see which address it settled on, look at `GetVPNDetection()?.Ip`. When that is a private one, the middleware warns you as well that it "is not a public address", which is normal on a laptop and nowhere else. The warning comes once, in your app's log, unless `o.OnWarn` sends it somewhere else. [The visitor's address](https://docs.vpndetection.io/get-started/visitor-address?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) has a test to run from outside.

## Refuse without an endpoint

What has no exceptions can be a condition. Whoever matches one gets a `403` and your code never runs:

```csharp
using VPNDetection.Middleware;

app.UseVPNDetection(o =>
{
    o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"];
    o.BlockCondition =
    [
        new() { ["is_tor"] = true },
        new() { ["is_vpn"] = true, ["location"] = new Condition { ["country"] = new[] { "SG", "NL" } } },
        new() { ["dcproxy"] = new Condition { ["hits"] = Bound.Gte(5) } },
    ];
    o.OnBlocked = (context, visitor) =>
        Results.Problem("Bidding is closed on this connection.", statusCode: 403).ExecuteAsync(context);
});
```

Any one of the three is enough to refuse somebody, and all its terms have to hold. Names are spelled as the API spells them, and [the other things a condition can say](https://docs.vpndetection.io/get-started/web-apps?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) are the same in every framework. The last one is a datacenter proxy we've seen five times or more, and needs [a paid plan that answers `dcproxy`](https://vpndetection.io/pricing?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore). On a smaller plan it never matches, and a warning tells you so. It names a missing part of a field too, such as `vpn.confidence` or `location.city`. [What your plan answers](https://docs.vpndetection.io/get-started/plans-and-fields?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) has the whole list.

Two things a condition won't do:

- **Come from `appsettings.json`.** Bind the options to a section and `true` arrives as the word "True", which matches nobody. The app starts, and nothing is said.
- **Say "unless".** `false` is ignored, so `["is_hosting"] = true` refuses people on Cloudflare WARP whatever you write beside it, and `is_resproxy` or `is_mobproxy` refuses some of the iPhones on Private Relay. Decide about those three in the endpoint, relays first. There you can see how a proxy matched too: `Result.Resproxy?.Match` is `ProxyDetailMatch.Block` when the network had another IPv6 address of the same home or phone, and never this one.

## Look people up where it matters

Mark those endpoints, and skip everything without the mark:

```csharp
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CheckVisitorAttribute : Attribute;
```

```csharp
o.Skip = context => context.GetEndpoint()?.Metadata.GetMetadata<CheckVisitorAttribute>() is null;
```

`[CheckVisitor]` then goes on a controller, an action, a hub, or in front of a lambda: `app.MapPost("/login", [CheckVisitor] (HttpContext context) => ...)`. `MapRazorPages()` and the other `Map` calls take `.WithMetadata(new CheckVisitorAttribute())`.

If your `Program.cs` calls `app.UseRouting()`, as the MVC and Razor Pages templates do, put `UseVPNDetection` below it. Above it no request has an endpoint yet, so this `Skip` leaves out every visitor and nothing tells you.

## Give a VPN fewer tries and leave the rest alone

The rate limiter that comes with ASP.NET Core can read the answer, so only the people it's meant for notice it:

```csharp
using System.Threading.RateLimiting;

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("hidden", context =>
        context.GetVPNDetection() is { Result: { IsVpn: true } and not { IsRelay: true } } visitor
            ? RateLimitPartition.GetFixedWindowLimiter(visitor.Ip,
                _ => new() { PermitLimit = 3, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter<string?>("everyone else"));
});
```

Put `.RequireRateLimiting("hidden")` on the endpoint. Many strangers can share a VPN's address, so now and then one of them will use up another's three tries. That's still kinder than a refusal.

## Let Googlebot through your hosting rule

A rule on `is_hosting` refuses most crawlers, and Stripe's webhooks along with them. With `o.AllowBots = true`, the `User-Agent` of anything that calls itself a bot goes along with the lookup, and if the address proves the name, your conditions no longer apply to it. Not every plan answers that. On one that doesn't, the real Googlebot is refused with the rest, and a warning says why.

If the rule is in your endpoint, `AllowBots` still has the claim checked, and the endpoint has to ask how it went, before it looks at `IsHosting`: `bidder.Result.UserAgent?.Verdict == VPNDetection.Verdict.Verified || bidder.Result.Bot?.Verified == true || bidder is { AgentWithheld: true, Result.Bot: null }`. The last two parts are for an address that has used more than four crawler agents in an hour. The middleware sends no further ones, and the lookup's `AgentWithheld` is true where it didn't send one. `Bot.Verified` still says whether such an address is a crawler's, on a plan that answers `bot`. On one that doesn't, nothing can check it, and the last part lets it through, pretenders included. Without that part the real crawler is refused. To refuse the pretenders and nobody else, make the condition `["user_agent"] = new Condition { ["verdict"] = "spoofed" }`.

## If no answer comes

The request goes on, with the reason in `Error`, and conditions aren't tried. `o.FailClosed = true` refuses instead, and it won't lock you out of localhost, since private addresses need no lookup. It holds for every request the middleware sees, so on the day your quota is used the whole site is shut. To shut the admin pages alone, leave it off here and mount a second one with `FailClosed` for them: `app.UseWhen(c => c.Request.Path.StartsWithSegments("/admin"), admin => admin.UseVPNDetection(/* ... */))`.

The app's log says that nobody is being checked: an error when your quota is used up or your key is refused, and a warning when a lookup fails for a passing reason, such as a timeout or a rate limit. Each comes at most once a minute. A `BadRequest` isn't logged, since a visitor can cause one. A `404` is the exception: the API never answers an address with one, so your `BaseUrl` is wrong, and the log gets an error. [What each moment should do without an answer](https://docs.vpndetection.io/get-started/production?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) differs.

## What it costs a visitor

Somebody new waits for one lookup, never longer than 2.5 seconds, and it isn't tried again. For the hour that follows their answer comes out of memory, which holds 10,000 addresses. Two servers have two memories. A site with more visitors than its quota can [look them up in a file](https://docs.vpndetection.io/get-started/api-or-database?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) instead.

An app that already has a [`VpnDetectionClient`](https://docs.vpndetection.io/sdks/dotnet?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) can pass it as `o.Client` and share one cache. Then the client's settings count and the middleware's `Timeout` and `Retries` don't, so build it with a short `RequestTimeout` and `Retries = 0`.

## Options

| Option | Default | What it does |
| --- | --- | --- |
| `ApiKey` | none | your key |
| `BlockCondition` | none | whom to refuse. Leave it unset to let everyone through. An empty list stops the app at startup. |
| `OnBlocked` | `403`, `{"error":"access denied"}` | writes the refusal |
| `IpSelector` | `IpSelectors.Default` | where the address comes from: any function of the `HttpContext`. `IpSelectors.ForwardedFor(1)` counts from the right of `X-Forwarded-For`, and `ForwardedFor()` takes the left end, which a visitor can write |
| `Skip` | nobody | requests to leave alone |
| `AllowBots` | `false` | spares crawlers that prove themselves |
| `FailClosed` | `false` | refuses when a lookup fails |
| `Timeout`, `Retries` | 2.5 seconds, 0 | how long a request may wait |
| `Client` | its own | a client to share |
| `OnMissingField` | `Warn` | `VPNDetectionOptions.MissingField.Throw` turns a condition your plan can't answer into an exception, for a test server |
| `OnWarn`, `OnError` | the app's log | where warnings and errors go |

## When a flag is `null`

Your plan leaves that field out, so nobody checked it, and it isn't a "no". [More on missing fields](https://docs.vpndetection.io/get-started/plans-and-fields?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore#a-missing-field-is-not-false).

```csharp
bidder.Result.IsHosting == true  // a server
bidder.Result.IsHosting is null  // not in your plan
```

## Other Libraries

There are official VPNDetection client libraries available for many languages including PHP, Python, Go, Java, Ruby, and many popular frameworks such as Django, Rails, and Laravel. See our GitHub at https://github.com/vpndetection-io for more.

## About VPNDetection

VPN Detection API: Accurate anonymity detection identifying VPNs, residential proxies, hosting servers, Tor nodes, CDNs, relays and more.

[<picture><source media="(prefers-color-scheme: dark)" srcset="https://s3.vpndetection.io/vpndetection-public/brand/logo-dark.svg"><img src="https://s3.vpndetection.io/vpndetection-public/brand/logo.svg" alt="VPNDetection" height="40"/></picture>](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)

## License

This project is licensed under the [MIT License](LICENSE).
