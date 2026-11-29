using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using VPNDetection.Middleware;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// A lookup whose organization's lookups with every field are used is a failed one: the base raises
/// <c>quota_exceeded</c> with the basics, so the request fails open with nothing attached and no
/// condition evaluated, <c>FailClosed</c> refuses it as any failed lookup, and an error is logged,
/// naming it, at most once a minute.
/// </summary>
public class CappedLookupTests
{
    private const string PublicIp = "146.70.116.130";

    private static readonly string CappedBody = Corpus.Data.GetProperty("middleware").GetProperty("capped")
        .GetProperty("body").GetRawText();

    private static readonly IReadOnlyList<Condition> BlocksIfEvaluated =
        [new Condition { ["location"] = new Condition { ["country"] = "AT" } }];

    [Fact]
    public async Task ACappedLookupPassesWithTheFailureAttachedAndNoAnswerAndNoConditionRun()
    {
        var (client, handler) = Stub.Serving(CappedBody);
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = BlocksIfEvaluated;
        });

        var response = await host.GetTestClient().GetAsync("/");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        // The basics satisfy the condition, so a block would show it had been evaluated.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.False(body.GetProperty("result").GetBoolean());
        Assert.Equal("QuotaExceeded", body.GetProperty("error_kind").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task FailClosedRefusesACappedLookupAsAnyFailedOne()
    {
        var (client, _) = Stub.Serving(CappedBody);
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = [new Condition { ["is_vpn"] = true }];
            o.FailClosed = true;
        });

        var response = await host.GetTestClient().GetAsync("/");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ACappedLookupIsLoggedAtErrorLevelNamingQuotaExceededOnceHoweverManyRequests()
    {
        var logged = new CapturedLogs();
        var (client, _) = Stub.Serving(CappedBody);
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

        var entry = Assert.Single(logged.Entries.Where(e => e.Category.Contains("VPNDetection", StringComparison.Ordinal)));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("quota_exceeded", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUncappedRequestLogsNothing()
    {
        var logged = new CapturedLogs();
        var (client, _) = Stub.Serving("""{"ip":"$IP","is_vpn":false,"cap_reached":false}""");
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = [new Condition { ["is_vpn"] = true }];
            },
            logged);

        var body = JsonDocument.Parse(await (await host.GetTestClient().GetAsync("/")).Content.ReadAsStringAsync()).RootElement;

        Assert.True(body.GetProperty("result").GetBoolean());
        Assert.Empty(logged.Entries.Where(e => e.Level >= LogLevel.Warning));
    }

    [Fact]
    public async Task OnErrorTakesTheLogInPlaceOfTheAppsLogger()
    {
        var logged = new CapturedLogs();
        var lines = new List<string>();
        var (client, _) = Stub.Serving(CappedBody);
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
        Assert.Empty(logged.Entries.Where(e => e.Category.Contains("VPNDetection", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheCorpusCappedCaseHoldsThroughThePipeline()
    {
        var capped = Corpus.Data.GetProperty("middleware").GetProperty("capped");
        var expect = capped.GetProperty("expect");
        var condition = Corpus.Conditions(capped.GetProperty("condition"));
        var logged = new CapturedLogs();
        var (client, _) = Stub.Serving(CappedBody);
        var (closedClient, _) = Stub.Serving(CappedBody);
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

        Assert.Equal(expect.GetProperty("failOpen").GetProperty("passes").GetBoolean(), passed.IsSuccessStatusCode);
        Assert.Equal(expect.GetProperty("failClosed").GetProperty("passes").GetBoolean(), refused.IsSuccessStatusCode);
        var entry = Assert.Single(logged.Entries.Where(e => e.Category.Contains("VPNDetection", StringComparison.Ordinal)));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(expect.GetProperty("log").GetProperty("names").GetString()!, entry.Message, StringComparison.Ordinal);
    }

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
