using System.Net;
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
/// A key past its quota gets a 429 <c>quota_exceeded</c>, no <c>Retry-After</c> and no answer. The
/// request fails open with nothing attached, <c>FailClosed</c> refuses it, and an error naming
/// <c>quota_exceeded</c> is logged at most once a minute per middleware, however many requests the
/// quota refuses; a failure that is not <c>quota_exceeded</c> writes no such line.
/// </summary>
public class SpentQuotaLookupTests
{
    private const string PublicIp = "146.70.116.130";

    private static readonly JsonElement Spent = Corpus.Data.GetProperty("middleware").GetProperty("quotaSpent");

    private static readonly string SpentBody = Spent.GetProperty("body").GetRawText();

    private static readonly int SpentStatus = Spent.GetProperty("status").GetInt32();

    private static readonly IReadOnlyList<Condition> BlocksIfEvaluated =
        [new Condition { ["is_vpn"] = true }];

    [Fact]
    public async Task ASpentQuotaPassesWithTheFailureAttachedAndNoAnswerAndNoConditionRun()
    {
        var (client, handler) = Stub.Serving(SpentBody, SpentStatus);
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = BlocksIfEvaluated;
        });

        var response = await host.GetTestClient().GetAsync("/");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.False(body.GetProperty("result").GetBoolean());
        Assert.Equal("QuotaExceeded", body.GetProperty("error_kind").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task FailClosedRefusesASpentQuotaAsAnyFailedLookup()
    {
        var (client, _) = Stub.Serving(SpentBody, SpentStatus);
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = BlocksIfEvaluated;
            o.FailClosed = true;
        });

        var response = await host.GetTestClient().GetAsync("/");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ASpentQuotaIsLoggedAtErrorLevelNamingQuotaExceededOnceHoweverManyRequests()
    {
        var logged = new CapturedLogs();
        var (client, _) = Stub.Serving(SpentBody, SpentStatus);
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
            },
            logged);

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await host.GetTestClient().GetAsync("/")).StatusCode);
        }

        var entry = Assert.Single(logged.Entries, IsOurs);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("quota_exceeded", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnErrorTakesASpentQuotasLogInPlaceOfTheAppsLogger()
    {
        var logged = new CapturedLogs();
        var lines = new List<string>();
        var (client, _) = Stub.Serving(SpentBody, SpentStatus);
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.OnError = lines.Add;
            },
            logged);

        await host.GetTestClient().GetAsync("/");
        await host.GetTestClient().GetAsync("/");

        Assert.Contains("quota_exceeded", Assert.Single(lines), StringComparison.Ordinal);
        Assert.DoesNotContain(logged.Entries, IsOurs);
    }

    // The kind each failure is attached as, so the test fails with the middleware removed: through
    // 5.0.2 it asserted only what an app with no middleware also shows, no line and no QuotaExceeded.
    [Theory]
    [InlineData(500, "ServerError")]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "Forbidden")]
    [InlineData(400, "BadRequest")]
    public async Task AFailureThatIsNotQuotaExceededWritesNoSuchLine(int status, string kind)
    {
        var logged = new CapturedLogs();
        var (client, handler) = Stub.Serving("""{"error":"no"}""", status);
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = BlocksIfEvaluated;
            },
            logged);

        var body = JsonDocument.Parse(await (await host.GetTestClient().GetAsync("/")).Content.ReadAsStringAsync()).RootElement;

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.False(body.GetProperty("result").GetBoolean());
        Assert.Equal(kind, body.GetProperty("error_kind").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
        Assert.DoesNotContain(logged.Entries, e => IsOurs(e) && e.Message.Contains("quota_exceeded", StringComparison.Ordinal));
        // A refused key has an error line of its own, which is not the quota's.
        Assert.Equal(status is 401 or 403 ? 1 : 0, logged.Entries.Count(e => IsOurs(e) && e.Level >= LogLevel.Error));
    }

    [Fact]
    public async Task TheCorpusSpentQuotaCaseHoldsThroughThePipeline()
    {
        var expect = Spent.GetProperty("expect");
        var condition = Corpus.Conditions(Spent.GetProperty("condition"));
        var logged = new CapturedLogs();
        var (client, _) = Stub.Serving(SpentBody, SpentStatus);
        var (closedClient, _) = Stub.Serving(SpentBody, SpentStatus);
        using var open = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = condition;
            },
            logged);
        using var closed = await Host(o =>
        {
            o.Client = closedClient;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = condition;
            o.FailClosed = true;
        });

        var passed = await open.GetTestClient().GetAsync("/");
        var refused = await closed.GetTestClient().GetAsync("/");
        var openBody = JsonDocument.Parse(await passed.Content.ReadAsStringAsync()).RootElement;
        for (var i = 0; i < 5; i++)
        {
            await open.GetTestClient().GetAsync("/");
        }

        Assert.Equal(expect.GetProperty("failOpen").GetProperty("passes").GetBoolean(), passed.IsSuccessStatusCode);
        Assert.Equal(!expect.GetProperty("failOpen").GetProperty("attached").GetBoolean(), !openBody.GetProperty("result").GetBoolean());
        Assert.Equal(expect.GetProperty("failClosed").GetProperty("passes").GetBoolean(), refused.IsSuccessStatusCode);
        var entry = Assert.Single(logged.Entries, IsOurs);
        Assert.Equal(expect.GetProperty("log").GetProperty("level").GetString(), entry.Level.ToString().ToLowerInvariant());
        Assert.Contains(expect.GetProperty("log").GetProperty("names").GetString()!, entry.Message, StringComparison.Ordinal);
    }

    // What the middleware logged, as against the host's own entries.
    private static bool IsOurs(Entry entry) => entry.Category.Contains("VPNDetection", StringComparison.Ordinal);

    private static async Task<IHost> Host(Action<VPNDetectionOptions> configure, CapturedLogs? logs = null)
        => await new HostBuilder()
            .ConfigureLogging(logging =>
            {
                if (logs is not null)
                {
                    logging.AddProvider(logs);
                }
            })
            .ConfigureWebHost(web => web
                .UseTestServer()
                .Configure(app =>
                {
                    app.UseVPNDetection(configure);
                    app.Run(async context =>
                    {
                        Lookup? found = context.GetVPNDetection();
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync(JsonSerializer.Serialize(new
                        {
                            attached = found is not null,
                            result = found?.Result is not null,
                            error_kind = found?.Error?.Kind.ToString(),
                        }));
                    });
                }))
            .StartAsync();

    private sealed record Entry(string Category, LogLevel Level, string Message);

    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly List<Entry> entries = new();

        internal IReadOnlyList<Entry> Entries
        {
            get
            {
                lock (entries)
                {
                    return entries.ToArray();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (owner.entries)
                {
                    owner.entries.Add(new Entry(category, logLevel, formatter(state, exception)));
                }
            }
        }
    }
}
