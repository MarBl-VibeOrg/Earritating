using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using A = System.Windows.Automation.AutomationElement;
using C = System.Windows.Automation.ControlType;

class Probe {
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    static readonly Regex Speaking = new Regex(@"^([^\r\n]{1,150}?) is speaking[.]?$",RegexOptions.IgnoreCase);
    public string State="Waiting for Teams", Name="", Source="";
    public bool Valid;
    static Condition Kind(C kind) { return new PropertyCondition(A.ControlTypeProperty,kind); }
    public static Probe Read() {
        var result=new Probe();
        var ids=new HashSet<int>();
        foreach(var p in Process.GetProcessesByName("ms-teams")) using(p) ids.Add(p.Id);
        if(ids.Count==0)return result;
        int calls=0, minimized=0, errors=0;
        var candidates=new HashSet<string>();
        var cache=new CacheRequest();
        cache.Add(A.NameProperty); cache.Add(A.AutomationIdProperty); cache.Add(A.ControlTypeProperty);
        var condition=new OrCondition(Kind(C.Group),Kind(C.Button));
        foreach(A window in A.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition)){
            try {
                if(!ids.Contains(window.Current.ProcessId))continue;
                var hwnd=new IntPtr(window.Current.NativeWindowHandle);
                bool mic=false, compact=false;
                var local=new List<string>();
                using(cache.Activate()){
                    foreach(A node in window.FindAll(TreeScope.Descendants,condition)){
                        var c=node.Cached;
                        if(c.ControlType==C.Button){
                            if(c.AutomationId.IndexOf("microphone",StringComparison.OrdinalIgnoreCase)>=0)mic=true;
                            if(c.Name=="Show more people")compact=true;
                        } else {
                            var m=Speaking.Match(c.Name);
                            if(m.Success)local.Add(m.Groups[1].Value.Trim());
                        }
                    }
                }
                if(!mic)continue;
                calls++;
                bool mini=IsIconic(hwnd);
                if(mini)minimized++;
                if(local.Count>0)result.Source=compact?"Compact view":mini?"Minimized window":"Open window";
                foreach(var name in local)candidates.Add(name);
            } catch(ElementNotAvailableException){errors++;}
              catch(COMException){errors++;}
              catch(InvalidOperationException){errors++;}
        }
        result.Valid=calls>0 && errors==0;
        result.State=errors>0?"Window changed, retrying":calls==0?"Waiting for meeting":
          minimized>0?"Meeting minimized":"Meeting open";
        if(result.Valid && candidates.Count==1)result.Name=candidates.First();
        if(candidates.Count>1)result.State+=" / conflicting labels";
        return result;
    }
}
class MonitorForm : Form {
    Label state, speaker, stats;
    ListBox events=new ListBox();
    string previous=null,lastSpeaker="";
    int samples,hits,changes;
    Stopwatch since=Stopwatch.StartNew(),fresh=Stopwatch.StartNew();
    Label Line(int y,int height,float size,Color color,bool bold){
        var l=new Label{Left=20,Top=y,Width=454,Height=height,AutoEllipsis=true,UseMnemonic=false,
          ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
        Controls.Add(l);return l;
    }
    public MonitorForm(){
        Text="Teams speaker probe";
        AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(496,400); FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        BackColor=Color.FromArgb(246,248,252);
        var ink=Color.FromArgb(26,37,63); var teal=Color.FromArgb(0,103,99);
        state=Line(18,25,10,teal,true);
        speaker=Line(47,44,19,ink,true);speaker.Text="Looking for a meeting...";
        stats=Line(97,44,10,ink,false);
        Line(147,25,10,teal,true).Text="Recent label changes";
        events.SetBounds(20,173,454,132);events.Font=new Font("Segoe UI",10);
        events.BorderStyle=BorderStyle.FixedSingle;events.HorizontalScrollbar=true;Controls.Add(events);
        var pin=new CheckBox{Text="Keep on top",Left=20,Top=312,Width=145,Font=new Font("Segoe UI",10)};
        pin.CheckedChanged+=delegate{TopMost=pin.Checked;};Controls.Add(pin);
        var reset=new Button{Text="Reset sample",Left=344,Top=309,Width=130,Height=30};
        reset.Click+=delegate{hits=changes=samples=0;lastSpeaker="";previous=null;events.Items.Clear();};
        Controls.Add(reset);
        Line(349,48,9,ink,false).Text="Minimize the meeting and leave the compact view open.\nTeams may keep the last speaker's name during silence.";
        var timer=new System.Windows.Forms.Timer{Interval=500};
        timer.Tick+=delegate{if(fresh.ElapsedMilliseconds>2500){
            speaker.Text="No fresh sample"; state.Text="Waiting for accessibility data";stats.Text="";
        }};
        Shown+=delegate{
            timer.Start();
            var worker=new Thread(new ThreadStart(delegate{
                while(true){
                    Probe p;
                    try{p=Probe.Read();}catch(Exception e){p=new Probe{State=e.GetType().Name};}
                    try{Invoke(new Action<Probe>(ShowSample),p);}catch(InvalidOperationException){return;}
                    Thread.Sleep(300);
                }
            }));
            worker.IsBackground=true;worker.Start();
        };
    }
    void ShowSample(Probe p){
        fresh.Restart();
        state.Text=p.State+(p.Source==""?"":"   /   "+p.Source);
        string label=p.Name==""?"No speaker label":p.Name;
        speaker.Text=label;
        if(p.Valid)samples++;
        if(p.Name!=""){
            hits++;
            if(lastSpeaker!="" && lastSpeaker!=p.Name)changes++;
            lastSpeaker=p.Name;
        }
        if(!p.Valid)lastSpeaker="";
        string key=p.State+"|"+p.Name;
        if(key!=previous){
            events.Items.Insert(0,DateTime.Now.ToString("HH:mm:ss.fff")+"    "+(p.Valid?label:p.State));
            if(events.Items.Count>80)events.Items.RemoveAt(80);
            previous=key;since.Restart();
        }
        stats.Text=String.Format("Label present in {0} of {1} meeting samples   /   {2} switches\nCurrent state unchanged for {3:0.0} s",hits,samples,changes,since.Elapsed.TotalSeconds);
    }
    [STAThread] static void Main(string[] args){
        if(args.Length>0 && args[0]=="--check"){
            var labels=new List<string>();
            for(int i=0;i<24;i++){
                var sw=Stopwatch.StartNew();
                var p=Probe.Read();
                if(!labels.Contains(p.Name))labels.Add(p.Name);
                Console.WriteLine("{0} {1} label={2} scan={3}ms",p.State,p.Source,p.Name==""?"none":labels.IndexOf(p.Name).ToString(),sw.ElapsedMilliseconds);
                Thread.Sleep(300);
            }
            return;
        }
        Application.EnableVisualStyles(); Application.Run(new MonitorForm());
    }
}
