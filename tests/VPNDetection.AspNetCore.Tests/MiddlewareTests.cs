using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using VPNDetection.Middleware;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// The adapter through a real ASP.NET Core pipeline, plus the shared conformance corpus asserted
/// end to end rather than against the core directly.
/// </summary>
/// <remarks>
/// TestServer leaves <c>Connection.RemoteIpAddress</c> null, because nothing dialled a socket. A
/// terminal middleware sets it, which is also the only honest way to write "the socket peer said
/// X while the header claimed Y" - the case the default selector exists for.
/// </remarks>
public class MiddlewareTests
{
    private const string PublicIp = "45.83.91.1";

    [Fact]
    public async Task EnrichesTheRequestAndLeavesTheDecisionToTheApp()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.True(body.GetProperty("is_vpn").GetBoolean());
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task BlocksWhenTheConditionMatchesAndPassesWhenItDoesNot()
    {
        var (vpn, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"nordvpn"}"""));
        using var blocking = await Host(o =>
        {
            o.Client = vpn;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
        });

        var refused = await blocking.GetTestClient().GetAsync("/");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("""{"error":"access denied"}""", await refused.Content.ReadAsStringAsync());

        var (clean, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: ""","vpn":{}"""));
        using var passing = await Host(o =>
        {
            o.Client = clean;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
        });
        Assert.Equal(HttpStatusCode.OK,
            (await passing.GetTestClient().GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task AConditionReachesTheEvidenceFields()
    {
        var (nord, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"nordvpn"}"""));
        using var other = await Host(o =>
        {
            o.Client = nord;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["vpn"] = new Condition { ["provider"] = "mullvad" } },
            };
        });
        Assert.Equal(HttpStatusCode.OK, (await other.GetTestClient().GetAsync("/")).StatusCode);

        var (mullvad, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"MULLVAD"}"""));
        using var cased = await Host(o =>
        {
            o.Client = mullvad;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["vpn"] = new Condition { ["provider"] = "mullvad" } },
            };
        });
        Assert.Equal(HttpStatusCode.Forbidden,
            (await cased.GetTestClient().GetAsync("/")).StatusCode);
    }

    // A condition on a member from VPNDetection 6.2.1 on: the carrier behind an address, through
    // the pipeline, matched and refused, and one naming another carrier passed.
    [Fact]
    public async Task AConditionReachesTheNetworkMembers()
    {
        const string carrier = ""","is_carrier":true,"carrier":{"name":"T-Mobile US","mcc":"310"}""";
        var (tmobile, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: carrier));
        using var blocked = await Host(o =>
        {
            o.Client = tmobile;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["is_carrier"] = true, ["carrier"] = new Condition { ["mcc"] = "310" } },
            };
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await blocked.GetTestClient().GetAsync("/")).StatusCode);

        var (again, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: carrier));
        using var passed = await Host(o =>
        {
            o.Client = again;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["carrier"] = new Condition { ["mcc"] = "234" } } };
        });
        Assert.Equal(HttpStatusCode.OK, (await passed.GetTestClient().GetAsync("/")).StatusCode);
    }

    // A condition on the bot flag from VPNDetection 6.3.0 on, through the pipeline: a bot's public
    // address refused, and another visitor's passed.
    [Fact]
    public async Task AConditionOnIsBotBlocksABotAndPassesAVisitor()
    {
        var (bot, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: ""","is_bot":true,"bot":{"provider":"google","verified":true}"""));
        using var blocked = await Host(o =>
        {
            o.Client = bot;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_bot"] = true } };
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await blocked.GetTestClient().GetAsync("/")).StatusCode);

        var (visitor, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: ""","is_bot":false,"bot":{}"""));
        using var passed = await Host(o =>
        {
            o.Client = visitor;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_bot"] = true } };
        });
        Assert.Equal(HttpStatusCode.OK, (await passed.GetTestClient().GetAsync("/")).StatusCode);
    }

    // The AS's type and the bot flag are a paid plan's: a keyless answer carries neither. The
    // middleware reads that answer, never matches a term on either, attaches it and reports each by
    // its path, so a condition that can never fire says so once instead of passing in silence.
    private const string KeylessAsn =
        ""","asn":{"asn":9009,"name":"M247 Europe SRL","domain":"m247global.com","prefix":"146.70.116.0/24","country":"RO","rpki_status":"valid"}""";

    [Fact]
    public async Task AConditionOnTheAsTypeNeverBlocksAKeylessAnswerAndIsReportedByItsPath()
    {
        var (keyless, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: KeylessAsn));
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = keyless;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["asn"] = new Condition { ["type"] = "hosting" } } };
            o.OnWarn = warnings.Add;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.True(body.GetProperty("is_vpn").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("error").ValueKind);
        var warning = Assert.Single(warnings);
        Assert.Contains("asn.type", warning, StringComparison.Ordinal);
    }

    // An answer without is_vpn (and without cap_reached, which the base raises as a failed lookup):
    // the visitor passes with the answer attached, IsVpn reads null, and the condition naming is_vpn
    // is reported as a member the plan does not serve, never matched.
    [Fact]
    public async Task AConditionOnIsVpnNeverBlocksTheBasicsAndIsReportedMissing()
    {
        var (basics, _) = Stub.Serving(
            """{"ip":"$IP","is_relay":false,"is_tor":false""" + KeylessAsn + "}");
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = basics;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            o.OnWarn = warnings.Add;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("error").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("is_vpn").ValueKind);
        Assert.Contains("is_vpn", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConditionOnTheAsTypeBlocksWhereTheAnswerCarriesIt()
    {
        var (paid, _) = Stub.Serving(Stub.Lookup(
            isVpn: true,
            extra: KeylessAsn.Replace(""","domain":"m247global.com",""", ""","domain":"m247global.com","type":"hosting",""", StringComparison.Ordinal)));
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = paid;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["asn"] = new Condition { ["type"] = "hosting" } } };
            o.OnWarn = warnings.Add;
        });

        Assert.Equal(HttpStatusCode.Forbidden, (await host.GetTestClient().GetAsync("/")).StatusCode);
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task AConditionOnIsBotNeverBlocksAKeylessAnswerAndIsReportedMissing()
    {
        var (keyless, _) = Stub.Serving(Stub.Lookup(isVpn: false, extra: KeylessAsn));
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = keyless;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_bot"] = true } };
            o.OnWarn = warnings.Add;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Contains("is_bot", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnBlockedReplacesTheRefusal()
    {
        var (client, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"nordvpn"}"""));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            o.OnBlocked = (context, lookup) =>
            {
                context.Response.StatusCode = 451;
                return context.Response.WriteAsync(lookup.Result!.Vpn!.Provider!);
            };
        });

        var answer = await host.GetTestClient().GetAsync("/");
        Assert.Equal(451, (int)answer.StatusCode);
        Assert.Equal("nordvpn", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SkipLeavesTheRequestUntouched()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            o.Skip = context => context.Request.Path.StartsWithSegments("/healthz");
        });

        var body = await Json(host, "/healthz");
        Assert.False(body.GetProperty("attached").GetBoolean());
        Assert.Empty(handler.Asked);

        // The same app refuses a path it does not skip, or this test would pass unmounted.
        var refused = await host.GetTestClient().GetAsync("/");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task AFailingLookupLetsTheVisitorThrough()
    {
        var (failing, _) = Stub.Serving("""{"error":"boom"}""", 500);
        using var host = await Host(o =>
        {
            o.Client = failing;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
        });

        var body = await Json(host, "/");
        Assert.Equal("VpnDetectionException", body.GetProperty("error").GetString());
    }

    // The test that matters. Every other assertion here would pass whether or not the selector is
    // right, because a direct connection has nothing to confuse.
    [Fact]
    public async Task AForgedXForwardedForIsIgnoredByDefault()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(o => o.Client = client, peer: IPAddress.Parse("10.0.0.7"));

        var body = await Json(host, "/", ("X-Forwarded-For", PublicIp));
        Assert.Equal("10.0.0.7", body.GetProperty("ip").GetString());
        Assert.True(body.GetProperty("is_bogon").GetBoolean());
        Assert.Empty(handler.Asked);

        var (explicitly, explicitHandler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var trusting = await Host(
            o =>
            {
                o.Client = explicitly;
                o.IpSelector = IpSelectors.ForwardedFor();
            },
            peer: IPAddress.Parse("10.0.0.7"));

        var forwarded = await Json(trusting, "/", ("X-Forwarded-For", PublicIp));
        Assert.Equal(PublicIp, forwarded.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, explicitHandler.Asked);
    }

    [Fact]
    public async Task DepthCountsTrustedHopsFromTheRight()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = IpSelectors.ForwardedFor(1);
            },
            peer: IPAddress.Parse("10.0.0.7"));

        await Json(host, "/", ("X-Forwarded-For", $"{PublicIp}, 70.41.3.18, 150.172.238.178"));
        Assert.Equal(new[] { "150.172.238.178" }, handler.Asked);
    }

    [Fact]
    public async Task AHeaderSelectorReadsTheEdgeThatWritesIt()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            },
            peer: IPAddress.Parse("10.0.0.7"));

        await Json(host, "/", ("CF-Connecting-IP", "45.83.91.9"));
        Assert.Equal(new[] { "45.83.91.9" }, handler.Asked);
    }

    // Kestrel hands a dual-stack listener's IPv4 peers over in their mapped form, and the API keys
    // its answers by the dotted form. Without the unmapping this looks up an address that does not
    // route, so every visitor comes back an error and the middleware fails open on all of them.
    [Fact]
    public async Task AnIPv4PeerArrivingMappedIntoIPv6IsLookedUpAsIPv4()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(
            o => o.Client = client, peer: IPAddress.Parse("::ffff:45.83.91.1"));

        var body = await Json(host, "/");
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task APrivateClientAddressIsAnsweredLocallyAndNeverBlocks()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            },
            peer: IPAddress.Loopback);

        var answer = await host.GetTestClient().GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Empty(handler.Asked);
        // Answered by the middleware itself, or this test would pass unmounted.
        var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.True(body.GetProperty("is_bogon").GetBoolean());
    }

    // ASP.NET Core writes a link-local peer with the zone it arrived on, fe80::1%12, which the
    // default selector passes on as it is.
    [Fact]
    public async Task ALinkLocalPeerWithItsZoneIsAnsweredLocallyAndWarnedOfOnce()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        var warnings = new List<string>();
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.OnWarn = warnings.Add;
            },
            peer: new IPAddress(IPAddress.Parse("fe80::1").GetAddressBytes(), 12));

        await Json(host, "/");
        var body = await Json(host, "/");

        Assert.Equal("fe80::1%12", body.GetProperty("ip").GetString());
        Assert.True(body.GetProperty("is_bogon").GetBoolean());
        Assert.Single(warnings);
        Assert.Empty(handler.Asked);
    }

    // A header a visitor writes can name a new private address on every request, so the warning is
    // said once for its kind rather than once an address.
    [Fact]
    public async Task ThePrivateAddressWarningIsSaidOnceWhateverTheAddress()
    {
        var corpus = Corpus.Data.GetProperty("middleware").GetProperty("bogonWarning");
        var expected = corpus.GetProperty("warnings").GetInt32();
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            o.BlockCondition = new[] { new Condition { ["is_hosting"] = true } };
            o.OnWarn = warnings.Add;
        });

        foreach (var ip in corpus.GetProperty("ips").EnumerateArray())
        {
            var body = await Json(host, "/", ("CF-Connecting-IP", ip.GetString()!));
            Assert.True(body.GetProperty("is_bogon").GetBoolean(), ip.GetString());
        }

        Assert.Equal(expected, warnings.Count);
        Assert.Empty(handler.Asked);

        // A warning of another kind is still said.
        await Json(host, "/", ("CF-Connecting-IP", PublicIp));
        Assert.Equal(expected + 1, warnings.Count);
        Assert.Contains("is_hosting", warnings[^1]);
    }

    // Any text may follow a zone's %, and a visitor can write the header it is in.
    [Fact]
    public async Task ThePrivateAddressWarningNamesTheAddressWithoutItsZone()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            o.OnWarn = warnings.Add;
        });

        var body = await Json(host, "/", ("CF-Connecting-IP", "fe80::1%forged log text"));

        var warning = Assert.Single(warnings);
        Assert.Contains("as fe80::1, which is not a public address", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("forged", warning, StringComparison.Ordinal);
        Assert.Equal("fe80::1%forged log text", body.GetProperty("ip").GetString());
        Assert.Empty(handler.Asked);
    }

    // Built with the key from configuration and nothing else, set as the README has it, and unset,
    // where the README's own app stops: every other test hands the middleware a client. The loopback peer is a bogon, so the
    // answer is the middleware's own and nothing leaves the machine.
    [Theory]
    [InlineData("vd_example_key")]
    [InlineData(null)]
    public async Task TheReadmesSetupStartsAndAttachesAnAnswer(string? key)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["VPNDETECTION_API_KEY"] = key;
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            return next();
        });

        app.UseVPNDetection(o => o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"]);

        app.MapGet("/", (HttpContext context) =>
        {
            var found = context.GetVPNDetection();
            return found?.Result?.IsBogon == true ? "bogon" : "nothing attached";
        });
        await app.StartAsync();

        Assert.Equal("bogon", await app.GetTestClient().GetStringAsync("/"));
    }

    // The same setup again, from a PUBLIC peer with a forged X-Forwarded-For, the lookup
    // answered by a recording API: a middleware that dropped the key, or read the header by
    // default, would pass the test above, since a loopback peer is answered with no request.
    [Theory]
    [InlineData("vd_example_key", "Bearer vd_example_key")]
    [InlineData(null, null)]
    public async Task TheReadmesKeyReachesTheApiForAPublicPeer(string? key, string? sent)
    {
        await using var api = await RecordingApi.StartAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["VPNDETECTION_API_KEY"] = key;
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(PublicIp);
            return next();
        });

        app.UseVPNDetection(o =>
        {
            o.ApiKey = builder.Configuration["VPNDETECTION_API_KEY"];
            o.BaseUrl = api.BaseUrl;
        });

        app.MapGet("/", (HttpContext context) =>
            context.GetVPNDetection()?.Result?.Ip ?? "nothing attached");
        await app.StartAsync();

        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "1.1.1.1");
        var answer = await app.GetTestClient().SendAsync(request);

        Assert.Equal(PublicIp, await answer.Content.ReadAsStringAsync());
        Assert.Equal(new[] { $"/{PublicIp}" }, api.Asked);
        Assert.Equal(new[] { sent }, api.Authorizations);
    }

    [Fact]
    public async Task AConditionThatConstrainsNothingIsRefusedWhenTheAppStarts()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Host(o =>
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = false } }));
        Assert.Contains("constrains nothing", error.Message);
    }

    [Fact]
    public async Task AnEmptyConditionListStopsTheAppButAnUnsetOneAllowsEnrichment()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        using var host = await Host(options =>
        {
            options.Client = client;
            Assert.Null(options.BlockCondition);
        }, IPAddress.Parse(PublicIp));
        var attached = await Json(host, "/");
        Assert.True(attached.GetProperty("attached").GetBoolean());
        Assert.Equal(PublicIp, Assert.Single(handler.Asked));

        var error = await Assert.ThrowsAsync<ArgumentException>(() => Host(o => o.BlockCondition = []));
        Assert.Contains("empty", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConditionOnIsBogonReachesALocalAnswerAndAPublicPeersAnswer()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(extra: ""","is_bogon":false"""));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.Header("X-Client-IP");
            o.BlockCondition = [new Condition { ["is_bogon"] = true }];
            o.OnMissingField = MiddlewareOptions<HttpContext>.MissingField.Throw;
        });

        var attached = await Json(host, "/", ("X-Client-IP", PublicIp));
        Assert.False(attached.GetProperty("is_bogon").GetBoolean());
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Client-IP", "10.0.0.1");
        var response = await host.GetTestClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(PublicIp, Assert.Single(handler.Asked));
    }

    [Fact]
    public async Task MountedOptionsCanBeWrittenAsJsonWithACustomRefusal()
    {
        VPNDetectionOptions? mounted = null;
        using var host = await Host(o =>
        {
            mounted = o;
            o.ApiKey = "test-key";
            o.OnBlocked = (context, _) => context.Response.WriteAsync("denied");
            o.FailClosed = true;
        });

        var json = JsonSerializer.Serialize(mounted);

        Assert.Contains("\"FailClosed\":true", json, StringComparison.Ordinal);
        Assert.DoesNotContain("OnBlocked", json, StringComparison.Ordinal);
        Assert.DoesNotContain("test-key", json, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CorpusConditions))]
    public async Task CorpusThroughThePipeline(string name, string why, JsonElement c)
    {
        _ = name;
        var ip = c.TryGetProperty("bogon", out var bogon)
            ? bogon.GetString()!
            : c.GetProperty("body").GetProperty("ip").GetString()!;
        var body = c.TryGetProperty("body", out var served)
            ? served.GetRawText()
            : Stub.Lookup();
        var (client, _) = Stub.Serving(body);
        var warnings = new List<string>();

        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => ip;
            o.BlockCondition = Corpus.Conditions(c.GetProperty("condition"));
            o.OnWarn = warnings.Add;
        });

        var answer = await host.GetTestClient().GetAsync("/");
        var expect = c.GetProperty("expect");
        Assert.Equal(
            expect.GetProperty("blocked").GetBoolean() ? HttpStatusCode.Forbidden : HttpStatusCode.OK,
            answer.StatusCode);
        if (answer.StatusCode == HttpStatusCode.OK)
        {
            // A request let through carries the answer the condition was judged on: without this,
            // every case expecting no block would pass with the middleware removed.
            var attached = JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
            Assert.True(attached.GetProperty("attached").GetBoolean());
            Assert.Equal(ip, attached.GetProperty("ip").GetString());
        }

        var missing = expect.GetProperty("missing").EnumerateArray().Select(m => m.GetString()!).ToList();
        var reported = warnings.Where(w => w.Contains("does not include", StringComparison.Ordinal)).ToList();
        Assert.Equal(missing.Count == 0 ? 0 : 1, reported.Count);
        foreach (var member in missing)
        {
            Assert.Contains(member, reported[0], StringComparison.Ordinal);
        }
        _ = why;
    }

    public static TheoryData<string, string, JsonElement> CorpusConditions()
    {
        var data = new TheoryData<string, string, JsonElement>();
        foreach (var c in Corpus.Data.GetProperty("middleware").GetProperty("conditions").EnumerateArray())
        {
            data.Add(c.GetProperty("name").GetString()!, c.GetProperty("why").GetString()!, c);
        }
        return data;
    }

    /// <summary>An app whose one endpoint reports back what the middleware attached.</summary>
    private static async Task<IHost> Host(
        Action<VPNDetectionOptions> configure, IPAddress? peer = null)
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services => services.AddRouting())
                .Configure(app =>
                {
                    if (peer is not null)
                    {
                        app.Use((context, next) =>
                        {
                            context.Connection.RemoteIpAddress = peer;
                            return next();
                        });
                    }
                    app.UseVPNDetection(configure);
                    // Serialized and written, rather than WriteAsJsonAsync: System.Text.Json
                    // 10 demands PipeWriter.UnflushedBytes, which ASP.NET Core 8's TestServer
                    // writer does not implement, so every test throws on the `latest` leg of
                    // the matrix while passing on the floor.
                    app.Run(async context =>
                    {
                        Lookup? found = context.GetVPNDetection();
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync(JsonSerializer.Serialize(new
                        {
                            attached = found is not null,
                            ip = found?.Ip,
                            is_vpn = found?.Result?.IsVpn,
                            is_bogon = found?.Result?.IsBogon,
                            result = found?.Result is not null,
                            error = found?.Error?.GetType().Name,
                            error_kind = found?.Error?.Kind.ToString(),
                        }));
                    });
                }))
            .StartAsync();
        return host;
    }

    private static async Task<JsonElement> Json(
        IHost host, string path, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }
        var answer = await host.GetTestClient().SendAsync(request);
        return JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    /// <summary>
    /// A stand-in API on a real socket, answering every lookup and recording the path and the
    /// Authorization header of each request.
    /// </summary>
    private sealed class RecordingApi : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly List<string> asked = new();
        private readonly List<string?> authorizations = new();

        private RecordingApi(WebApplication app) => this.app = app;

        internal string BaseUrl => app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

        internal IReadOnlyList<string> Asked
        {
            get
            {
                lock (asked)
                {
                    return asked.ToArray();
                }
            }
        }

        internal IReadOnlyList<string?> Authorizations
        {
            get
            {
                lock (asked)
                {
                    return authorizations.ToArray();
                }
            }
        }

        internal static async Task<RecordingApi> StartAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            var api = new RecordingApi(app);
            app.Run(async context =>
            {
                var path = context.Request.Path.Value!;
                lock (api.asked)
                {
                    api.asked.Add(path);
                    api.authorizations.Add(context.Request.Headers.Authorization.FirstOrDefault());
                }
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(
                    Stub.Lookup().Replace("$IP", path.TrimStart('/'), StringComparison.Ordinal));
            });
            await app.StartAsync();
            return api;
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
