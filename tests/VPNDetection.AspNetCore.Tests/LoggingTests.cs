using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using VPNDetection.Middleware;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// What an app's own log holds when something is wrong, and what a long agent does to the gate,
/// each through a real request from a public peer.
/// </summary>
public class LoggingTests
{
    private static readonly JsonElement Middleware = Corpus.Data.GetProperty("middleware");
    private static readonly IPAddress Visitor = IPAddress.Parse("146.70.116.130");

    [Fact]
    public async Task ALongAgentStaysRefusedAndIsSentCutToWhatTheApiReads()
    {
        var c = Middleware.GetProperty("longAgent");
        foreach (var a in c.GetProperty("agents").EnumerateArray())
        {
            var agent = a.GetProperty("prefix").GetString()!
                + string.Concat(Enumerable.Repeat(a.GetProperty("repeat").GetString()!, a.GetProperty("times").GetInt32()));
            var sent = new List<string>();
            var api = new Api(request =>
            {
                var query = request.RequestUri!.Query.TrimStart('?').Split('&')
                    .FirstOrDefault(pair => pair.StartsWith("user_agent=", StringComparison.Ordinal));
                if (query is not null)
                {
                    sent.Add(Uri.UnescapeDataString(query["user_agent=".Length..]));
                }
                // What a server does with a URL past its limit.
                return request.RequestUri!.AbsoluteUri.Length > 16_384
                    ? Answer(414, "too long")
                    : Answer(200, $$"""{"ip":"{{Visitor}}","is_vpn":true}""");
            });
            using var host = await Host(
                o =>
                {
                    o.Client = api.Client();
                    o.AllowBots = true;
                    o.BlockCondition = [new Condition { ["is_vpn"] = true }];
                },
                new Logs());

            var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.TryAddWithoutValidation("User-Agent", agent);
            var answer = await host.GetTestClient().SendAsync(request);

            Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
            Assert.Equal(c.GetProperty("expect").GetProperty("requests").GetInt32(), api.Calls);
            var got = Assert.Single(sent);
            Assert.Equal(a.GetProperty("sentBytes").GetInt32(), Encoding.UTF8.GetByteCount(got));
            Assert.StartsWith(got, agent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EachFailedLookupReachesTheAppsLogOnceAtItsLevel()
    {
        foreach (var c in Middleware.GetProperty("failedLookups").GetProperty("cases").EnumerateArray())
        {
            var name = c.GetProperty("name").GetString()!;
            var api = new Api(_ =>
            {
                var response = Answer(c.GetProperty("status").GetInt32(), c.GetProperty("body").GetRawText());
                foreach (var header in c.GetProperty("headers").EnumerateObject())
                {
                    response.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString());
                }
                return response;
            });
            foreach (var failClosed in new[] { false, true })
            {
                var logs = new Logs();
                using var host = await Host(
                    o =>
                    {
                        o.Client = api.Client();
                        o.BlockCondition = [new Condition { ["is_vpn"] = true }];
                        o.FailClosed = failClosed;
                    },
                    logs);

                for (var i = 0; i < 3; i++)
                {
                    var answer = await host.GetTestClient().GetAsync("/");
                    Assert.Equal(failClosed ? HttpStatusCode.Forbidden : HttpStatusCode.OK, answer.StatusCode);
                }

                if (c.GetProperty("log").ValueKind == JsonValueKind.Null)
                {
                    Assert.True(logs.Ours.Count == 0, name);
                    continue;
                }
                var line = Assert.Single(logs.Ours);
                var log = c.GetProperty("log");
                Assert.Equal(
                    log.GetProperty("level").GetString() == "error" ? LogLevel.Error : LogLevel.Warning, line.Level);
                Assert.Contains($"failed with {log.GetProperty("names").GetString()}", line.Message);
                Assert.DoesNotContain(Visitor.ToString(), line.Message);
            }
        }
    }

    [Fact]
    public async Task NoKeyIsWarnedOfInTheAppsLogWhenTheMiddlewareIsBuilt()
    {
        var c = Middleware.GetProperty("noKey");
        foreach (var key in c.GetProperty("keys").EnumerateArray())
        {
            var logs = new Logs();
            using var host = await Host(o => o.ApiKey = key.GetString(), logs);

            var line = Assert.Single(logs.Ours);
            Assert.Equal(LogLevel.Warning, line.Level);
            Assert.Contains(c.GetProperty("names").GetString()!, line.Message);
        }

        var quiet = new Logs();
        using var keyed = await Host(o => o.ApiKey = "a-key", quiet);
        using var borrowed = await Host(o => o.Client = new VpnDetectionClient(), quiet);
        Assert.Empty(quiet.Ours);
    }

    [Fact]
    public async Task AWarningReachesTheAppsLogUnlessOnWarnNamesAnotherPlace()
    {
        var api = new Api(_ => Answer(200, $$$"""{"ip":"{{{Visitor}}}","is_vpn":true,"vpn":{"provider":"p"}}"""));
        void Gated(VPNDetectionOptions o)
        {
            o.Client = api.Client();
            o.BlockCondition = [new Condition { ["vpn"] = new Condition { ["confidence"] = "high" } }];
        }

        var logs = new Logs();
        using var host = await Host(Gated, logs);
        Assert.Equal(HttpStatusCode.OK, (await host.GetTestClient().GetAsync("/")).StatusCode);
        var line = Assert.Single(logs.Ours);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("vpn.confidence", line.Message);

        var own = new List<string>();
        var silent = new Logs();
        using var told = await Host(
            o =>
            {
                Gated(o);
                o.OnWarn = own.Add;
            },
            silent);
        await told.GetTestClient().GetAsync("/");
        Assert.Contains("vpn.confidence", Assert.Single(own));
        Assert.Empty(silent.Ours);
    }

    // The zone is whatever the visitor wrote into the header the selector reads.
    [Fact]
    public async Task TheCorpusZonedAddressReachesTheLogWithoutItsZone()
    {
        var zoned = Middleware.GetProperty("bogonWarning").GetProperty("zoned");
        var api = new Api(_ => Answer(500, ""));
        var logs = new Logs();
        using var host = await Host(
            o =>
            {
                o.Client = api.Client();
                o.IpSelector = _ => zoned.GetProperty("ip").GetString();
            },
            logs);

        await host.GetTestClient().GetAsync("/");

        var line = Assert.Single(logs.Ours);
        Assert.Contains($"as {zoned.GetProperty("names").GetString()}, which is not a public address", line.Message);
        Assert.DoesNotContain("forged", line.Message, StringComparison.Ordinal);
        Assert.Equal(0, api.Calls);
    }

    private static HttpResponseMessage Answer(int status, string body)
        => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Api(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int calls;

        internal int Calls => calls;

        internal VpnDetectionClient Client() => new(new VpnDetectionClientOptions
        {
            CacheEnabled = false,
            Retries = 0,
            HttpClient = new HttpClient(this, disposeHandler: false),
        });

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            var response = respond(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static async Task<IHost> Host(Action<VPNDetectionOptions> configure, Logs logs)
        => await new HostBuilder()
            .ConfigureLogging(logging => logging.AddProvider(logs))
            .ConfigureWebHost(web => web
                .UseTestServer()
                .Configure(app =>
                {
                    app.Use((context, next) =>
                    {
                        context.Connection.RemoteIpAddress = Visitor;
                        return next();
                    });
                    app.UseVPNDetection(configure);
                    app.Run(context => context.Response.WriteAsync("ok"));
                }))
            .StartAsync();

    private sealed record Line(string Category, LogLevel Level, string Message);

    private sealed class Logs : ILoggerProvider
    {
        private readonly List<Line> lines = new();

        /// <summary>What the middleware logged, as against the host's own entries.</summary>
        internal IReadOnlyList<Line> Ours
        {
            get
            {
                lock (lines)
                {
                    return lines.Where(line => line.Category.Contains("VPNDetection", StringComparison.Ordinal)).ToArray();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Capture(Logs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (owner.lines)
                {
                    owner.lines.Add(new Line(category, logLevel, formatter(state, exception)));
                }
            }
        }
    }
}
