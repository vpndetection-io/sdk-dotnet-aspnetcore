# [<img src="https://s3.vpndetection.io/vpndetection-public/brand/mark.svg" alt="VPNDetection" height="28"/>](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) VPNDetection ASP.NET Core Middleware

[![NuGet](https://img.shields.io/nuget/v/VPNDetection.AspNetCore.svg)](https://www.nuget.org/packages/VPNDetection.AspNetCore)
[![license](https://img.shields.io/github/license/vpndetection-io/sdk-dotnet-aspnetcore.svg)](LICENSE)

The official ASP.NET Core middleware for the [VPNDetection](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) API: it checks each visitor's IP for VPN, Tor and proxy use, and can block them with a 403.

It classifies the visitor behind each request: VPN, residential proxy, Tor, hosting, CDN or relay. It puts the answer on `HttpContext`. Blocking is opt-in.

MVC, minimal APIs, Razor Pages and Blazor Server all sit on the same pipeline, so this covers all of them.

## Getting Started

```bash
dotnet add package VPNDetection.AspNetCore
```

Targets `net8.0`, so it loads on .NET 8 and every later runtime.

**Start with a free API key**, no card needed: create one in the [console](https://app.vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) and pass it in. A free key returns the core fields on its organization's quota: VPN, Tor and relay detection, the hostname, and the country and network behind the address. Past the quota, each lookup fails with `quota_exceeded` until the quota resets, and the middleware lets the request through ([When a lookup fails](#when-a-lookup-fails)). A paid plan answers more fields, each plan its own set ([pricing](https://vpndetection.io/pricing?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)): the hosting, CDN and proxy flags, the provider behind each flag, whether a bot uses the address (`is_bot`), whose bot it is (`bot`) and the AS's type among them. A field your plan does not answer is absent from the answer.

```csharp
using VPNDetection.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseVPNDetection(o => o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"]);

app.MapGet("/", (HttpContext context) =>
{
    var found = context.GetVPNDetection();
    return found?.Result?.IsVpn == true ? "Hello, VPN user" : "Hello";
});

app.Run();
```

By default nothing is blocked. Every request carries a `Lookup` and your own code decides what to do with it, since whether a VPN visitor is a problem depends on what they're doing.

## Blocking

Set a `BlockCondition` and a matching request is answered with `403` and never reaches your endpoints.

```csharp
app.UseVPNDetection(o =>
{
    o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"];
    o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
});
```

A condition is written in the shape of a result, keyed by the same names the API uses, and only the members you name are considered. That lets it reach the evidence, not just the flags:

```csharp
// one provider
new Condition { ["is_vpn"] = true, ["vpn"] = new Condition { ["provider"] = "nordvpn" } }

// a numeric threshold
new Condition { ["resproxy"] = new Condition { ["hits"] = Bound.Gte(5) } }

// any of these
new Condition { ["vpn"] = new Condition { ["confidence"] = new[] { "high", "medium" } } }

// bots: name the flag, since a term inside a list such as bot's agents or categories never matches
new Condition { ["is_bot"] = true }

// a list is OR
new[]
{
    new Condition { ["is_tor"] = true },
    new Condition { ["is_resproxy"] = true },
}
```

Values are matched by equality, strings without regard to case. An array means any-of. A term on a member the answer holds as a list, such as `pubproxy`'s `protocols` or the `web` rows, matches when any one element does: `new Condition { ["web"] = new Condition { ["port"] = 443 } }` blocks an address with a web server on port 443, and every member of an object term must hold on the same row. `Bound.Gte`, `Gt`, `Lte` and `Lt` compare numbers and chain into a range (`Bound.Gte(5).AndLt(100)`); every bound you give must hold. A condition on `is_bot` or `asn.type` needs a plan that answers it: on a key whose plan does not, the answer lacks the member, so the term never matches and `OnMissingField` reports it by its path. Members set to `false` or `null` are ignored, so a condition states the signals you act on; one that constrains nothing would match every request, and is refused when the app starts rather than silently blocking all your traffic.

Set these options in code, as above. Binding `VPNDetectionOptions` from `appsettings.json` with `Bind` is not supported. The configuration binder reads a condition's values as strings and empty objects, so the condition blocks nobody, and it drops a misspelled key without a warning. To keep a value in configuration, read it into the option yourself, as the examples do with the API key.

Replace the refusal with `OnBlocked`:

```csharp
o.OnBlocked = (context, lookup) =>
{
    context.Response.StatusCode = StatusCodes.Status403Forbidden;
    return context.Response.WriteAsync("VPN not allowed");
};
```

## Let a verified crawler through

A condition such as `is_vpn` or `is_hosting` refuses Googlebot too, since a search engine crawls from its own datacenter. Set `AllowBots` and the middleware sends each request's own `User-Agent` with its lookup when it names a crawler; on a plan that answers it, a request whose answer's verdict is `Verified` (the agent's operator vouches for this address) is never refused, whatever the condition matches, and the answer is still attached:

```csharp
app.UseVPNDetection(o =>
{
    o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"];
    o.BlockCondition = new[] { new Condition { ["is_hosting"] = true } };
    o.AllowBots = true;
});
```

The verdict is on the answer as `user_agent` (`lookup.Result.UserAgent`: the agent it names, its kind, and `Verified`, `Spoofed`, `Unverifiable` or `Not_bot`), so with `AllowBots` on a condition can refuse a forged crawler: `new Condition { ["user_agent"] = new Condition { ["verdict"] = "spoofed" } }`. Any other agent, or none, is not sent, since its verdict could only be `Not_bot`, and none is sent unless the client address is a public IP address, with no zone, port or bracket. One address is looked up with at most four crawler agents an hour: past those its lookup sends none, and a request passes as a crawler only where the answer's `Bot.Verified` is true. It is off by default, which keeps one cached answer per address rather than one per agent. `AllowBots` reads the verdict, and not every plan answers it ([pricing](https://vpndetection.io/pricing?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)): on a key whose plan does not, an app gets no bot pass: no answer carries a verdict, nothing is let through and `OnMissingField` says so once.

## Where the client address comes from

Get this setting right, or none of the above works.

By default the middleware uses `HttpContext.Connection.RemoteIpAddress`. **That is the socket peer** unless your pipeline has `UseForwardedHeaders`. If your app sits behind nginx, a load balancer, or a CDN, every visitor arrives wearing your proxy's address, and that is the address that gets checked: VPN visitors pass unnoticed, and if it is a hosting address, a hosting rule blocks everyone. nginx on the same machine is `127.0.0.1` and a load balancer usually has a private address, which the middleware answers locally without a lookup, flagging nobody and logging a warning.

Either give ASP.NET Core the topology and let it resolve the address for you:

```csharp
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor,
    KnownProxies = { IPAddress.Parse("10.0.0.1") },
});
app.UseVPNDetection(/* ... */);   // after it, so the connection address is the visitor's
```

…or name the header your edge writes:

```csharp
o.IpSelector = IpSelectors.Header("CF-Connecting-IP");   // or True-Client-IP
```

That header is read from every connection, whatever your proxy settings, so name it only when your edge is the one way in: let only its published address ranges reach the app, or have your own proxy drop the header from every other connection. Otherwise a visitor who reaches the app directly picks the address that gets looked up.

`IpSelectors.ForwardedFor()` reads the left-most `X-Forwarded-For` entry. The left-most entry is whatever the caller sent, since proxies append to that header, so trust it only when an edge you control overwrites it. If you know how many proxies sit in front, count from the right instead: `IpSelectors.ForwardedFor(1)` is the address your nearest proxy saw.

Anything else, pass your own function. It receives the `HttpContext` and returns an address:

```csharp
o.IpSelector = context => context.Request.Headers["X-Real-IP"].ToString();
```

If the address resolves to a private one, the middleware says so once through `OnWarn`. That is expected on localhost and is the signal to fix your configuration anywhere else.

## When a lookup fails

The request is let through, and the reason is on `Lookup.Error`. Our outage should not become yours, so a network failure, a spent quota or a rejected key all fail open.

```csharp
var found = context.GetVPNDetection();
if (found?.Error is not null)
{
    logger.LogWarning(found.Error, "vpndetection unavailable");
}
```

Set `FailClosed = true` to block instead. Private addresses are answered locally and never fail, so this will not lock you out in development.

### When your quota is spent

A key whose organization has spent its quota, or a paid key that has reached its overage cap, is refused with a `429` without `Retry-After`, which the client raises as `quota_exceeded` and never retries until the quota resets. The middleware treats it as any failed lookup: the request passes with the error on `Lookup.Error` and no answer attached, no `BlockCondition` is evaluated, and `FailClosed` refuses it. It is also logged at error level through your app's `ILogger`, naming `quota_exceeded`, at most once a minute per middleware, so a site whose key ran out sees it; set `OnError` to send that line somewhere else. An answer whose `cap_reached` is true (none is today) is raised and logged the same way. A lookup that failed for another reason logs no such line.

## Cost and latency

Answers are cached per middleware for an hour, so a returning visitor costs nothing, and private addresses never leave the process. A cache miss is one request to our API, bounded at 2500 ms by default and not retried: on a request path, failing open fast beats holding a visitor while we retry. Both are adjustable, and so is the cache, through a client you build yourself and pass as `Client`.

Mount it on the branch that matters rather than the whole app, or skip what you do not care about:

```csharp
o.Skip = context => context.Request.Path.StartsWithSegments("/healthz");
```

If you already hold a `VpnDetectionClient`, pass it as `Client` and the middleware will share it rather than building a second cache.

Beyond a few million distinct visitors a day, stop calling the API per request: [download the dataset](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore#databases) and look addresses up locally instead.

## Absent is not false

A free key's answer leaves out `IsHosting`, `IsCdn`, the five proxy flags (`IsIspproxy` and `Ispproxy` among them), the seven network and service flags from `IsCarrier` to `IsBittorrent`, `IsBot`, `Bot`, `Company`, `Abuse` and the AS's `Type`, and of the detail behind each flag it answers only Tor's and relay's. A field your plan does not include is `null`, which means "not in your plan" rather than "checked, and no". `Asn.Type` is a `string?`, and `IsVpn` a `bool?`: both read `null` on an answer without them, never an empty string or `false`.

```csharp
found.Result.IsHosting == true   // when you only want the flag
```

A `BlockCondition` naming a member your plan does not serve can never match, so the middleware warns once instead of failing silently. Set `OnMissingField = MiddlewareOptions<HttpContext>.MissingField.Throw` to make it an error.

## Other Libraries

There are official VPNDetection client libraries available for many languages including PHP, Python, Go, Java, Ruby, and many popular frameworks such as Django, Rails, and Laravel. See our GitHub at https://github.com/vpndetection-io for more.

## About VPNDetection

VPN Detection API: Accurate anonymity detection identifying VPNs, residential proxies, hosting servers, Tor nodes, CDNs, relays and more.

[<picture><source media="(prefers-color-scheme: dark)" srcset="https://s3.vpndetection.io/vpndetection-public/brand/logo-dark.svg"><img src="https://s3.vpndetection.io/vpndetection-public/brand/logo.svg" alt="VPNDetection" height="40"/></picture>](https://vpndetection.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)

## License

This project is licensed under the [MIT License](LICENSE).
