using Xunit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using System.Net.WebSockets;
using System.Text;

public class AppAddressTests
{
    [Fact]
    public async Task FreeShowSendsCommandsToConfiguredComputer()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var ct = timeout.Token;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.5:0");
        await using var server = builder.Build();
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.UseWebSockets();
        server.Map("/socket.io/", async context =>
        {
            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            Task Send(string message) => ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(message)),
                WebSocketMessageType.Text, true, ct);
            await Send("0{}");
            if (await Wire.Read(ws, ct) != "40") return;
            await Send("40");
            while (!ct.IsCancellationRequested)
            {
                var packet = await Wire.Read(ws, ct);
                if (packet.Contains("next_slide")) { received.TrySetResult(packet); return; }
            }
        });
        await server.StartAsync(ct);
        var uri = new Uri(server.Urls.Single());
        var adapter = new FreeAdapter(new Endpoint(uri.Host, uri.Port));
        var run = adapter.Run(ct);
        try
        {
            while (adapter.State.Status != "Connected") await Task.Delay(20, ct);
            await adapter.Execute(new Command("1", "free", "next"), ct);
            Assert.Contains("next_slide", await received.Task.WaitAsync(ct));
        }
        finally
        {
            await timeout.CancelAsync();
            try { await run; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public void MixedHostsKeepSeparatePortsAndCaptureScope()
    {
        var apps = Endpoint.Parse("""
            {"vmix":{"host":" vision-pc ","port":8100},"easy":{"host":"localhost"},
             "free":{"host":"192.0.2.11"},"atem":{"host":"192.0.2.12"}}
            """);
        Assert.Equal(new Endpoint("vision-pc", 8100), apps["vmix"]);
        Assert.True(apps["easy"].IsLocal());
        Assert.False(apps["free"].IsLocal());
        Assert.Equal(0, apps["easy"].Port);
        Assert.Equal(5505, Endpoint.DefaultPort("free"));
        Assert.Equal(8099, Endpoint.DefaultPort("vmix"));
        Assert.Equal(9910, Endpoint.DefaultPort("atem"));
        Assert.Empty(Endpoint.Parse("{}"));
        Assert.Equal(new Endpoint(), Endpoint.Parse("""{"easy":{}}""")["easy"]);
    }

    [Theory]
    [InlineData("""{"vmix":{"host":"http://studio:8099"}}""")]
    [InlineData("""{"easy":{"port":6000}}""")]
    [InlineData("""{"free":{"host":"slides","port":65536}}""")]
    [InlineData("""{"atem":{"host":"switcher"}}""")]
    [InlineData("""{"vmix":{"host":"192.168.300.1"}}""")]
    [InlineData("""{"free":{}}""")]
    public void RejectsInvalidDestinations(string json) =>
        Assert.Throws<FormatException>(() => Endpoint.Parse(json));
}
