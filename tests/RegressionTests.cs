using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class RegressionTests {
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Require(bool ok,string reason){if(!ok)throw new Exception(reason);}
    static void Meeting(string dir){
        var levels=new Levels(Path.Combine(dir,"sample.txt")){Automatic=false};
        using(var form=new MixerWindow(levels,false,false)){
            var t=form.GetType();
            Action<Probe> display=p=>t.GetMethod("Display",Private).Invoke(form,new object[]{p});
            Func<string> active=()=>(string)t.GetField("active",Private).GetValue(form);
            var rows=(System.Collections.IDictionary)t.GetField("rows",Private).GetValue(form);
            var call=new Probe{Valid=true,MainCall=new IntPtr(1),Name="John"};
            call.People.UnionWith(new[]{"Smith, John","John"});
            display(call);
            Require(rows.Count==2 && rows.Contains("Smith, John"),"Comma name disappeared");
            display(new Probe{Valid=true,Source="Compact view"});
            display(new Probe{State="Scan failed"});
            Require(active()=="John","Lost speaker in same call");
            display(new Probe{Valid=true,MainCall=new IntPtr(2)});
            Require(active()=="" && rows.Count==0,"Carried state to new window");
            display(call);
            display(new Probe{ConfirmedEnd=true});
            display(new Probe{Valid=true,MainCall=new IntPtr(1)});
            Require(active()=="" && rows.Count==0,"Reused HWND retained old call");
        }
    }
    class Fake : ILevel {
        public float Volume=0.8f;
        public bool ReadError,WriteError;
        public void Get(out float v){if(ReadError)throw new COMException();v=Volume;}
        public void Set(float v,ref Guid id){if(WriteError)throw new COMException();Volume=v;}
    }
    static void Headset(){
        var mixer=new Mixer();
        var good=new Fake();var headset=new Fake{ReadError=true};
        var audio=new List<Audio>{new Audio{Id="speakers",Volume=good},new Audio{Id="headset",Volume=headset}};
        mixer.Discover(audio);
        Require(mixer.Apply(50) && mixer.Count==1 && good.Volume==0.4f,"Device discovery");
        headset.ReadError=false;mixer.Discover(audio);mixer.Apply(50);
        headset.WriteError=true;
        Require(mixer.Apply(25) && mixer.Count==1 && good.Volume==0.2f,"Write failure isolation");
        headset.WriteError=false;mixer.Discover(audio);mixer.Apply(25);
        Require(headset.Volume==0.2f,"Reconnection changed baseline");
        headset.ReadError=true;
        Require(mixer.Apply(50) && good.Volume==0.4f,"Read failure isolation");
        mixer.Discover(new List<Audio>{audio[0]});
        Require(mixer.Count==1 && mixer.Release() && good.Volume==0.8f,"Restore after unplug");
    }
    static void Migration(string dir){
        var old=Directory.CreateDirectory(Path.Combine(dir,"legacy")).FullName;
        var dest=Directory.CreateDirectory(Path.Combine(dir,"current")).FullName;
        File.WriteAllText(Path.Combine(old,"levels.txt"),"default=15");
        File.WriteAllText(Path.Combine(old,"window.txt"),"1,2,900,800,0,0");
        File.WriteAllText(Path.Combine(dest,"levels.txt"),"default=70");
        File.WriteAllText(Path.Combine(dest,"window.txt.migrating"),"partial");
        Levels.Migrate(old,dest);
        Require(new Levels(Path.Combine(dest,"levels.txt")).Default==70,"Overwrote current levels");
        Require(File.ReadAllText(Path.Combine(dest,"window.txt"))=="1,2,900,800,0,0","Migration incomplete");
        File.Delete(Path.Combine(dest,"window.txt"));Levels.Migrate(old,dest);
        Require(!File.Exists(Path.Combine(dest,"window.txt")),"Repeated completed migration");
    }
    static void Shortcut(string dir){
        string path=Path.Combine(dir,"test.lnk");
        Require(MixerWindow.StartupShortcut(path,true),"Shortcut creation");
        Require(!MixerWindow.StartupShortcut(path,false) && !File.Exists(path),"Shortcut cleanup");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        dynamic link=shell.CreateShortcut(path);
        link.TargetPath=Application.ExecutablePath;link.Arguments="--unrelated";link.Save();
        try{MixerWindow.StartupShortcut(path,false);}catch(InvalidOperationException){}
        Require(File.Exists(path),"Unrelated shortcut deleted");
        Marshal.FinalReleaseComObject(link);Marshal.FinalReleaseComObject(shell);
    }
    public static void Run(){
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Earritating-"+Guid.NewGuid())).FullName;
        try{Meeting(dir);Headset();Migration(dir);Shortcut(dir);}
        finally{Directory.Delete(dir,true);}
        Console.WriteLine("Passed: meeting boundaries, comma names, headset failures, migration and shortcut ownership.");
    }
}
