using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

public class PreviewTests
{
    static JsonObject Status(long id) => new()
    {
        ["action"] = "status", ["liverev"] = "700000000000000001",
        ["slide_rowid"] = id, ["pres_rowid"] = 0, ["rectype"] = 1
    };
    static JsonObject Info(long id, string text) => new()
    {
        ["action"] = "slideInfo", ["slide_rowid"] = id, ["pres_rowid"] = 0,
        ["rectype"] = 1, ["title"] = "Section", ["content"] = text
    };

    [Fact]
    public async Task BinaryListAndAdjacentJsonPreserveSlideOrder()
    {
        var feed = new SlideFeed();
        var state = new DeviceState("easy", "Connected", []);
        var list = new byte[72];
        BinaryPrimitives.WriteInt64LittleEndian(list.AsSpan(4), 700000000000000001);
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(28), 2);
        BinaryPrimitives.WriteInt64LittleEndian(list.AsSpan(40), -10);
        BinaryPrimitives.WriteInt64LittleEndian(list.AsSpan(48), 1);
        BinaryPrimitives.WriteInt64LittleEndian(list.AsSpan(56), -20);
        BinaryPrimitives.WriteInt64LittleEndian(list.AsSpan(64), 1);
        using var stream = new MemoryStream([
            .. Encoding.UTF8.GetBytes("{\"action\":\"LiveData\",\"size\":72}\r\n"),
            .. list, .. Encoding.UTF8.GetBytes(Info(-10, "Current").ToJsonString() + "\r\n")
        ]);
        feed.Update(Status(-10), []);
        var (header, payload) = await SlideFeed.Read(stream, default);
        var requests = feed.Update(header, payload);
        Assert.Equal("-20", Assert.Single(requests)["slide_rowid"]!.ToString());
        var (info, body) = await SlideFeed.Read(stream, default);
        feed.Update(info, body);
        feed.Update(Info(-20, "Following"), []);
        var first = feed.Apply(state);
        Assert.Equal(1, first.Slide);
        Assert.Equal(2, first.Total);
        Assert.Equal("Current", first.Text);
        Assert.Equal("Following", first.NextText);
        feed.Update(Status(-20), []);
        feed.Update(Info(-20, "Last"), []);
        feed.Update(Info(-10, "Late reply"), []);
        var last = feed.Apply(state);
        Assert.Equal(2, last.Slide);
        Assert.Equal("Last", last.Text);
        Assert.Null(last.NextText);
        Assert.Empty(feed.Update(Status(-20), []));
    }

    [Fact]
    public async Task InvalidBinaryLengthRejectedBeforeAllocation()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"size\":999999999}\r\n"));
        await Assert.ThrowsAsync<IOException>(() => SlideFeed.Read(stream, default));
    }
}
