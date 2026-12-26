#if ATEM
using BMDSwitcherAPI;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;

// Use the type library supplied with the operator's Blackmagic SDK.
public sealed class AtemAdapter(Endpoint endpoint):Adapter("atem",Switch)
{
    sealed record Job(Command Cmd,CancellationToken Token,TaskCompletionSource Result);
    BlockingCollection<Job>? queue;
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class Events:IBMDSwitcherMixEffectBlockCallback,IBMDSwitcherCallback{
        public volatile bool Disconnected;
        public volatile bool Dirty=true;
        public void Notify(_BMDSwitcherMixEffectBlockEventType kind)=>Dirty=true;
        public void Notify(_BMDSwitcherEventType kind,_BMDSwitcherVideoMode mode){
            if(kind==_BMDSwitcherEventType.bmdSwitcherEventTypeDisconnected)Disconnected=true;
        }
    }
    static T Iterator<T>(IBMDSwitcher sw){
        var guid=typeof(T).GUID;
        sw.CreateIterator(ref guid,out var ptr);
        if(ptr==IntPtr.Zero)throw new InvalidOperationException("ATEM iterator unavailable");
        try{return (T)Marshal.GetObjectForIUnknown(ptr);}finally{Marshal.Release(ptr);}
    }
    protected override Task Connect(CancellationToken token){
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try{Loop(token);done.TrySetResult();}catch(Exception ex){done.TrySetException(ex);}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return done.Task;
    }
    void Loop(CancellationToken ct){
        var discovery=new CBMDSwitcherDiscovery();
        discovery.ConnectTo(endpoint.Host,out var sw,out var reason);
        if(sw==null)throw new IOException(reason.ToString());
        var mix=Iterator<IBMDSwitcherMixEffectBlockIterator>(sw);
        mix.Next(out var bus);
        var inputs=Iterator<IBMDSwitcherInputIterator>(sw);
        List<Source> available=[];
        while(true){
            inputs.Next(out var input);if(input==null)break;
            input.GetInputId(out var id);input.GetLongName(out var name);
            input.GetPortType(out var type);
            if(type==_BMDSwitcherPortType.bmdSwitcherPortTypeExternal)available.Add(new(id.ToString(),name));
            Marshal.ReleaseComObject(input);
        }
        var events=new Events();
        using var jobs=new BlockingCollection<Job>();
        queue=jobs;
        sw.AddCallback(events);bus.AddCallback(events);
        try{
            var sources=available.ToArray();long refresh=0;
            while(!events.Disconnected&&!ct.IsCancellationRequested){
                if(events.Dirty||Environment.TickCount64>refresh){
                    events.Dirty=false;refresh=Environment.TickCount64+1000;
                    bus.GetProgramInput(out var program);bus.GetPreviewInput(out var preview);
                    Change(s=>s with{Status="Connected",Inputs=sources,Program=program.ToString(),Preview=preview.ToString()});
                }
                if(!jobs.TryTake(out var job,10,ct))continue;
                try{
                    job.Token.ThrowIfCancellationRequested();
                    var c=job.Cmd;
                    if(c.Action=="cut")bus.PerformCut();
                    else if(c.Action=="auto")bus.PerformAutoTransition();
                    else if(c.Bus=="preview")bus.SetPreviewInput(long.Parse(c.Value!));
                    else bus.SetProgramInput(long.Parse(c.Value!));
                    events.Dirty=true;
                    job.Result.TrySetResult();
                }catch(Exception e){job.Result.TrySetException(e);}
            }
        }finally{
            queue=null;
            try{bus.RemoveCallback(events);sw.RemoveCallback(events);}catch(COMException){}
            foreach(var instance in new object[]{bus,inputs,mix,sw,discovery})Marshal.ReleaseComObject(instance);
        }
    }
    protected override Task Send(Command c,CancellationToken ct){
        var job=new Job(c,ct,new(TaskCreationOptions.RunContinuationsAsynchronously));
        (queue??throw new IOException()).Add(job,ct);
        return job.Result.Task.WaitAsync(ct);
    }
}
#endif
