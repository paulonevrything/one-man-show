using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

public class AtemMiniTests
{
    [Theory]
    [InlineData("192.168.1.13", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("169.254.1.2", true)]
    [InlineData("172.32.1.1", false)]
    [InlineData("10.1", false)]
    [InlineData("127.0.0.1", false)]
    public void AddressValidation(string address, bool valid) =>
        Assert.Equal(valid, AtemMiniAdapter.LocalAddress(address));

    [Fact]
    public async Task FourInputsAndTransitionsUseSwitcherFeedback()
    {
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var mini = new AtemMiniAdapter(new("127.0.0.1", ((IPEndPoint)server.Client.LocalEndPoint!).Port));
        var run = mini.Run(ct);
        var hello = await server.ReceiveAsync(ct);
        Assert.Equal(20, hello.Buffer.Length);
        async Task Exchange(string packet, int ack)
        {
            await server.SendAsync(Convert.FromHexString(packet), hello.RemoteEndPoint, ct);
            var reply = (await server.ReceiveAsync(ct)).Buffer;
            Assert.Equal(0x80, reply[0]);
            Assert.Equal(ack, reply[5]);
        }
        await Exchange("101453AB00000000000000000200000000000000", 0);
        await Exchange("082480010000000000000001000C00005072674900000001000C00005072764900000002", 1);
        Assert.NotEqual("Connected", mini.State.Status);
        await Exchange("08148001000000000000000200080000496E436D", 2);
        while (mini.State.Status != "Connected") await Task.Delay(5, ct);
        Assert.Equal(4, mini.State.Inputs!.Length);
        await Assert.ThrowsAsync<ArgumentException>(() => mini.Execute(new("x","atem","inputs","5"),ct));
        int seq = 0;
        async Task Check(string action, string operation, int input = 0, string bus = "program")
        {
            var task = mini.Execute(new("test","atem",action,input.ToString(),bus),ct);
            var bytes = (await server.ReceiveAsync(ct)).Buffer;
            Assert.Equal(++seq, bytes[11]);
            Assert.Equal(operation, Encoding.ASCII.GetString(bytes,16,4));
            Assert.Equal(input, bytes[23]);
            await server.SendAsync(Convert.FromHexString($"800C800100{seq:X2}000000000000"), hello.RemoteEndPoint, ct);
            await task;
        }
        for (int i = 1; i <= 4; i++)
        {
            await Check("inputs","CPgI",i);
            await Check("inputs","CPvI",i,"preview");
        }
        await Check("cut","DCut");
        await Check("auto","DAut");
        Assert.Equal(("1","2"), (mini.State.Program,mini.State.Preview));
        // A physical switch arrives out of order. Only publish the complete state.
        await Exchange("081880010000000000000004000C00005072764900000003", 2);
        await Exchange("081880010000000000000003000C00005072674900000004", 4);
        while (mini.State.Program != "4") await Task.Delay(5, ct);
        Assert.Equal("3", mini.State.Preview);
        await timer.CancelAsync();
        await run;
        Assert.Null(mini.State.Program);
        Assert.Null(mini.State.Preview);
    }
}
