using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// A request carrying <c>X-Forwarded-For</c> twice, the visitor's forged line first and the proxy's
/// second, is one list (RFC 9110 section 5.3): the depth-1 selector must look up the PROXY's entry.
/// ASP.NET Core hands a repeated header over as <c>StringValues</c>, and the adapter's reader calls
/// <c>ToString()</c> on it, which joins every line with a comma, so the two lines arrive as one list
/// where Go's <c>Header.Get</c> and a servlet's <c>getHeader</c> return the first alone.
/// </summary>
public class ForwardedForTests
{
    // Both public, so the lookup reaches the stub whichever line a selector reads.
    private const string Forged = "9.9.9.9";
    private const string Proxy = "45.83.91.1";

    [Fact]
    public async Task TwoLinesThroughTheTestClientAreOneListAndDepthOneIsTheProxys()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        var lines = -1;
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .Configure(app =>
                {
                    app.Use((context, next) =>
                    {
                        // The framework really carries two lines, not one joined string.
                        lines = context.Request.Headers["X-Forwarded-For"].Count;
                        return next();
                    });
                    app.UseVPNDetection(o =>
                    {
                        o.Client = client;
                        o.IpSelector = IpSelectors.ForwardedFor(1);
                    });
                    app.Run(context => Task.CompletedTask);
                }))
            .StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Forwarded-For", Forged);
        request.Headers.Add("X-Forwarded-For", Proxy);

        var response = await host.GetTestClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, lines);
        Assert.Equal(new[] { Proxy }, handler.Asked);
    }

    [Fact]
    public async Task TwoLinesOnARealSocketAreOneListAndDepthOneIsTheProxys()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var lines = -1;
        app.Use((context, next) =>
        {
            lines = context.Request.Headers["X-Forwarded-For"].Count;
            return next();
        });
        app.UseVPNDetection(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.ForwardedFor(1);
        });
        app.Run(async context =>
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { ip = context.GetVPNDetection()?.Ip }));
        });
        await app.StartAsync();
        var url = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());

        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, url.Port);
        var stream = socket.GetStream();
        var wire = Encoding.ASCII.GetBytes(
            $"GET / HTTP/1.1\r\nHost: 127.0.0.1\r\nX-Forwarded-For: {Forged}\r\nX-Forwarded-For: {Proxy}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(wire);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var answer = await reader.ReadToEndAsync();

        Assert.StartsWith("HTTP/1.1 200", answer, StringComparison.Ordinal);
        Assert.Contains($"\"ip\":\"{Proxy}\"", answer, StringComparison.Ordinal);
        Assert.Equal(2, lines);
        Assert.Equal(new[] { Proxy }, handler.Asked);
    }
}
