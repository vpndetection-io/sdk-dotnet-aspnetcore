using System.Net;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;

using VPNDetection.Middleware;

using Xunit;

namespace VPNDetection.AspNetCore.Tests;

/// <summary>
/// A proxy may write a visitor's address with its port, which is looked up without it and judged as
/// any other.
/// </summary>
public class ForwardedPortTests
{
    [Fact]
    public async Task AnAddressWrittenWithItsPortIsStillRefused()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .Configure(app =>
                {
                    app.UseVPNDetection(o =>
                    {
                        o.Client = client;
                        o.IpSelector = IpSelectors.Header("X-Client-IP");
                        o.BlockCondition = [new Condition { ["is_vpn"] = true }];
                    });
                    app.Run(context => context.Response.WriteAsync("served"));
                }))
            .StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Client-IP", "45.83.91.1:51234");

        var response = await host.GetTestClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(new[] { "45.83.91.1" }, handler.Asked);
    }
}
