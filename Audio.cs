using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Linq;

[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices {}
[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevices { void All(int flow,int mask,out ICollectionAudio list); }
[ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ICollectionAudio { void Count(out int count);void Item(int index,out IDevice item); }
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevice {void Activate(ref Guid id,int context,IntPtr args,out IManager manager);void SkipStore();void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);}
[ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IManager {void Skip1();void Skip2();void Sessions(out ISessions list);}
[ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISessions {void Count(out int n);void Item(int i,[MarshalAs(UnmanagedType.IUnknown)]out object item);}
[ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISession {
 void State(out int state);void GetName();void SetName();void GetIcon();void SetIcon();void GetGroup(out Guid group);void SetGroup();void Register();void Unregister();void Identifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
 void Instance([MarshalAs(UnmanagedType.LPWStr)]out string id);
 [PreserveSig]int ProcessId(out int pid);
}
[ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ILevel {void Set(float level,ref Guid context);void Get(out float level);}
class Audio {
 public string Id,SessionKey;
 public ILevel Volume;
 public static List<Audio> Find(bool includeInactive=false){
    var result=new List<Audio>();
    var ids=new HashSet<int>();
    foreach(var p in Process.GetProcessesByName("ms-teams"))using(p)ids.Add(p.Id);
    ICollectionAudio devices;
    ((IDevices)new Devices()).All(0,1,out devices);
    int count;devices.Count(out count);
    for(int i=0;i<count;i++){
      try{
        IDevice dev;devices.Item(i,out dev);
        Guid iid=typeof(IManager).GUID;
        IManager manager;dev.Activate(ref iid,23,IntPtr.Zero,out manager);
        ISessions sessions;manager.Sessions(out sessions);
        int n;sessions.Count(out n);
        for(int j=0;j<n;j++){
          try{
            object item;sessions.Item(j,out item);
            ISession s=(ISession)item;
            int pid,state;s.State(out state);
            if((state!=1 && !(includeInactive && state==0)) || s.ProcessId(out pid)!=0 || !ids.Contains(pid))continue;
            string key;s.Instance(out key);
            string stable=null;
            try{
                string endpoint,session;dev.GetId(out endpoint);s.Identifier(out session);
                if(!String.IsNullOrEmpty(endpoint) && !String.IsNullOrEmpty(session))
                    stable=endpoint+"|"+session;
            }catch(COMException){ /* Exact instance matching still works. */ }
            result.Add(new Audio{Id=key,SessionKey=stable,Volume=(ILevel)item});
          }catch(COMException){ /* A session can expire during enumeration. */ }
        }
      }catch(COMException){ /* Keep working endpoints when a headset disappears. */ }
    }
    return result;
 }
}

class Mixer {
    class Channel {
        public Audio Device;
        public float Base,Last;
        public bool Changed,Unavailable;
        public float Read(){float v;Device.Volume.Get(out v);return v;}
        public void Set(float value){
            Guid g=Guid.Empty;
            Device.Volume.Set(value,ref g);Last=value;Changed=Math.Abs(value-Base)>0.00001f;
        }
    }
    Dictionary<string,Channel> channels=new Dictionary<string,Channel>();
    class Pending {
        public string Id,SessionKey;
        public float Base,Last;
        public long Time;
    }
    readonly List<Pending> pending=new List<Pending>();
    readonly Func<long> now;
    public Mixer():this(Stopwatch.StartNew()){}
    Mixer(Stopwatch clock):this(()=>clock.ElapsedMilliseconds){}
    internal Mixer(Func<long> milliseconds){now=milliseconds;}
    void Expire(){
        long cutoff=now()-300000;
        pending.RemoveAll(p=>p.Time<=cutoff);
    }
    public bool NeedsRestore {get{Expire();return pending.Count!=0;}}
    void Remember(Channel c){
        if(!c.Changed)return;
        Remember(c.Device,c.Base,c.Last);
    }
    void Remember(Audio device,float baseline,float last){
        Expire();
        pending.RemoveAll(p=>p.Id==device.Id);
        if(pending.Count>=32)pending.RemoveAt(0);
        pending.Add(new Pending{Id=device.Id,SessionKey=device.SessionKey,Base=baseline,Last=last,Time=now()});
    }
    static bool Same(float a,float b){return Math.Abs(a-b)<0.0001f;}
    // Delay admitting ambiguous replacements. Otherwise Apply would scale
    // the already attenuated level again and hide the original baseline.
    bool Ambiguous(Audio d,List<Audio> devices,float level){
        if(String.IsNullOrEmpty(d.SessionKey))return false;
        bool parallel=devices.Count(a=>a.SessionKey==d.SessionKey)>1;
        return pending.Any(p=>p.SessionKey==d.SessionKey && !devices.Any(a=>a.Id==p.Id)
            && (parallel || Same(p.Last,level)));
    }
    Pending Match(Audio d,List<Audio> devices,float level){
        var exact=pending.Find(p=>p.Id==d.Id);
        if(exact!=null || String.IsNullOrEmpty(d.SessionKey))return exact;
        if(devices.Count(a=>a.SessionKey==d.SessionKey)!=1)return null;
        var matches=pending.Where(p=>p.SessionKey==d.SessionKey && Same(p.Last,level)).ToArray();
        if(matches.Length!=1 || devices.Any(a=>a.Id==matches[0].Id))return null;
        return matches[0];
    }
    public void RestoreReturning(IEnumerable<Audio> devices){
        Expire();
        var list=devices.ToList();
        foreach(var d in list){
            if(!pending.Any(p=>p.Id==d.Id || (d.SessionKey!=null && p.SessionKey==d.SessionKey)))continue;
            try{
                float current;d.Volume.Get(out current);
                var levels=Match(d,list,current);
                if(levels==null)continue;
                if(Same(current,levels.Last)){
                    var context=Guid.Empty;
                    d.Volume.Set(levels.Base,ref context);
                }
                pending.Remove(levels);
            }catch(COMException){ /* Retry when the endpoint is available. */ }
        }
    }
    public int Count {get{return channels.Values.Count(c=>!c.Unavailable);}}
    public bool WaitingForIdentity {get;private set;}
    public void Discover(List<Audio> list){
        Expire();
        WaitingForIdentity=false;
        // Evaluate all retiring handles against the same snapshot. Two
        // different baselines can both have been adjusted to zero.
        var waiting=new HashSet<string>(pending.Select(p=>p.SessionKey));
        foreach(var key in channels.Keys.Except(list.Select(x=>x.Id)).ToArray()){
            var gone=channels[key];
            try{
                // Windows can copy the adjusted level to a replacement while
                // the retired handle is still writable.
                bool replaced=gone.Changed && !String.IsNullOrEmpty(gone.Device.SessionKey) &&
                    !waiting.Contains(gone.Device.SessionKey) &&
                    list.Any(d=>d.SessionKey==gone.Device.SessionKey && !channels.ContainsKey(d.Id));
                float last=gone.Last;
                if(Restore(gone) && replaced)Remember(gone.Device,gone.Base,last);
            }catch(COMException){Remember(gone);}
            channels.Remove(key);
        }
        foreach(var d in list){
            Channel c;
            if(channels.TryGetValue(d.Id,out c)){
                // Retain the original level if the same session becomes accessible again.
                c.Device=d;c.Unavailable=false;
                continue;
            }
            c=new Channel{Device=d};
            try{
                c.Last=c.Base=c.Read();
                var levels=Match(d,list,c.Last);
                if(levels!=null){
                    // Respect external changes made while the endpoint was absent.
                    if(Same(c.Last,levels.Last)){
                        c.Base=levels.Base;c.Changed=true;
                    }
                    pending.Remove(levels);
                }else if(Ambiguous(d,list,c.Last)){
                    WaitingForIdentity=true;
                    continue;
                }
                channels.Add(d.Id,c);
            }
            catch(COMException){ /* Retry on the next scan. */ }
        }
    }
    static bool Restore(Channel c){
        bool restore=c.Changed && Same(c.Read(),c.Last);
        if(restore)c.Set(c.Base);
        c.Changed=false;
        return restore;
    }
    public bool Release(){
        bool ok=true;
        foreach(var c in channels.Values)try{Restore(c);}catch(COMException){Remember(c);ok=false;}
        WaitingForIdentity=false;channels.Clear();return ok;
    }
    public bool FullVolumeOnExit(Func<List<Audio>> find){
        bool ok=true;
        var sessions=channels.ToDictionary(pair=>pair.Key,pair=>pair.Value.Device);
        try{
            foreach(var session in find())sessions[session.Id]=session;
        }catch(Exception){ok=false;}
        channels.Clear();
        foreach(var audio in sessions.Values){
            try{
                Guid context=Guid.Empty;
                audio.Volume.Set(1f,ref context);
                float actual;audio.Volume.Get(out actual);
                if(Math.Abs(actual-1f)>0.0001f)ok=false;
            }catch(Exception){ok=false;}
        }
        return ok;
    }
    public bool Apply(float percent){
        foreach(var c in channels.Values){
            if(c.Unavailable)continue;
            float v;
            try{v=c.Read();}catch(COMException){c.Unavailable=true;continue;}
            if(Math.Abs(v-c.Last)>0.0001f){
                if(c.Changed)return false;
                c.Base=c.Last=v;
            }
        }
        foreach(var c in channels.Values){
            if(c.Unavailable)continue;
            float target=c.Base*(percent/100f);
            try{if(Math.Abs(target-c.Last)>0.00001f)c.Set(target);}
            catch(COMException){c.Unavailable=true;}
        }
        return true;
    }
}
