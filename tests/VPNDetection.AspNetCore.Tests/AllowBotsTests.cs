using System.Net;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using VPNDetection.Middleware;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// <c>AllowBots</c> built the way the README builds it, from a PUBLIC peer unless a test names a
/// bogon, against a recording API that answers the peer as a VPN with the verdict it names for the
/// agent that arrived: the agent it records is the request's own, so a middleware sending none, or
/// another, fails.
/// </summary>
public class AllowBotsTests
{
    private const string PublicIp = "45.83.91.1";
    private const string Googlebot = "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)";

    [Theory]
    [InlineData("verified", HttpStatusCode.OK)]
    [InlineData("spoofed", HttpStatusCode.Forbidden)]
    [InlineData("not_bot", HttpStatusCode.Forbidden)]
    public async Task AVerifiedCrawlerPassesAConditionItOtherwiseMeets(string verdict, HttpStatusCode status)
    {
        await using var api = await AgentApi.StartAsync(verdict);
        await using var app = await App(api, allowBots: true);

        var answer = await Send(app, Googlebot);

        Assert.Equal(status, answer.StatusCode);
        Assert.Equal(new string?[] { Googlebot }, api.Agents);
        if (status == HttpStatusCode.OK)
        {
            Assert.Equal($"{PublicIp} verified", await answer.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task OffSendsNoAgentAndRefusesTheCrawler()
    {
        await using var api = await AgentApi.StartAsync("verified");
        await using var app = await App(api, allowBots: false);

        var answer = await Send(app, Googlebot);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(new string?[] { null }, api.Agents);
    }

    // A keyless client is answered no verdict, no bot flag and no AS type, so a crawler gets no pass
    // and the middleware says so once: the answer is read all the same, and refuses the VPN.
    [Fact]
    public async Task AKeylessAppGetsNoBotPassAndSaysSo()
    {
        await using var api = await AgentApi.StartAsync(null);
        var warnings = new List<string>();
        await using var app = await App(api, allowBots: true, key: null, warnings);

        var answer = await Send(app, Googlebot);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(new string?[] { Googlebot }, api.Agents);
        Assert.Equal(2, warnings.Count);
        Assert.Contains("no API key", warnings[0], StringComparison.Ordinal);
        Assert.Contains("no crawler is let through", warnings[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAbsentHeaderSendsNone()
    {
        await using var api = await AgentApi.StartAsync("verified");
        await using var app = await App(api, allowBots: true);

        var answer = await Send(app, null);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(new string?[] { null }, api.Agents);
    }

    // A bogon peer, local development behind no proxy, is answered locally and carries no verdict,
    // and that is no plan gap: OnMissingField set to Throw answered a crawler's request there with a
    // 500, and Warn logged "your plan does not include" for it. Nothing reaches the API either.
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.0.0.1", true)]
    [InlineData("10.0.0.1", false)]
    [InlineData("::1", true)]
    [InlineData("::1", false)]
    public async Task ABogonPeerWithACrawlerAgentIsNoPlanGap(string peer, bool throws)
    {
        await using var api = await AgentApi.StartAsync("spoofed");
        var warnings = new List<string>();
        await using var app = await App(
            api, allowBots: true, warnings: warnings, peer: peer,
            condition: new Condition { ["user_agent"] = new Condition { ["verdict"] = "spoofed" } },
            onMissing: throws ? MiddlewareOptions<HttpContext>.MissingField.Throw : MiddlewareOptions<HttpContext>.MissingField.Warn);

        var answer = await Send(app, Googlebot);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal($"{peer} ", await answer.Content.ReadAsStringAsync());
        Assert.Empty(api.Agents);
        Assert.DoesNotContain(warnings, message => message.Contains("does not include", StringComparison.Ordinal));
    }

    // A header a visitor writes can name one address under any zone, so a zoned text sends no agent
    // and earns none past the address's four.
    [Fact]
    public async Task ANewZoneOnAnAddressEarnsNoFreshAgents()
    {
        const string Address = "2606:4700:4700::1111";
        await using var api = await AgentApi.StartAsync("verified");
        await using var app = await App(api, allowBots: true, ipHeader: "CF-Connecting-IP");

        for (var n = 1; n <= 4; n++)
        {
            await Send(app, $"Examplebot/{n}.0", Address);
        }
        for (var n = 5; n <= 8; n++)
        {
            await Send(app, $"Examplebot/{n}.0", $"{Address}%{n}");
        }

        Assert.Equal(8, api.Agents.Count);
        Assert.Equal(4, api.Agents.Count(agent => agent is not null));
    }

    private static async Task<HttpResponseMessage> Send(WebApplication app, string? agent, string? ip = null)
    {
        var client = app.GetTestClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        // The test client's own User-Agent, if it carries one, is no visitor's.
        client.DefaultRequestHeaders.UserAgent.Clear();
        request.Headers.Remove("User-Agent");
        if (agent is not null)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", agent);
        }
        if (ip is not null)
        {
            request.Headers.TryAddWithoutValidation("CF-Connecting-IP", ip);
        }
        return await client.SendAsync(request);
    }

    // The README's setup, AllowBots set, refusing every VPN or the condition a test names.
    private static async Task<WebApplication> App(
        AgentApi api, bool allowBots, string? key = "vd_example_key", List<string>? warnings = null,
        string peer = PublicIp, Condition? condition = null,
        MiddlewareOptions<HttpContext>.MissingField onMissing = MiddlewareOptions<HttpContext>.MissingField.Warn,
        string? ipHeader = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            return next();
        });
        app.UseVPNDetection(o =>
        {
            o.ApiKey = key;
            o.BaseUrl = api.BaseUrl;
            o.AllowBots = allowBots;
            o.OnMissingField = onMissing;
            if (ipHeader is not null)
            {
                o.IpSelector = IpSelectors.Header(ipHeader);
            }
            if (warnings is not null)
            {
                o.OnWarn = warnings.Add;
            }
            o.BlockCondition = new[] { condition ?? new Condition { ["is_vpn"] = true } };
        });
        app.MapGet("/", (HttpContext context) =>
        {
            var result = context.GetVPNDetection()?.Result;
            return $"{result?.Ip} {result?.UserAgent?.Verdict}";
        });
        await app.StartAsync();
        return app;
    }

    private sealed class AgentApi : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly List<string?> agents = new();

        private AgentApi(WebApplication app) => this.app = app;

        internal string BaseUrl => app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

        internal IReadOnlyList<string?> Agents
        {
            get
            {
                lock (agents)
                {
                    return agents.ToArray();
                }
            }
        }

        // A null verdict is a keyless client's answer: no verdict, no bot flag and no AS type.
        internal static async Task<AgentApi> StartAsync(string? verdict)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            var api = new AgentApi(app);
            app.Run(async context =>
            {
                string? agent = context.Request.Query.TryGetValue("user_agent", out var sent) ? sent.ToString() : null;
                lock (api.agents)
                {
                    api.agents.Add(agent);
                }
                var answer = new JsonObject { ["ip"] = context.Request.Path.Value!.TrimStart('/'), ["is_vpn"] = true };
                if (agent is not null && verdict is not null)
                {
                    answer["user_agent"] = new JsonObject { ["agent"] = "Googlebot", ["kind"] = "bot", ["verdict"] = verdict };
                }
                if (verdict is null)
                {
                    answer["asn"] = new JsonObject
                    {
                        ["asn"] = 9009,
                        ["name"] = "M247 Europe SRL",
                        ["domain"] = "m247global.com",
                        ["prefix"] = "146.70.116.0/24",
                        ["country"] = "RO",
                        ["rpki_status"] = "valid",
                    };
                }
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(answer.ToJsonString());
            });
            await app.StartAsync();
            return api;
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
