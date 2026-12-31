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
    public void ScheduleTracksRevisionsAndKeepsLiveTitleSeparate()
    {
        var feed = new SlideFeed();
        var state = new DeviceState("easy","Connected",[]);
        var status = Status(-10);
        status["schedulerev"] = "42";
        Assert.Contains(feed.Update(status, []), r => r["action"]?.ToString() == "GetScheduleData");
        Assert.Empty(feed.Update(status, []));
        var header = new JsonObject { ["action"] = "ScheduleData" };
        byte[] list = new byte[12 + 28 + 32 + 28];
        list[0] = 2; list[4] = 42; list[12] = 7; list[28] = 2; list[72] = 9;
        Assert.Empty(feed.Update(header, list[..^1]));
        Assert.Null(feed.Apply(state).Schedule);
        var requests = feed.Update(header, list);
        Assert.Equal(2, requests.Count);
        Assert.Equal("9", requests[1]["pres_rowid"]!.ToString());
        feed.Update(Info(0, ""), []);
        var before = feed.Apply(state);
        var reply = new JsonObject { ["action"]="slideInfo", ["rectype"]=0,
            ["pres_rowid"]="9", ["slide_rowid"]="0", ["title"]="Welcome" };
        feed.Update(reply, []);
        var after = feed.Apply(state);
        Assert.Null(before.Schedule![1].Title);
        Assert.Equal("Section", after.Title);
        Assert.Equal(2, after.Schedule![0].Slides);
        Assert.Equal("Welcome", after.Schedule[1].Title);
        status["schedulerev"] = "43";
        feed.Update(status, []);
        Assert.Empty(feed.Update(header, list));
        Assert.Null(feed.Apply(state).Schedule);
        list[0] = 0; list[4] = 43;
        feed.Update(header, list[..12]);
        Assert.Empty(feed.Apply(state).Schedule!);
    }

    [Fact]
    public void ScheduleSlideRequiresMatchingItemRevisionAndLoadedContent()
    {
        var feed = new SlideFeed();
        var status = Status(-10);
        status["schedulerev"] = "42";
        status["permissions"] = 1;
        feed.Update(status, []);
        var data = new byte[72];
        data[0]=1; data[4]=42; data[12]=7; data[28]=2;
        data[40]=10; data[48]=1; data[56]=11; data[64]=3;
        feed.Update(new JsonObject { ["action"]="ScheduleData" }, data);
        var requests = feed.Browse("7");
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r => Assert.Equal("getSlideInfo", r["action"]!.ToString()));
        Assert.Throws<ArgumentException>(() => feed.Activate("42:7:11"));
        var reply = requests[1];
        reply["action"]="slideInfo"; reply["content"]="Second";
        feed.Update(reply, []);
        var view = feed.Apply(new("easy","Connected",[])).Browsing!;
        Assert.Equal("Second",view.Slides[1].Text);
        var command = feed.Activate("42:7:11");
        Assert.Equal("status",command["action"]!.ToString());
        Assert.Equal("11",command["slide_rowid"]!.ToString());
        Assert.Equal("7",command["pres_rowid"]!.ToString());
        Assert.Equal("700000000000000001",command["liverev"]!.ToString());
        Assert.Throws<ArgumentException>(() => feed.Activate("42:9:11"));
        status["schedulerev"]="43";
        feed.Update(status, []);
        Assert.Throws<ArgumentException>(() => feed.Activate("42:7:11"));
    }

    [Fact]
    public void AdjacentItemRecognizesLiveCopyAndRespectsScheduleBounds()
    {
        var feed = new SlideFeed();
        var status = Status(-10);
        status["schedulerev"]="42";
        status["black"]=true;
        feed.Update(status, []);
        byte[] list = new byte[100];
        list[0]=2; list[4]=42; list[12]=1; list[28]=1; list[40]=2; list[48]=1;
        list[56]=3; list[72]=1; list[84]=7; list[92]=1;
        feed.Update(new JsonObject { ["action"]="ScheduleData" },list);
        feed.Update(Info(0,""),[]);
        JsonObject Title(int id,string title) => new() { ["action"]="slideInfo", ["rectype"]=0,
            ["pres_rowid"]=id, ["slide_rowid"]=0, ["title"]=title };
        feed.Update(Title(1,"Section"),[]);
        feed.Update(Title(3,"Section"),[]);
        Assert.Throws<ScheduleNavigationException>(()=>feed.Adjacent(true));
        feed.Update(Title(3,"Another"),[]);
        var request = feed.Adjacent(true);
        Assert.Equal("3",request["pres_rowid"]!.ToString());
        Assert.Equal("7",request["slide_rowid"]!.ToString());
        Assert.True(request["black"]!.GetValue<bool>());
        Assert.Throws<ScheduleNavigationException>(()=>feed.Adjacent(false));
        feed.Update(request,[]);
        Assert.Throws<ScheduleNavigationException>(()=>feed.Adjacent(true));
    }

    [Fact]
    public async Task InvalidBinaryLengthRejectedBeforeAllocation()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"size\":999999999}\r\n"));
        await Assert.ThrowsAsync<IOException>(() => SlideFeed.Read(stream, default));
    }
}
