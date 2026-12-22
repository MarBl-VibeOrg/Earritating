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

[assembly: System.Reflection.AssemblyTitle("Earritating")]
[assembly: System.Reflection.AssemblyProduct("Earritating")]
[assembly: System.Reflection.AssemblyVersion("1.0.5.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.5.0")]
class Probe {
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    static readonly Regex Speaking = new Regex(@"^([^\r\n]{1,150}?) is speaking[.]?$",RegexOptions.IgnoreCase);
    public string State="Waiting for Teams", Name="", Source="";
    public bool Valid,ConfirmedEnd,MissingControls,MultipleCalls;
    public IntPtr MainCall,CompactCall;
    public HashSet<string> People=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Roster=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal static readonly Regex Role=new Regex(@", (?:Organizer|Presenter|Guest|External|Attendee)$",RegexOptions.IgnoreCase);
    internal static string RosterName(string label){
        var m=Regex.Match(label,@"^(.{1,200}?), (?:Unmuted|Muted)\b",RegexOptions.IgnoreCase);
        return m.Success?Levels.Normalize(m.Groups[1].Value):"";
    }
    internal static string ResolveName(string raw,HashSet<string> known){
        // A role can also be a person's name. Prefer the longest corroborated
        // tile or speaker label. Without evidence never silently shorten a name.
        string candidate=raw;
        while(!known.Contains(candidate)){
            string shorter=Role.Replace(candidate,"");
            if(shorter==candidate)return raw;
            candidate=shorter;
        }
        return candidate;
    }
    internal void FinishScan(int main,int compact,int minimized,int errors){
        MultipleCalls=main>1 || compact>1 || (main==1 && compact==1 && minimized==0);
        if(MultipleCalls){
            Valid=false;Name=Source="";MainCall=IntPtr.Zero;
            People.Clear();Roster.Clear();State="Multiple calls";return;
        }
        Valid=main+compact>0 && errors==0;
        MissingControls=main+compact==0 && errors==0;
        State=errors>0?"Window changed, retrying":MissingControls?"Waiting for meeting":
              minimized>0?"Meeting minimized":"Meeting open";
    }
    static Condition Kind(C kind) { return new PropertyCondition(A.ControlTypeProperty,kind); }
    public static Probe Read() {
        Gallery.PhysicalCoordinates();var result=new Probe();
        var ids=new HashSet<int>();
        foreach(var p in Process.GetProcessesByName("ms-teams")) using(p) ids.Add(p.Id);
        if(ids.Count==0){result.ConfirmedEnd=true;return result;}
        int mainCount=0, compactCount=0, minimized=0, errors=0;
        var candidates=new HashSet<string>();var highlighted=new HashSet<string>();
        var cache=new CacheRequest();
        cache.Add(A.BoundingRectangleProperty);cache.Add(A.NameProperty); cache.Add(A.AutomationIdProperty); cache.Add(A.ControlTypeProperty);
        var condition=new OrCondition(Kind(C.Group),Kind(C.Button),Kind(C.MenuItem),Kind(C.TreeItem));
        foreach(A window in A.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition)){
            try {
                if(!ids.Contains(window.Current.ProcessId))continue;
                var hwnd=new IntPtr(window.Current.NativeWindowHandle);
                bool mic=false, compact=false;var tiles=new List<Tuple<string,System.Windows.Rect>>();
                var local=new List<string>(); var roster=new List<string>();
                using(cache.Activate()){
                    foreach(A node in window.FindAll(TreeScope.Descendants,condition)){
                        var c=node.Cached;
                        if(c.ControlType==C.Button){
                            if(c.AutomationId.IndexOf("microphone",StringComparison.OrdinalIgnoreCase)>=0)mic=true;
                            if(c.Name=="Show more people")compact=true;
                        } else if(c.ControlType==C.TreeItem){
                            var person=RosterName(c.Name);
                            if(person.Length>0)roster.Add(person);
                        } else if(c.ControlType==C.MenuItem){
                            var m=Regex.Match(c.Name,@"^(.{1,150}?), (?:video is |Has |muted\b|unmuted\b)",RegexOptions.IgnoreCase);
                            if(m.Success && !Regex.IsMatch(m.Groups[1].Value,@"^[^,]+ video, ",RegexOptions.IgnoreCase)){
                                string person=Levels.Normalize(m.Groups[1].Value);
                                tiles.Add(Tuple.Create(person,c.BoundingRectangle));
                            }
                        } else {
                            var m=Speaking.Match(c.Name);
                            if(m.Success)local.Add(Levels.Normalize(m.Groups[1].Value));
                        }
                    }
                }
                if(!mic)continue;
                if(compact){compactCount++;result.CompactCall=hwnd;}
                else{mainCount++;result.MainCall=hwnd;}
                result.People.UnionWith(tiles.Select(t=>t.Item1));
                result.Roster.UnionWith(roster);
                bool mini=IsIconic(hwnd);
                if(mini && !compact)minimized++;
                if(!mini && !compact && local.Count==0){
                    foreach(var tile in tiles)
                        if(Gallery.Highlighted(hwnd,tile.Item2))highlighted.Add(tile.Item1);
                }
                if(local.Count>0)result.Source=compact?"Compact view":mini?"Minimized window":"Open window";
                foreach(var name in local)candidates.Add(name);
            } catch(ElementNotAvailableException){errors++;}
              catch(COMException){errors++;}
              catch(InvalidOperationException){errors++;}
        }
        result.FinishScan(mainCount,compactCount,minimized,errors);
        if(!result.Valid){result.People.Clear();result.Roster.Clear();return result;}
        if(candidates.Count==0 && highlighted.Count>0){
            candidates=highlighted;result.Source="Gallery border";
        }
        if(result.Valid && candidates.Count==1)result.Name=candidates.First();
        if(candidates.Count>1){result.State="Multiple speakers";result.Source="";}
        return result;
    }
}

class SpeakerFade {
    public int Duration=350;
    public float Current=100;
    public int Target=100;
    float start;
    public void Begin(int target){
        start=Current;
        Target=target;
    }
    public float Step(double milliseconds){
        double t=Math.Max(0,Math.Min(1,milliseconds/Duration));
        Current=t>=1?Target:(float)(start+(Target-start)*t*t*(3-2*t));
        return Current;
    }
    public void Reset(int target){Current=start=Target=target;}
}
class MixerWindow : Form {
    static Color Ink=Color.FromArgb(28,32,62), Accent=Color.FromArgb(87,69,204), Pale=Color.FromArgb(235,232,255);
    internal class Slider : Control {
        int value;
        public int Maximum=100,Increment=1;
        public event EventHandler ValueChanged;
        public int Value {
            get{return value;}
            set{
                int next=Math.Max(0,Math.Min(Maximum,value));
                if(next==this.value)return;
                this.value=next;Invalidate();
                if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);
            }
        }
        public Slider(){
            DoubleBuffered=true;ResizeRedraw=true;TabStop=true;Cursor=Cursors.Hand;
            AccessibleRole=AccessibleRole.Slider;
        }
        protected override bool IsInputKey(Keys key){
            return key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            switch(e.KeyCode){
                case Keys.Home:Value=0;break;
                case Keys.End:Value=Maximum;break;
                case Keys.Left:case Keys.Down:Value-=Increment;break;
                case Keys.Right:case Keys.Up:Value+=Increment;break;
                default:base.OnKeyDown(e);return;
            }
            e.Handled=true;
        }
        void Pick(int x){Value=(int)Math.Round((x-11.0)*Maximum/Math.Max(1,Width-22)/Increment)*Increment;}
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){Focus();Capture=true;Pick(e.X);}}
        protected override void OnMouseMove(MouseEventArgs e){if(Capture && e.Button==MouseButtons.Left)Pick(e.X);}
        protected override void OnMouseUp(MouseEventArgs e){Capture=false;}
        protected override void OnGotFocus(EventArgs e){Invalidate();}
        protected override void OnLostFocus(EventArgs e){Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float x=11+(Width-22)*Value/(float)Maximum,y=Height/2f;
            using(var rail=new Pen(Color.FromArgb(207,211,233),5))
            using(var fill=new Pen(Accent,5))
            using(var dot=new SolidBrush(Accent)){
                rail.StartCap=rail.EndCap=fill.StartCap=fill.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLine(rail,11,y,Width-11,y);
                if(Value>0)g.DrawLine(fill,11,y,x,y);
                g.FillEllipse(dot,x-8,y-8,16,16);
                g.FillEllipse(Brushes.White,x-3,y-3,6,6);
                if(Focused && ShowFocusCues)g.DrawEllipse(Pens.MidnightBlue,x-10,y-10,20,20);
            }
        }
    }
    class Badge : Control {
        public Badge(string name){
            var parts=name.Split(new char[]{' '},StringSplitOptions.RemoveEmptyEntries);
            Text=String.Concat(parts.Take(1).Concat(parts.Skip(1).Reverse().Take(1)).Select(n=>System.Globalization.StringInfo.GetNextTextElement(n))).ToUpperInvariant();
            DoubleBuffered=true;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool live=Parent.BackColor==Pale;
            using(var b=new SolidBrush(live?Accent:Pale))g.FillEllipse(b,0,0,Width-1,Height-1);
            using(var f=Ui(9,true))
                TextRenderer.DrawText(g,Text,f,ClientRectangle,live?Color.White:Accent,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
    }
    static float scale=1;
    static int Px(int n){return (int)Math.Round(n*scale);}
    static Font Ui(float size,bool bold=false){
        return new Font("Segoe UI",size*scale*96/72,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    class StableCheck : CheckBox {
        public StableCheck(){
            Appearance=Appearance.Button;
            AutoSize=false;DoubleBuffered=true;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            CheckedChanged+=delegate{Invalidate();};
            GotFocus+=delegate{Invalidate();};
            LostFocus+=delegate{Invalidate();};
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool dark=ForeColor==Color.White;
            Color track=Checked?(dark?Color.FromArgb(121,230,205):Accent):
                (dark?Color.FromArgb(91,98,131):Color.FromArgb(112,120,148));
            float y=Height/2f;
            using(var pen=new Pen(track,Px(19))){
                pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLine(pen,Px(12),y,Px(28),y);
            }
            float d=Px(13);
            using(var dot=new SolidBrush(dark && Checked?Ink:Color.White))
                g.FillEllipse(dot,Px(Checked?28:12)-d/2,y-d/2,d,d);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(Px(45),0,Width-Px(45),Height),ForeColor,
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,ForeColor,BackColor);
        }
    }
    class FitLabel : Label {
        public bool Wrap,Fit;
        protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
        public FitLabel(){AutoSize=false;DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e){
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter;
            if(TextAlign==ContentAlignment.TopRight)flags|=TextFormatFlags.Right;
            flags|=Wrap?TextFormatFlags.WordBreak:TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
            if(Fit && TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width>Width){
                var wrapFlags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter;
                for(int size=14;size>=9;size--){
                    using(var small=Ui(size,true)){
                        var extent=TextRenderer.MeasureText(Text,small,new Size(Width,9999),wrapFlags);
                        if(extent.Height<=Height && extent.Width<=Width){
                            TextRenderer.DrawText(e.Graphics,Text,small,ClientRectangle,ForeColor,wrapFlags);return;
                        }
                    }
                }
            }
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,flags);
        }
    }
    NotifyIcon tray;
    Rectangle lastNormal;
    static readonly string placementFile=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Levels.FileName),"window.txt");
    void SaveWindow(){
        if(!Reachable(lastNormal))return;
        try{
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(placementFile));
            string data=String.Join(",",lastNormal.X,lastNormal.Y,lastNormal.Width,lastNormal.Height,wasMaximized?1:0,pin.Checked?1:0);
            string temp=placementFile+".new";
            System.IO.File.WriteAllText(temp,data);
            if(System.IO.File.Exists(placementFile))System.IO.File.Replace(temp,placementFile,null);
            else System.IO.File.Move(temp,placementFile);
        }catch(Exception){saveState.Text="Window settings could not be saved";saveState.ForeColor=Color.Firebrick;}
    }
    void LoadWindow(bool hidden){
        if(!System.IO.File.Exists(placementFile))return;
        try{
            int[] n=System.IO.File.ReadAllText(placementFile).Trim().Split(',').Select(int.Parse).ToArray();
            if((n.Length!=5 && n.Length!=6) || n[2]<1 || n[3]<1 || n[2]>65536 || n[3]>65536)return;
            if(n.Length==6)pin.Checked=n[5]==1;
            Rectangle r=new Rectangle(n[0],n[1],n[2],n[3]);
            bool visible=Reachable(r);
            var area=visible?Screen.FromRectangle(r).WorkingArea:Screen.PrimaryScreen.WorkingArea;
            int w=Math.Min(area.Width,Math.Max(MinimumSize.Width,r.Width));
            int h=Math.Min(area.Height,Math.Max(MinimumSize.Height,r.Height));
            int x=visible?Math.Max(area.Left-Px(8),Math.Min(r.X,area.Right-w+Px(8))):area.Left+(area.Width-w)/2;
            int y=visible?Math.Max(area.Top,Math.Min(r.Y,area.Bottom-h+Px(8))):area.Top+(area.Height-h)/2;
            StartPosition=FormStartPosition.Manual;
            Bounds=lastNormal=new Rectangle(x,y,w,h);
            wasMaximized=n[4]==1;
            if(wasMaximized && !hidden)WindowState=FormWindowState.Maximized;
        }catch(Exception){StartPosition=FormStartPosition.CenterScreen;}
    }
    bool restoring,wasMaximized;
    static bool Reachable(Rectangle rect){
        return Screen.AllScreens.Any(screen=>{
            var area=screen.WorkingArea;
            var overlap=Rectangle.Intersect(area,rect);
            return overlap.Width>=Px(120) && overlap.Height>=Px(60)
                && rect.Top>=area.Top && rect.Top<area.Bottom-Px(32);
        });
    }
    void RememberBounds(){
        if(closing || restoring || !Visible || WindowState==FormWindowState.Minimized)return;
        wasMaximized=WindowState==FormWindowState.Maximized;
        if(!wasMaximized && Reachable(Bounds))lastNormal=Bounds;
    }
    protected override void WndProc(ref Message m){
        // Hide before Windows assigns its minimized position to the window.
        if(m.Msg==0x112 && (m.WParam.ToInt64() & 0xfff0)==0xf020 && tray!=null && !closing){
            RememberBounds();Hide();return;
        }
        base.WndProc(ref m);
    }
    void RestoreWindow(){
        if(closing || restoring)return;
        restoring=true;
        try{
            var saved=lastNormal;
            bool maximize=wasMaximized;
            if(!Visible || WindowState==FormWindowState.Minimized || !Reachable(Bounds)){
                WindowState=FormWindowState.Normal;
                if(!Reachable(saved)){
                    var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                    int w=Math.Min(area.Width,Math.Max(MinimumSize.Width,Width));
                    int h=Math.Min(area.Height,Math.Max(MinimumSize.Height,Height));
                    saved=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
                }
                Bounds=saved;
                ShowInTaskbar=true;
                Show();
                WindowState=FormWindowState.Normal;
                Bounds=saved;
                if(maximize)WindowState=FormWindowState.Maximized;
            }
            Activate();BringToFront();
        }finally{restoring=false;}
        RememberBounds();
    }
    void SetupTray(bool hidden){
        LoadWindow(hidden);
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var menu=new ContextMenuStrip();
        menu.Items.Add("Open mixer",null,delegate{RestoreWindow();});
        var enabled=menu.Items.Add("Automatic volume",null,delegate{auto.Checked=!auto.Checked;}) as ToolStripMenuItem;
        menu.Opening+=delegate{enabled.Checked=auto.Checked;};
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit and restore 100%",null,delegate{Close();});
        tray=new NotifyIcon{Icon=Icon,Text="Earritating",ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreWindow();};
        LocationChanged+=delegate{RememberBounds();};
        ResizeEnd+=delegate{RememberBounds();SaveWindow();};
        if(!hidden)Shown+=delegate{RememberBounds();};
        Resize+=delegate{
            if(closing || restoring)return;
            if(WindowState!=FormWindowState.Minimized){RememberBounds();return;}
            // Taskbar and shell minimization can bypass SC_MINIMIZE.
            BeginInvoke(new Action(delegate{
                if(!closing && WindowState==FormWindowState.Minimized){
                    Hide();WindowState=FormWindowState.Normal;
                    if(Reachable(lastNormal))Bounds=lastNormal;
                }
            }));
        };
        if(hidden){
            restoring=true;Opacity=0;ShowInTaskbar=false;
            Shown+=delegate{Hide();Opacity=1;restoring=false;};
        }
        Disposed+=delegate{tray.Visible=false;tray.Dispose();menu.Dispose();};
    }
    void LayoutMixer(){
        if(WindowState==FormWindowState.Minimized)return;
        int width=ClientSize.Width,height=ClientSize.Height;
        int half=width/2;
        SuspendLayout();
        foreach(var item in layout){
            var c=item.Key;var r=item.Value;
            int x=Px(r.X),y=Px(r.Y),w=Px(r.Width),h=Px(r.Height);
            int extra=width-Px(550);
            if(c==hero || c==deck)w=width;
            else if(c.Parent==hero){
                if(c==auto)x+=extra;
                else w+=extra;
            }else if(c.Parent==deck){
                if(r.X>=275)x+=half-Px(275);
                if(r.X==183 || r.X==430 || r.X==440)x+=half-Px(275);
                if(c==baseline || c==speed)w+=half-Px(275);
            }else if(c==list){w+=extra;h=height-Px(356);}
            else if(c==pin || c==hint || c==startup){
                y+=height-Px(680);
                if(c==hint)w+=extra;
                if(c==startup)x+=extra;
            }else if(c==saveState)w+=extra;
            c.SetBounds(x,y,w,h);
        }
        int rowWidth=list.Width-SystemInformation.VerticalScrollBarWidth-Px(6);
        empty.Size=new Size(rowWidth,Px(90));
        list.SuspendLayout();
        foreach(var r in rows.Values)r.Arrange(rowWidth);
        list.ResumeLayout();ResumeLayout();
    }
    Panel hero,deck;
    CheckBox pin;
    CheckBox startup;
    bool readingStartup;
    static readonly string startupPath=System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Earritating.lnk");
    internal static bool StartupShortcut(string path,bool? enable){
        if(!System.IO.File.Exists(path) && enable!=true)return false;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        try{
            dynamic link=shell.CreateShortcut(path);
            try{
                if(System.IO.File.Exists(path)){
                    if(!String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)
                       || (string)link.Arguments!="--tray")
                        throw new InvalidOperationException("A different startup shortcut already uses this name.");
                    if(enable==false)System.IO.File.Delete(path);
                }else if(enable==true){
                    link.TargetPath=Application.ExecutablePath;
                    link.Arguments="--tray";
                    link.WorkingDirectory=Application.StartupPath;
                    link.Description="Start Earritating in the system tray";
                    link.Save();
                }
                return System.IO.File.Exists(path);
            }finally{Marshal.FinalReleaseComObject(link);}
        }finally{Marshal.FinalReleaseComObject(shell);}
    }
    void RefreshStartup(){
        readingStartup=true;
        try{
            startup.Checked=StartupShortcut(startupPath,null);
            startup.Enabled=true;
            startup.Text="Start with Windows";
        }catch(Exception){
            startup.Enabled=false;
            startup.Text="Startup unavailable";
        }finally{readingStartup=false;}
    }
    Label hint;
    Dictionary<Control,Rectangle> layout=new Dictionary<Control,Rectangle>();


    class Row : Panel {
        Badge badge;
        Label value;
        public void Arrange(int width){
            int textWidth=width-Px(260);
            int measured=TextRenderer.MeasureText(Title.Text,Title.Font,new Size(textWidth,9999),TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak).Height;
            int line=Math.Max(Px(26),measured+Px(4));
            Size=new Size(width,line+Px(46));Margin=new Padding(0,0,0,Px(9));
            badge.SetBounds(Px(13),(Height-Px(38))/2,Px(38),Px(38));
            Title.SetBounds(Px(62),Px(5),textWidth,line);
            inherit.SetBounds(width-Px(193),Px(3),Px(118),Px(31));
            value.SetBounds(width-Px(75),Px(5),Px(61),Px(26));
            Level.SetBounds(Px(54),line+Px(8),width-Px(62),Px(30));
        }
        public Slider Level;
        public Label Title;
        public Button inherit;
        public bool syncing;
        public void RefreshLevel(int? value,int baseline){
            syncing=true;
            Level.Value=value??baseline;
            inherit.Enabled=value.HasValue;
            inherit.Text=value.HasValue?"Use default":"Default";
            syncing=false;
        }
        public Row(string name,Action<int?> changed) {
            Size=new Size(482,72);Margin=new Padding(0,0,0,9);BackColor=Color.White;
            badge=new Badge(name);badge.SetBounds(13,17,38,38);Controls.Add(badge);Title=Line(this,name,62,9,230,24,10,true);
            ((FitLabel)Title).Wrap=true;inherit=new Button{FlatStyle=FlatStyle.Flat,ForeColor=Accent,Text="Default"};
            inherit.FlatAppearance.BorderSize=0;
            inherit.Font=Ui(9);inherit.SetBounds(293,5,107,27);Controls.Add(inherit);
            inherit.Click+=delegate{changed(null);};
            value=Line(this,"100%",400,9,68,24,10,true);
            value.TextAlign=ContentAlignment.TopRight;value.ForeColor=Accent;
            Level=new Slider{Value=100,AccessibleName=name,BackColor=BackColor};Level.SetBounds(54,34,423,30);            Level.ValueChanged+=delegate{value.Text=Level.Value+"%";if(!syncing)changed(Level.Value);};
            Controls.Add(Level);
        }
    }
    static Label Line(Control parent,string text,int x,int y,int width,int height,float size,bool bold){
        var l=new FitLabel{Text=text,ForeColor=Ink,UseMnemonic=false,AutoEllipsis=true,
            Font=Ui(size,bold)};
        l.SetBounds(x,y,width,height);parent.Controls.Add(l);return l;
    }
    Dictionary<string,Row> rows=new Dictionary<string,Row>(StringComparer.OrdinalIgnoreCase);
    FlowLayoutPanel list=new FlowLayoutPanel();
    Label state,speaker,output,heading,empty;
    CheckBox auto;
    Mixer mixer=new Mixer();
    string active="",warning="";
    Stopwatch fresh=Stopwatch.StartNew(),scan=Stopwatch.StartNew(),absent=Stopwatch.StartNew();
    bool resetPending=false;
    readonly Levels settings;
    Slider baseline,speed; string DurationText(){return settings.TransitionMs==0?"Instant":settings.TransitionMs+" ms";}
    Label saveState;
    readonly ToolTip fullNameTip=new ToolTip();
    bool meeting,closing,multipleCalls;
    int missingScans,singleScans;
    IntPtr candidateCall,candidateCompact;
    // Keep each raw label until the meeting ends. If two roles resolve to
    // one name, the latest edit wins until more specific evidence arrives.
    readonly List<KeyValuePair<string,int?>> provisional=new List<KeyValuePair<string,int?>>();
    readonly HashSet<string> edited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> knownNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> rosterLabels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    IntPtr mainCall,compactCall;
    readonly SpeakerFade fade=new SpeakerFade();
    readonly Stopwatch elapsed=new Stopwatch();
    readonly System.Windows.Forms.Timer fadeTimer=new System.Windows.Forms.Timer{Interval=15};
    void SaveLevels(){
        try{settings.Save();saveState.Text="Saved on this PC";saveState.ForeColor=Accent;}
        catch(Exception){saveState.Text="Save failed. Check folder access.";saveState.ForeColor=Color.Firebrick;}
    }
    int? EffectiveLevel(string name){
        if(!edited.Contains(name)){
            foreach(var entry in provisional)
                if(String.Equals(Probe.ResolveName(entry.Key,knownNames),name,StringComparison.OrdinalIgnoreCase))
                    return entry.Value;
        }
        return settings.Get(name);
    }
    void SetPerson(string name,int? value){
        if(!knownNames.Contains(name) && Probe.Role.IsMatch(name)){
            provisional.RemoveAll(entry=>String.Equals(entry.Key,name,StringComparison.OrdinalIgnoreCase));
            provisional.Insert(0,new KeyValuePair<string,int?>(name,value));
            saveState.Text="For this meeting only";
        }else{
            edited.Add(name);
            settings.Set(name,value);
            SaveLevels();
        }
        rows[name].RefreshLevel(value,settings.Default);
        UpdateVolume();
    }
    readonly Func<bool,List<Audio>> findSessions;
    public MixerWindow(Levels initial,bool hidden=false,bool useTray=true,Func<bool,List<Audio>> discover=null){
        findSessions=discover??Audio.Find;
        settings=initial;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
        SuspendLayout();DoubleBuffered=true;
        Text="Earritating";ClientSize=new Size(550,680);
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;
        BackColor=Color.FromArgb(245,246,252);
        hero=new Panel{BackColor=Ink};hero.SetBounds(0,0,550,135);Controls.Add(hero);
        state=Line(hero,"Connecting to Teams",22,5,313,46,9.5f,true);state.ForeColor=Color.FromArgb(122,232,203);
        auto=new StableCheck{Text="Automatic volume",Checked=settings.Automatic,Font=Ui(10,true),ForeColor=Color.White};
        auto.SetBounds(344,13,200,32);hero.Controls.Add(auto);
        speaker=Line(hero,"Waiting for a speaker",22,50,506,42,19,true);speaker.ForeColor=Color.White;((FitLabel)speaker).Fit=true;
        var fullName=new ToolTip();
        speaker.TextChanged+=delegate{fullName.SetToolTip(speaker,speaker.Text);};
        Disposed+=delegate{fullName.Dispose();fullNameTip.Dispose();};
        output=Line(hero,"Checking playback sessions...",23,93,510,40,9.5f,false);output.ForeColor=Color.FromArgb(206,211,243);
        deck=new Panel{BackColor=Color.White};deck.SetBounds(0,135,550,97);Controls.Add(deck);
        Line(deck,"Default volume",22,16,161,26,10,true);
        var pct=Line(deck,settings.Default+"%",183,16,74,26,10,true);
        pct.TextAlign=ContentAlignment.TopRight;pct.ForeColor=Accent;
        baseline=new Slider{Value=settings.Default,AccessibleName="Default volume"};
        baseline.SetBounds(15,43,249,30);deck.Controls.Add(baseline);
        baseline.ValueChanged+=delegate{
            settings.Default=baseline.Value;pct.Text=settings.Default+"%";
            foreach(var pair in rows)pair.Value.RefreshLevel(EffectiveLevel(pair.Key),settings.Default);
            SaveLevels();UpdateVolume();
        };
        Line(deck,"Transition time",288,16,144,26,10,true);
        var duration=Line(deck,DurationText(),430,16,95,26,10,true);
        duration.TextAlign=ContentAlignment.TopRight;duration.ForeColor=Accent;
        speed=new Slider{Maximum=2000,Increment=50,Value=settings.TransitionMs,AccessibleName="Transition time in milliseconds"};
        speed.SetBounds(281,43,251,30);deck.Controls.Add(speed);
        speed.ValueChanged+=delegate{
            settings.TransitionMs=speed.Value;duration.Text=DurationText();SaveLevels();
        };
        var muted=Color.FromArgb(89,95,122);
        Line(deck,"Original level at 100%",23,72,231,22,8.5f,false).ForeColor=muted;
        Line(deck,"Instant",289,72,86,22,8.5f,false).ForeColor=muted;
        Line(deck,"2 seconds",440,72,85,22,8.5f,false).TextAlign=ContentAlignment.TopRight;
        heading=Line(this,"Participants",22,249,220,27,12,true);
        saveState=Line(this,"Auto-save on this PC",232,249,291,27,9,false);
        saveState.TextAlign=ContentAlignment.TopRight;saveState.ForeColor=Accent;
        if(settings.Recovered)saveState.Text=settings.RecoveryUnsaved?"Recovered settings in memory":"Settings recovered · backup saved";
        list.SetBounds(23,286,505,324);list.AutoScroll=true;list.WrapContents=false;
        list.FlowDirection=FlowDirection.TopDown;Controls.Add(list);
        empty=Line(list,"Open People in your meeting, then keep the gallery or compact view visible to detect speakers.",0,0,465,86,11,false);
        pin=new StableCheck{Text="Keep on top",Font=Ui(10),ForeColor=Ink};
        pin.SetBounds(23,614,152,32);Controls.Add(pin);
        pin.CheckedChanged+=delegate{
            TopMost=pin.Checked;
            if(useTray && Visible && !restoring){RememberBounds();SaveWindow();}
        };
        startup=new StableCheck{Text="Start with Windows",Font=Ui(10),ForeColor=Ink};
        startup.SetBounds(341,614,198,32);Controls.Add(startup);
        fullNameTip.SetToolTip(startup,"Open the mixer in the system tray when you sign in to Windows.");
        startup.CheckedChanged+=delegate{
            if(readingStartup)return;
            try{
                if(StartupShortcut(startupPath,startup.Checked)!=startup.Checked)
                    throw new InvalidOperationException("The shortcut was not updated.");
            }catch(Exception ex){
                RefreshStartup();
                MessageBox.Show(this,"Could not change Windows startup. "+ex.Message,Text);
            }
        };
        if(useTray){RefreshStartup();Activated+=delegate{RefreshStartup();};}
        hint=Line(this,"Closing sets Teams playback to 100%.",25,647,500,26,9,false);
        hint.ForeColor=muted;
        ((FitLabel)empty).Wrap=((FitLabel)output).Wrap=((FitLabel)state).Wrap=true;
        foreach(Control c in Controls.Cast<Control>().Concat(hero.Controls.Cast<Control>()).Concat(deck.Controls.Cast<Control>()))
            layout[c]=c.Bounds;
        MinimumSize=SizeFromClientSize(new Size(Px(526),Px(465)));
        ClientSize=new Size(Px(570),Math.Min(Px(680),Screen.PrimaryScreen.WorkingArea.Height-Px(60)));
        SizeChanged+=delegate{LayoutMixer();};
        LayoutMixer();ResumeLayout();
        if(useTray)SetupTray(hidden);
        fadeTimer.Tick+=delegate{if(fadeTimer.Enabled)UpdateVolume();};
        auto.CheckedChanged+=delegate{
            // A device error can pause the current session without changing the user's preference.
            if(auto.Checked || warning==""){
                settings.Automatic=auto.Checked;
                SaveLevels();
            }
            fadeTimer.Stop();fade.Reset(100);
            if(auto.Checked){warning="";resetPending=true;}
            else if(!mixer.Release())warning="Could not restore one or more sessions. Check Windows mixer.";
            UpdateVolume();
        };
        FormClosing+=delegate{
            if(useTray){RememberBounds();SaveWindow();}
            closing=true;
            fadeTimer.Stop();
            if(!mixer.FullVolumeOnExit(()=>findSessions(true)))
                MessageBox.Show("Could not confirm 100% for every Teams playback session. Check Windows Volume Mixer.");
        };
        var timer=new System.Windows.Forms.Timer{Interval=300};
        timer.Tick+=delegate{if(fresh.ElapsedMilliseconds>1800)Display(new Probe{State="Waiting for fresh data"});};
        Shown+=delegate{
            if(!auto.Checked)UpdateVolume();
            timer.Start();
            var thread=new Thread(new ThreadStart(delegate{
                while(true){
                    Probe p;
                    var age=Stopwatch.StartNew();
                    try{p=Probe.Read();}catch(Exception){p=new Probe{State="Retrying Teams scan"};}
                    if(age.ElapsedMilliseconds>1800)p=new Probe{State="Slow Teams response"};
                    try{Invoke(new Action<Probe>(Display),p);}catch(InvalidOperationException){return;}
                    Thread.Sleep(p.State=="Waiting for Teams"?3000:p.State=="Waiting for meeting"?1200:230);
                }
            }));
            thread.IsBackground=true;thread.Start();
        };
    }
    void UpdateVolume(bool switchSpeaker=false){
        if(closing)return;
        if((!meeting || !auto.Checked) && mixer.NeedsRestore && scan.ElapsedMilliseconds>1800){
            scan.Restart();
            try{mixer.RestoreReturning(findSessions(true));}catch(COMException){}
        }
        if(!auto.Checked){output.Text=warning==""?"Paused   /   Original Teams volume":warning;return;}
        if(multipleCalls){
            output.Text="Automatic volume suspended until one call remains.";
            return;
        }
        try{
            if(resetPending || scan.ElapsedMilliseconds>1800){
                resetPending=false;scan.Restart();mixer.Discover(meeting?findSessions(false):new List<Audio>());
            }
            int target=!meeting?100:active==""?settings.Default:rows[active].Level.Value;
            if(!meeting || mixer.Count==0 || target!=fade.Target){
                fadeTimer.Stop();
                if(settings.TransitionMs>0 && switchSpeaker && meeting && mixer.Count>0 && target!=fade.Current){
                    fade.Duration=settings.TransitionMs;fade.Begin(target);elapsed.Restart();fadeTimer.Start();
                }else fade.Reset(target);
            }
            if(fadeTimer.Enabled){
                fade.Step(elapsed.Elapsed.TotalMilliseconds);
                if(elapsed.Elapsed.TotalMilliseconds>=fade.Duration && fade.Current==target)
                    fadeTimer.Stop();
            }
            if(!mixer.Apply(fade.Current)){
                warning="Paused after a manual volume change. Re-enable to resume.";
                auto.Checked=false;return;
            }
            output.Text=mixer.WaitingForIdentity?"Unclear audio match. Check Windows Volume Mixer.":
                mixer.Count==0?"Waiting for Teams playback":String.Format("{0:0}% of original volume    /    {1} active Teams session{2}",fade.Current,mixer.Count,mixer.Count==1?"":"s");
        }catch(COMException){
            fadeTimer.Stop();fade.Reset(100);
            scan.Restart();
            output.Text="Reconnecting to Windows audio...";
        }catch(Exception){
            warning="Playback unavailable. Check Windows mixer and re-enable.";
            auto.Checked=false;
        }
    }
    void Display(Probe p){
        if(closing)return;
        fresh.Restart();
        // A successful but incomplete UIA snapshot is not proof of a hang-up.
        missingScans=p.MissingControls?Math.Min(missingScans+1,3):0;
        if(p.MultipleCalls)multipleCalls=true;
        if(multipleCalls){
            if(p.ConfirmedEnd || missingScans>=3)multipleCalls=false;
            else if(p.Valid && !p.MultipleCalls && (p.MainCall!=IntPtr.Zero || p.CompactCall!=IntPtr.Zero)){
                singleScans=p.MainCall==candidateCall && p.CompactCall==candidateCompact?singleScans+1:1;
                candidateCall=p.MainCall;candidateCompact=p.CompactCall;
                if(singleScans>=3)multipleCalls=false;
            }else singleScans=0;
            if(!multipleCalls)singleScans=0;
            else p=new Probe{State="Waiting for one stable call"};
        }
        p.Name=Levels.Normalize(p.Name);
        // A stable main window takes precedence over compact view recreation.
        // With only compact evidence, reset on a different window rather than
        // carrying a potentially muted speaker into another call.
        bool replaced=p.Valid && (p.MainCall!=IntPtr.Zero && mainCall!=IntPtr.Zero
            ? p.MainCall!=mainCall
            : p.CompactCall!=IntPtr.Zero && compactCall!=IntPtr.Zero && p.CompactCall!=compactCall);
        if(meeting && (replaced || multipleCalls || p.ConfirmedEnd || missingScans>=3 || (!p.Valid && absent.ElapsedMilliseconds>15000))){
            meeting=false;active="";mainCall=compactCall=IntPtr.Zero;
            fadeTimer.Stop();fade.Reset(settings.Default);
            if(multipleCalls)mixer.Release();
            resetPending=true;
            knownNames.Clear();rosterLabels.Clear();provisional.Clear();edited.Clear();
            foreach(var row in rows.Values){fullNameTip.SetToolTip(row.Title,null);row.Dispose();}
            rows.Clear();empty.Visible=true;
        }
        if(p.Valid){
            absent.Restart();
            if(!meeting && mixer.Count==0)resetPending=true;
            meeting=true;
            if(p.MainCall!=IntPtr.Zero)mainCall=p.MainCall;
            if(p.CompactCall!=IntPtr.Zero)compactCall=p.CompactCall;
        }
        bool switched=p.Valid && !string.IsNullOrWhiteSpace(p.Name) && !String.Equals(active,p.Name,StringComparison.OrdinalIgnoreCase);
        if(switched)active=p.Name;
        bool holding=active!="" && (!p.Valid || string.IsNullOrWhiteSpace(p.Name));
        if(holding)p.Source="Holding volume";
        state.Text=p.State+(p.Source==""?"":"   /   "+p.Source);
        speaker.Text=multipleCalls?"Multiple calls detected":active==""?"No speaker detected":holding?"Last: "+active:active;
        if(p.Valid){
            knownNames.UnionWith(p.People.Select(Levels.Normalize));
            if(active!="")knownNames.Add(active);
            rosterLabels.UnionWith(p.Roster.Select(Levels.Normalize));
        }
        var people=new HashSet<string>(knownNames,StringComparer.OrdinalIgnoreCase);
        foreach(var raw in rosterLabels)people.Add(Probe.ResolveName(raw,knownNames));
        foreach(var obsolete in rows.Keys.Where(k=>!people.Contains(k)).ToArray()){
            fullNameTip.SetToolTip(rows[obsolete].Title,null);
            rows[obsolete].Dispose();rows.Remove(obsolete);
        }
        foreach(string name in people.OrderBy(n=>n)){
            if(String.IsNullOrWhiteSpace(name)||rows.ContainsKey(name))continue;
            empty.Visible=false;
            var r=new Row(name,v=>SetPerson(name,v));r.RefreshLevel(EffectiveLevel(name),settings.Default);fullNameTip.SetToolTip(r.Title,name);r.Arrange(list.Width-SystemInformation.VerticalScrollBarWidth-Px(6));rows.Add(name,r);list.Controls.Add(r);
        }
        heading.Text="Participants  ("+rows.Count+")";
        foreach(var pair in rows){
            if(provisional.Count>0)pair.Value.RefreshLevel(EffectiveLevel(pair.Key),settings.Default);
            bool match=rows.ContainsKey(active) && rows[active]==pair.Value;
            pair.Value.BackColor=pair.Value.Level.BackColor=match?Pale:Color.White;
            pair.Value.Title.ForeColor=match?Accent:Ink;
        }
        UpdateVolume(switched);
    }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){
        if(args.Length==1 && args[0]=="--remove-startup"){
            // Do not touch a shortcut belonging to another copy or another program.
            try{StartupShortcut(startupPath,false);}
            catch(InvalidOperationException){}
            catch(Exception){Environment.ExitCode=1;}
            return;
        }
        if(args.Length>0 && args[0]=="--check"){
            for(int i=0;i<4;i++){
                Probe p=Probe.Read();
                Console.WriteLine("{0} {4} participants={1} speakerInRoster={2} sessions={3}",p.State,p.People.Count,p.People.Contains(p.Name),Audio.Find().Count,p.Source);
                Thread.Sleep(400);
            }
            return;
        }
        using(var reopen=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\Earritating_Show_1"))
        using(var guard=new Mutex(false,"Local\\Earritating_1")){
            bool acquired=true;try{acquired=guard.WaitOne(0);}catch(AbandonedMutexException){} if(!acquired){if(!args.Contains("--tray"))reopen.Set();return;}
            SetProcessDPIAware();Application.EnableVisualStyles();Levels levels;
            try{
                Levels.Migrate();
                string old=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TeamsSpeakerMixer","levels.txt");
                levels=new Levels(Levels.FileName,old);
            }
            catch(Exception){MessageBox.Show("Could not load saved volumes. Check "+Levels.FileName);return;}
            var window=new MixerWindow(levels,args.Contains("--tray"));

            using(var wake=new System.Windows.Forms.Timer{Interval=250}){
                wake.Tick+=delegate{if(reopen.WaitOne(0))window.RestoreWindow();};
                wake.Start();Application.Run(window);
            }
        }
    }
}
