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
    public void VmixRoutesOnlyAvailableOverlaysAndKnownInputs()
    {
        var state = VmixAdapter.Parse("""
            <vmix><inputs><input number="1" key="a"/><input number="2" key="b"/></inputs>
            <overlays><overlay number="1"/><overlay number="2"/><overlay number="3"/>
            <overlay number="4" preview="True">1</overlay><overlay number="5">2</overlay>
            <overlay number="6"/></overlays></vmix>
            """,new("vmix","Offline",Adapter.Vmix));
        string Route(string action,string value) => VmixAdapter.OverlayFunction(state,new("1","vmix",action,value));
        Assert.Equal(5,state.Overlays!.Length);
        Assert.True(state.Overlays[3].Preview);
        Assert.Equal("b",state.Overlays[4].Input);
        for (int n=1;n<=5;n++)
        {
            Assert.Equal($"OverlayInput{n}In Input=a",Route("overlayIn",$"{n}:a"));
            Assert.Equal($"PreviewOverlayInput{n} Input=b",Route("overlayPreview",$"{n}:b"));
        }
        Assert.Equal("OverlayInput5Out",Route("overlayOut","5:b"));
        Assert.Throws<ArgumentException>(()=>Route("overlayOut","5:a"));
        Assert.Throws<ArgumentException>(()=>Route("overlayIn","6:a"));
        Assert.Throws<ArgumentException>(()=>Route("overlayIn","1:missing"));
    }

    [Fact]
    public void ProfilesPersist()
    {
        var path = Path.GetTempFileName();
        new Store(path).Put("profile:a", "{}");
        Assert.Single(new Store(path).List("profile:"));
    }
}
