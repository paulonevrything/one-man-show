using Xunit;
public class Devices
{
    [Fact]
    public async Task SwitchAndPreviewAreIndependent()
    {
        var d = new Simulator("atem");
        using var cts = new CancellationTokenSource();
        _ = d.Run(cts.Token);
        await d.Execute(new("first", "atem", "inputs", "4", "preview"), cts.Token);
        Assert.Equal("1", d.State.Program);
        Assert.Equal("4", d.State.Preview);
        await d.Execute(new("second", "atem", "cut"), cts.Token);
        Assert.Equal("4", d.State.Program);
        Assert.Equal("1", d.State.Preview);
        await Assert.ThrowsAsync<ArgumentException>(() => d.Execute(new("third", "atem", "inputs", "999"), cts.Token));
        await cts.CancelAsync();
    }
    [Fact]
    public async Task NavigationAndStopsAreBounded()
    {
        var d = new Simulator("easy");
        using var cts = new CancellationTokenSource();
        _ = d.Run(cts.Token);
        for (int i = 0; i < 15; i++) await d.Execute(new(i.ToString(), "easy", "next"), cts.Token);
        Assert.Equal(6, d.State.Slide);
        await d.Execute(new("16", "easy", "nextItem"), cts.Token);
        Assert.Equal(1, d.State.Slide);
        Assert.Equal("Welcome", d.State.Title);
        await Assert.ThrowsAsync<InvalidOperationException>(() => d.Execute(new("17", "easy", "record", "stop"), cts.Token));
        await cts.CancelAsync();
    }
    [Fact]
    public void VmixUsesStableKeys()
    {
        var s = VmixAdapter.Parse("""<vmix><inputs><input number="2" key="b" title="Cam"/><input number="1" key="a">Lyrics</input></inputs><active>1</active><preview>2</preview><recording>True</recording></vmix>""", new("vmix", "Offline", Adapter.Vmix));
        Assert.True(s.Recording);
        Assert.Null(s.Streaming);
        Assert.Equal("a", s.Program); Assert.Equal("b", s.Preview);
    }
    [Fact]
    public void ProfilesPersist()
    {
        var path = Path.GetTempFileName();
        new Store(path).Put("profile:a", "{}");
        Assert.Single(new Store(path).List("profile:"));
    }
}
