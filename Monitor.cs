using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Sensor {
    public string Id, Name, Origin, Type, Unit;
    public double Value, Min=double.PositiveInfinity, Max=double.NegativeInfinity;
    public List<Sample> Points=new List<Sample>();
    public int Lower(double time){
        int lo=0,hi=Points.Count;
        while(lo<hi){int mid=lo+(hi-lo)/2;if(Points[mid].Time<time)lo=mid+1;else hi=mid;}
        return lo;
    }
    public IEnumerable<Sample> Range(double from,double to){
        for(int i=Lower(from);i<Points.Count && Points[i].Time<=to;i++)yield return Points[i];
    }
    public void Append(double time,double value){
        if(Points.Count>=43200)Points.RemoveRange(0,1000);
        if(Points.Count==Points.Capacity && Points.Count>=32768)Points.Capacity=43200;
        Points.Add(new Sample(time,value));
    }
}
public struct Sample {
    public double Time, Value;
    public Sample(double t,double v){Time=t; Value=v;}
}
public class Api {
    private JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=16*1024*1024};
    private string session;
    private int id;
    private object Request(string method,object args,bool notify=false) {
        var body=new Dictionary<string,object>{{"jsonrpc","2.0"},{"method",method},{"params",args}};
        if(!notify) body["id"]=++id;
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+SensorPolicy.Port()+"/mcp");
        req.Method="POST"; req.ContentType="application/json"; req.Accept="application/json, text/event-stream";
        req.Timeout=5000; req.ReadWriteTimeout=5000; req.Proxy=null; req.AllowAutoRedirect=false;
        if(session!=null) req.Headers["Mcp-Session-Id"]=session;
        byte[] bytes=Encoding.UTF8.GetBytes(json.Serialize(body)); req.ContentLength=bytes.Length;
        using(var s=req.GetRequestStream()) s.Write(bytes,0,bytes.Length);
        using(var res=(HttpWebResponse)req.GetResponse()) {
            if(res.Headers["Mcp-Session-Id"]!=null) session=res.Headers["Mcp-Session-Id"];
            using(var reader=new StreamReader(res.GetResponseStream())) {
                string text=reader.ReadToEnd();
                if(notify) return null;
                var obj=json.Deserialize<Dictionary<string,object>>(text);
                if(obj.ContainsKey("error")) throw new Exception(Convert.ToString(obj["error"]));
                return obj["result"];
            }
        }
    }
    public void Connect() {
        session=null;
        Request("initialize",new {protocolVersion="2025-03-26",capabilities=new Dictionary<string,object>(),clientInfo=new {name="SensorDashboard",version="2"}});
        Request("notifications/initialized",new {},true);
    }
    public Dictionary<string,object> Call(string name) {
        var result=(Dictionary<string,object>)Request("tools/call",new {name=name,arguments=new {}});
        if(result.ContainsKey("isError") && (bool)result["isError"]) throw new InvalidOperationException("Fan Control plugin error");
        return (Dictionary<string,object>)result["structuredContent"];
    }
}
public class Plot:Control {
    public List<Sensor> Series=new List<Sensor>();
    public double LeftTime,RightTime;
    public bool Follow=true;
    public event Action ViewChanged;
    private Point down,now;
    private bool dragging,pan;
    private double oldLeft,oldRight;
    private Rectangle Area {get{return new Rectangle(62,18,Math.Max(1,Width-80),Math.Max(1,Height-58));}}
    public static Color[] Colors={Color.FromArgb(0,122,204),Color.FromArgb(218,87,38),Color.FromArgb(31,157,107),Color.FromArgb(146,81,190),Color.FromArgb(205,46,99),Color.FromArgb(91,106,38)};
    public Plot(){DoubleBuffered=true; BackColor=Color.White; Dock=DockStyle.Fill; TabStop=true;}
    public void ResetView() {dragging=false;Capture=false;Follow=true; Invalidate(); if(ViewChanged!=null)ViewChanged();}
    public int hover=-1;
    public int[] slots=new int[0];
    Color Line(int n){return Colors[(n<slots.Length?slots[n]:n)%Colors.Length];}
    public static string Caption(Sensor s){
        if(s.Origin.Contains("Ryzen") && s.Name.Contains("Tctl"))return "CPU · Tctl/Tdie";
        if(s.Origin.Contains("NVIDIA") && s.Name=="GPU")return s.Origin.Replace("NVIDIA GeForce ","");
        return s.Name+" · "+s.Origin;
    }
    protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
    void Bubble(Graphics g,Rectangle a,double min,double max){
        if(hover<a.Left||hover>a.Right||dragging)return;
        double t=TimeAt(hover),best=double.MaxValue,at=0;
        foreach(var s in Series){
            int k=s.Lower(t);
            for(int j=Math.Max(0,k-1);j<=k && j<s.Points.Count;j++){
                Sample p=s.Points[j];
                if(p.Time>=LeftTime&&p.Time<=RightTime&&Math.Abs(t-p.Time)<best){best=Math.Abs(t-p.Time);at=p.Time;}
            }
        }
        if(best>Math.Max(4,(RightTime-LeftTime)*5/a.Width))return;
        int x=a.Left+(int)((at-LeftTime)*a.Width/(RightTime-LeftTime));
        using(var pen=new Pen(Color.SlateGray){DashStyle=DashStyle.Dot})g.DrawLine(pen,x,a.Top,x,a.Bottom);
        int h=Font.Height+7,w=Math.Min(Width-8,Math.Max(215,Series.Max(s=>TextRenderer.MeasureText(Caption(s)+"  000.0 "+s.Unit,Font).Width)+42)),height=h*(Series.Count+1)+12;
        int left=Math.Max(4,x+w+14<Width?x+12:x-w-12),y=Math.Max(2,Math.Min(a.Bottom-height,a.Top+6));
        if(x>=left && x<=left+w)y=Math.Max(2,a.Top+(a.Height-height)/2);
        using(var b=new SolidBrush(Color.FromArgb(245,248,251,255)))g.FillRectangle(b,left,y,w,height);
        g.DrawRectangle(Pens.SlateGray,left,y,w,height);
        TextRenderer.DrawText(g,DateTimeOffset.FromUnixTimeMilliseconds((long)(at*1000)).LocalDateTime.ToString("HH:mm:ss"),Font,new Point(left+8,y+5),Color.Black);
        for(int i=0;i<Series.Count;i++){
            var s=Series[i];int idx=s.Lower(at);var p=idx<s.Points.Count?s.Points[idx]:new Sample();
            int row=y+5+h*(i+1);
            using(var b=new SolidBrush(Line(i))){
                g.FillEllipse(b,left+9,row+Font.Height/2-5,10,10);
                if(p.Time==at)g.FillEllipse(b,x-4,(float)(a.Bottom-(p.Value-min)*a.Height/(max-min))-4,8,8);
            }
            string value=p.Time==at?p.Value.ToString("0.#")+" "+s.Unit:"—";
            int vw=TextRenderer.MeasureText(value,Font).Width+6;
            TextRenderer.DrawText(g,Caption(s),Font,new Rectangle(left+23,row,Math.Max(1,w-vw-30),h),Color.Black,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g,value,Font,new Point(left+w-vw,row),Color.Black);
        }
    }
    private double TimeAt(int x) {return LeftTime+(x-Area.Left)/(double)Area.Width*(RightTime-LeftTime);}
    private void Changed(){Follow=false; Invalidate(); if(ViewChanged!=null)ViewChanged();}
    protected override void OnMouseWheel(MouseEventArgs e) {
        Zoom(e.X,e.Delta>0?0.65:1.55);
    }
    private void Zoom(int x,double factor) {
        if(RightTime<=LeftTime)return;
        double anchor=TimeAt(x);
        double span=Math.Max(4,Math.Min(86400*7,(RightTime-LeftTime)*factor));
        double ratio=Math.Max(0,Math.Min(1,(x-Area.Left)/(double)Area.Width));
        LeftTime=anchor-span*ratio; RightTime=LeftTime+span; Changed();
    }
    [StructLayout(LayoutKind.Sequential)] private struct POINTS {public short x,y;}
    [StructLayout(LayoutKind.Sequential)] private struct GESTUREINFO {
        public uint cbSize,flags,id; public IntPtr target; public POINTS location;
        public uint instance,sequence; public ulong arguments; public uint extra;
    }
    [DllImport("user32.dll")]private static extern bool GetGestureInfo(IntPtr handle,ref GESTUREINFO info);
    [DllImport("user32.dll")]private static extern bool CloseGestureInfoHandle(IntPtr handle);
    private double lastPinch;
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x0119) {
            var info=new GESTUREINFO();info.cbSize=(uint)Marshal.SizeOf(info);
            if(GetGestureInfo(m.LParam,ref info) && info.id==3) {
                double distance=(uint)(info.arguments & 0xffffffff);
                if((info.flags & 1)!=0)lastPinch=distance;
                else if(lastPinch>0 && distance>0) {
                    var pt=PointToClient(new Point(info.location.x,info.location.y));
                    Zoom(pt.X,lastPinch/distance);lastPinch=distance;
                }
                CloseGestureInfoHandle(m.LParam);m.Result=IntPtr.Zero;return;
            }
        }
        base.WndProc(ref m);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if(e.Clicks==2){ResetView();return;}
        if(!Area.Contains(e.Location))return;
        down=now=e.Location; dragging=true; pan=e.Button==MouseButtons.Right || e.Button==MouseButtons.Middle;
        oldLeft=LeftTime; oldRight=RightTime; Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        hover=Area.Contains(e.Location)?e.X:-1;
        if(!dragging){Invalidate();return;} now=e.Location;
        if(pan){double delta=(down.X-now.X)/(double)Area.Width*(oldRight-oldLeft);LeftTime=oldLeft+delta;RightTime=oldRight+delta;Changed();}
        else Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        if(!dragging)return; dragging=false; Capture=false;
        if(!pan && Math.Abs(e.X-down.X)>8 && RightTime>LeftTime){
            double a=TimeAt(Math.Max(Area.Left,Math.Min(down.X,e.X)));
            double b=TimeAt(Math.Min(Area.Right,Math.Max(down.X,e.X)));
            if(b>a){LeftTime=a;RightTime=b;Changed();}
        } Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; var a=Area; g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var grid=new Pen(Color.FromArgb(226,230,234)))
        using(var ink=new SolidBrush(Color.FromArgb(76,84,94))) {
            if(Series.Count==0 || RightTime<=LeftTime){g.DrawString("Select a sensor to plot",Font,ink,a.Left+12,a.Top+12);return;}
            double min=double.PositiveInfinity,max=double.NegativeInfinity;
            foreach(var series in Series)foreach(var point in series.Range(LeftTime,RightTime)){
                min=Math.Min(min,point.Value);max=Math.Max(max,point.Value);
            }
            if(min>max){g.DrawString("No samples in this interval",Font,ink,a.Left+12,a.Top+12);return;}
            double pad=Math.Max((max-min)*.1,0.5); min-=pad;max+=pad;
            for(int i=0;i<=5;i++){
                float y=a.Bottom-a.Height*i/5f; g.DrawLine(grid,a.Left,y,a.Right,y);
                string label=(min+(max-min)*i/5).ToString("0.#");
                var size=g.MeasureString(label,Font);g.DrawString(label,Font,ink,a.Left-size.Width-5,y-size.Height/2);
            }
            for(int i=0;i<=4;i++){
                float x=a.Left+a.Width*i/4f;g.DrawLine(grid,x,a.Top,x,a.Bottom);
                var dt=DateTimeOffset.FromUnixTimeMilliseconds((long)((LeftTime+(RightTime-LeftTime)*i/4)*1000)).LocalDateTime;
                string stamp=dt.ToString("HH:mm:ss");float sw=g.MeasureString(stamp,Font).Width;
                if(i==0||i==4||a.Width>sw*4||(i==2 && a.Width>sw*2))g.DrawString(stamp,Font,ink,Math.Max(0,Math.Min(Width-sw,x-sw/2)),a.Bottom+6);
            }
            var saved=g.Save();g.SetClip(a);
            for(int n=0;n<Series.Count;n++){
                var pts=Series[n].Range(LeftTime,RightTime);
                using(var pen=new Pen(Line(n),2f)){
                    PointF prev=PointF.Empty; double prevT=0; bool has=false;
                    foreach(var p in pts){
                        var pt=new PointF((float)(a.Left+(p.Time-LeftTime)/(RightTime-LeftTime)*a.Width),(float)(a.Bottom-(p.Value-min)/(max-min)*a.Height));
                        if(has && p.Time-prevT<15)g.DrawLine(pen,prev,pt);
                        else using(var b=new SolidBrush(Line(n)))g.FillEllipse(b,pt.X-1,pt.Y-1,2,2);
                        prev=pt;prevT=p.Time;has=true;
                    }
                }
            }g.Restore(saved);
            Bubble(g,a,min,max);
            if(dragging && !pan){using(var b=new SolidBrush(Color.FromArgb(45,0,122,204)))g.FillRectangle(b,Math.Min(down.X,now.X),a.Top,Math.Abs(now.X-down.X),a.Height);}
        }
    }
}
public class Dashboard:Form {
    private readonly Api api=new Api();
    private readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=16*1024*1024};
    private readonly Dictionary<string,Sensor> live=new Dictionary<string,Sensor>();
    private Dictionary<string,Sensor> shown;
    private readonly Dictionary<string,TreeNode> nodes=new Dictionary<string,TreeNode>();
    private readonly List<string> selected=new List<string>();
    private readonly TreeView tree=new TreeView();
    private readonly CheckedListBox selector=new CheckedListBox();
    private readonly ComboBox sessions=new ComboBox();
    private readonly ToolStripStatusLabel status=new ToolStripStatusLabel();
    private readonly Plot plot=new Plot();
    readonly FlowLayoutPanel legend=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,WrapContents=true};
    string legendKey="";
    DateTime until;
    void Notice(string msg){status.Text=msg;until=DateTime.Now.AddSeconds(5);}
    void Defaults(){
        selected.Clear();
        selected.AddRange(SensorPolicy.Pick(shown.Values));
        if(selected.Count==0 && shown.Count>0)selected.Add(shown.Keys.First());
        RefreshSelector();UpdatePlot(true);
    }
    private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    private readonly NotifyIcon tray=new NotifyIcon();
    private readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TempMonitor","Sessions");
    private readonly string current;
    private bool connected,recording=true,exiting,updating,liveView=true;
    private int busy;
    private readonly object gate=new object();
    private StreamWriter writer;
    private readonly HashSet<string> writtenIds=new HashSet<string>();
    private DateTimeOffset started=DateTimeOffset.UtcNow;
    private readonly Dictionary<string,string> sessionFiles=new Dictionary<string,string>();
    private readonly Mutex mutex;
    private readonly EventWaitHandle showEvent;
    private readonly System.Windows.Forms.Timer signalTimer=new System.Windows.Forms.Timer();
    private Button MakeButton(string text,Action action) {
        var b=new Button {Text=text,AutoSize=true,Padding=new Padding(8,3,8,3)};
        b.Click+=(s,e)=>action(); return b;
    }
    public Dashboard(Mutex m,EventWaitHandle ev) {
        mutex=m;showEvent=ev;
        Text="Temp Monitor · Sensor monitor"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(96,96);
        Font=new Font("Segoe UI",10f); ClientSize=new Size(1190,720); MinimumSize=new Size(850,500);
        StartPosition=FormStartPosition.CenterScreen;
        Directory.CreateDirectory(folder);
        current=Path.Combine(folder,"Session-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".jsonl");
        shown=live;
        var bar=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(8),WrapContents=true};
        bar.Controls.Add(new Label {Text="Session",AutoSize=true,Margin=new Padding(4,8,6,0)});
        sessions.DropDownStyle=ComboBoxStyle.DropDownList; sessions.Width=235; bar.Controls.Add(sessions);
        bar.Controls.Add(MakeButton("Live",()=>{if(!sessions.Enabled){Notice("Loading session…");return;}sessions.SelectedIndex=0;if(plot.Series.Count==0)Defaults();UpdatePlot(true);Notice("Live · latest 15 minutes");}));
        var pause=MakeButton("Pause recording",()=>{recording=!recording;Notice(recording?"Saving samples again":"Saving paused · live readings continue");});
        pause.Click+=(s,e)=>pause.Text=recording?"Pause recording":"Resume recording";
        bar.Controls.Add(pause);
        bar.Controls.Add(MakeButton("Plot selected",()=>AddSelected()));
        bar.Controls.Add(MakeButton("Clear plot",()=>{selected.Clear();RefreshSelector();UpdatePlot(true);Notice("Plot cleared · double-click a sensor or choose Live to restore temperatures");}));
        bar.Controls.Add(MakeButton("Reset min/max",()=>{
            if(!liveView){Notice("Saved session · choose Live to reset min/max");return;}
            foreach(var x in live.Values){x.Min=x.Value;x.Max=x.Value;}
            tree.Invalidate();Notice("Live minimums and maximums reset");
        }));
        bar.Controls.Add(MakeButton("Reset zoom",()=>plot.ResetView()));
        bar.Controls.Add(MakeButton("Log folder",()=>{try{System.Diagnostics.Process.Start("explorer.exe","\""+folder+"\"");Notice("Opened "+folder);}catch(Exception err){Notice(err.Message);}}));
        bar.Controls.Add(new Label {Text="Sample every",AutoSize=true,Margin=new Padding(8,8,2,0)});
        var interval=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=76};
        interval.Items.AddRange(new object[]{"2 s","5 s","10 s"});
        interval.SelectedIndex=0;
        interval.SelectedIndexChanged+=(s,e)=>{
            timer.Interval=new int[]{2000,5000,10000}[interval.SelectedIndex];
            Notice("Live sampling every "+interval.Text);
            tray.Text="Temp Monitor · "+(recording?"recording":"paused")+" · "+interval.Text;
        };
        bar.Controls.Add(interval);
        Controls.Add(bar);
        var statusBar=new StatusStrip(); statusBar.Items.Add(status); Controls.Add(statusBar);
        var split=new SplitContainer {Size=new Size(1190,600),Dock=DockStyle.Fill,Orientation=Orientation.Vertical,SplitterDistance=610,Panel1MinSize=280,Panel2MinSize=260};
        Controls.Add(split); split.BringToFront();
        var header=new Panel {Dock=DockStyle.Top,Height=30,BackColor=SystemColors.ControlLight};
        header.Paint+=(s,e)=>{
            var g=e.Graphics; int w=header.Width; int col=Math.Max(65,(int)(w*.15));
            TextRenderer.DrawText(g,"Sensor",Font,new Point(8,5),SystemColors.ControlText);
            for(int i=0;i<3;i++) TextRenderer.DrawText(g,new[]{"Value","Min","Max"}[i],Font,new Point(w-(3-i)*col,5),SystemColors.ControlText);
        };
        tree.Dock=DockStyle.Fill; tree.DrawMode=TreeViewDrawMode.OwnerDrawAll;
        tree.FullRowSelect=true; tree.HideSelection=false; tree.ItemHeight=25; tree.BorderStyle=BorderStyle.None;
        tree.DrawNode+=DrawNode;
        tree.NodeMouseDoubleClick+=(s,e)=>{if(e.Node.Tag is Sensor)AddSensor((Sensor)e.Node.Tag);};
        split.Panel1.Controls.Add(tree); split.Panel1.Controls.Add(header);
        var right=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8)};
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute,125));
        right.Controls.Add(legend,0,0);
        right.Controls.Add(plot,0,1);
        right.Controls.Add(new Label {Text="Wheel / pinch to zoom · drag to zoom · right-drag to pan",AutoSize=true,Padding=new Padding(0,5,0,5)},0,2);
        selector.Dock=DockStyle.Fill; selector.CheckOnClick=true;
        selector.ItemCheck+=(s,e)=>{if(!updating)BeginInvoke((Action)(()=>UpdatePlot(false)));};
        right.Controls.Add(selector,0,3); split.Panel2.Controls.Add(right);
        plot.ViewChanged+=()=>{if(plot.Follow){if(plot.Series.Count==0)Defaults();UpdatePlot(true);Notice(liveView?"Zoom reset · latest 15 minutes":"Zoom reset · full recording");}else Notice("Zoomed view · double-click graph to reset");};
        sessions.Items.Add("Live session"); sessions.SelectedIndex=0;
        foreach(var file in Directory.GetFiles(folder,"Session-*.jsonl").OrderByDescending(x=>x)) {
            if(file==current)continue;
            string label=Path.GetFileNameWithoutExtension(file);
            sessionFiles[label]=file;sessions.Items.Add(label);
        }
        string oldFolder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Sessions");
        var oldFiles=Directory.Exists(oldFolder)?Directory.GetFiles(oldFolder,"*.csv").OrderByDescending(x=>x).ToList():new List<string>();
        string oldLog=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"gaming-temps.csv");
        if(File.Exists(oldLog))oldFiles.Add(oldLog);
        foreach(var file in oldFiles) {
            string label="Legacy · "+Path.GetFileNameWithoutExtension(file);
            sessionFiles[label]=file;sessions.Items.Add(label);
        }
        sessions.SelectedIndexChanged+=(s,e)=>LoadSession();
        tray.Icon=Icon;tray.Text="Temp Monitor · connecting";tray.Visible=true;
        var menu=new ContextMenuStrip();
        menu.Items.Add("Open dashboard",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});
        menu.Items.Add("Exit",null,(s,e)=>{exiting=true;Close();});
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();};
        Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
        FormClosing+=(s,e)=>{if(!exiting && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        FormClosed+=(s,e)=>{timer.Stop();signalTimer.Stop();tray.Visible=false;tray.Dispose();lock(gate){if(writer!=null){writer.Dispose();writer=null;}}};
        signalTimer.Interval=500;signalTimer.Tick+=(s,e)=>{if(showEvent.WaitOne(0)){Show();WindowState=FormWindowState.Normal;Activate();}};
        timer.Interval=2000;timer.Tick+=(s,e)=>Poll();Shown+=(s,e)=>{signalTimer.Start();timer.Start();Poll();};
    }
    private static double UnixNow(){return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0;}
    private List<Sensor> GetSensors() {
        var result=new Dictionary<string,Sensor>();
        foreach(var pair in new[]{new[]{"list_temperatures","temperatures"},new[]{"list_fans","fans"},new[]{"list_hardware_sensors","sensors"}}) {
            Dictionary<string,object> data; try{data=api.Call(pair[0]);}catch(InvalidOperationException){continue;} if(data==null || !data.ContainsKey(pair[1]))continue;
            foreach(var item in (System.Collections.IEnumerable)data[pair[1]]) {
                var d=(Dictionary<string,object>)item;
                if(!d.ContainsKey("value") || d["value"]==null)continue;
                string id=Convert.ToString(d["id"]); if(result.ContainsKey(id))continue;
                double value;try{value=Convert.ToDouble(d["value"]);}catch{continue;}
                if(double.IsNaN(value)||double.IsInfinity(value))continue;
                result[id]=new Sensor {Id=id,Name=Convert.ToString(d["name"]),Origin=Convert.ToString(d["origin"]),Type=Convert.ToString(d["type"]),Unit=Convert.ToString(d["unit"]),Value=value};
            }
        }
        if(result.Count==0)throw new Exception("No usable sensors. Check Fan Control MCP."); return result.Values.ToList();
    }
    private void Poll() {
        if(Interlocked.Exchange(ref busy,1)!=0)return;
        bool save=recording;
        ThreadPool.QueueUserWorkItem(_=>{
            try{
                if(!connected){api.Connect();connected=true;}
                var samples=GetSensors(); double time=UnixNow();
                if(save) lock(gate){
            bool first=writer==null;
            if(first)writer=new StreamWriter(current,true,new UTF8Encoding(false)){AutoFlush=true};
                    var values=new Dictionary<string,double>();
                    foreach(var x in samples)values[x.Id]=x.Value;
                    var row=new Dictionary<string,object>{{"time",time},{"values",values}};
                    var newSensors=samples.Where(x=>writtenIds.Add(x.Id)).ToList();
                    if(newSensors.Count>0)row["meta"]=newSensors.Select(x=>new {id=x.Id,name=x.Name,origin=x.Origin,type=x.Type,unit=x.Unit}).ToArray();
                    writer.WriteLine(json.Serialize(row));
                }
                if(!IsDisposed && IsHandleCreated)BeginInvoke((Action)(()=>Apply(samples,time)));
            }catch(Exception ex){
                connected=false;
                if(!IsDisposed && IsHandleCreated)try{BeginInvoke((Action)(()=>{status.Text="Connection error: "+ex.Message;tray.Text="Temp Monitor · connection error";}));}catch{}
            }finally{Interlocked.Exchange(ref busy,0);}
        });
    }
    private void Apply(List<Sensor> samples,double time) {
        foreach(var x in samples){
            Sensor s;
            if(!live.TryGetValue(x.Id,out s)){s=x;live[x.Id]=s;}
            s.Value=x.Value;s.Min=Math.Min(s.Min,x.Value);s.Max=Math.Max(s.Max,x.Value);
            s.Append(time,x.Value);
        }
        if(liveView){
            if(nodes.Count<live.Count){
                BuildTree();
                if(selected.Count==0 && selector.Items.Count==0) {
                    Defaults();
                }
            }
            tree.Invalidate();UpdatePlot(false);
        }
        if(DateTime.Now>until)status.Text=(liveView?"Live":"Reviewing "+sessions.Text)+" · "+(recording?"Recording":"Recording paused")+" · "+live.Count+" sensors · "+DateTime.Now.ToString("HH:mm:ss");
        tray.Text="Temp Monitor · "+(recording?"recording":"paused")+" · "+(timer.Interval/1000)+" s";
    }
    private static string Format(Sensor x,double value) {
        if(double.IsInfinity(value))return "—";
        return value.ToString("0.#")+" "+x.Unit;
    }
    private void BuildTree() {
        string old=tree.SelectedNode!=null && tree.SelectedNode.Tag is Sensor?((Sensor)tree.SelectedNode.Tag).Id:null;
        var expanded=new HashSet<string>();
        foreach(TreeNode root in tree.Nodes) {
            if(root.IsExpanded)expanded.Add(root.Text);
            foreach(TreeNode child in root.Nodes)if(child.IsExpanded)expanded.Add(root.Text+"/"+child.Text);
        }
        bool first=nodes.Count==0;
        tree.BeginUpdate();tree.Nodes.Clear();nodes.Clear();
        foreach(var group in shown.Values.OrderBy(x=>x.Origin).ThenBy(x=>x.Type).ThenBy(x=>x.Name).GroupBy(x=>x.Origin)) {
            var root=tree.Nodes.Add(group.Key);
            foreach(var kind in group.GroupBy(x=>x.Type)) {
                string title=kind.Key;
                switch(title) {
                    case "Temperature":title="Temperatures";break;
                    case "RPM":case "Fan":title="Fans";break;
                    case "Voltage":title="Voltages";break;
                    case "UsagePercent":title="Utilization";break;
                    case "Frequency":title="Clocks";break;
                }
                var branch=root.Nodes.Add(title);
                foreach(var sensor in kind) {
                    var node=branch.Nodes.Add(sensor.Name);node.Tag=sensor;nodes[sensor.Id]=node;
                    if(sensor.Id==old)tree.SelectedNode=node;
                }
                if((first && title=="Temperatures") || expanded.Contains(group.Key+"/"+title))branch.Expand();
            }
            if(first || expanded.Contains(group.Key))root.Expand();
        }
        tree.EndUpdate();
    }
    private void DrawNode(object sender,DrawTreeNodeEventArgs e) {
        var g=e.Graphics;var n=e.Node;
        int w=tree.ClientSize.Width, col=Math.Max(65,(int)(w*.15));
        bool sel=(e.State & TreeNodeStates.Selected)!=0;
        Color bg=sel?Color.FromArgb(207,227,245):(n.Index%2==0?Color.White:Color.FromArgb(245,247,249));
        using(var brush=new SolidBrush(bg))g.FillRectangle(brush,0,e.Bounds.Top,w,e.Bounds.Height);
        int y=e.Bounds.Top+Math.Max(0,(e.Bounds.Height-Font.Height)/2);
        int x=n.Bounds.Left;
        var color=SystemColors.ControlText;
        if(n.Nodes.Count>0) {
            using(var pen=new Pen(Color.Gray)){
                int bx=Math.Max(2,x-15),by=e.Bounds.Top+7;
                g.DrawRectangle(pen,bx,by,10,10);g.DrawLine(pen,bx+2,by+5,bx+8,by+5);
                if(!n.IsExpanded)g.DrawLine(pen,bx+5,by+2,bx+5,by+8);
            }
        }
        var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g,n.Text,Font,new Rectangle(x,y,Math.Max(1,w-3*col-x-4),Font.Height+3),color,flags);
        var sensor=n.Tag as Sensor;
        if(sensor!=null) {
            string[] vals={Format(sensor,sensor.Value),Format(sensor,sensor.Min),Format(sensor,sensor.Max)};
            for(int i=0;i<3;i++)TextRenderer.DrawText(g,vals[i],Font,new Rectangle(w-(3-i)*col,y,col-3,Font.Height+3),color,flags);
        }
    }
    private void AddSelected() {
        if(tree.SelectedNode!=null && tree.SelectedNode.Tag is Sensor)AddSensor((Sensor)tree.SelectedNode.Tag);
        else Notice("Expand a group and select a sensor with a numeric reading");
    }
    private void AddSensor(Sensor sensor) {
        if(selected.Contains(sensor.Id)){selector.SetItemChecked(selected.IndexOf(sensor.Id),true);UpdatePlot(true);Notice("Showing "+sensor.Name);return;}
        if(selected.Count>0 && shown.ContainsKey(selected[0]) && shown[selected[0]].Unit!=sensor.Unit) {
            selected.Clear();
        }
        selected.Add(sensor.Id); RefreshSelector();UpdatePlot(true);Notice("Showing "+sensor.Name+" · "+sensor.Unit);
    }
    private void RefreshSelector() {
        updating=true;selector.Items.Clear();
        selected.RemoveAll(id=>!shown.ContainsKey(id));
        foreach(var id in selected) {
            var x=shown[id];selector.Items.Add(x.Origin+" · "+x.Name,true);
        }
        updating=false;
    }
    private void UpdatePlot(bool reset) {
        if(updating)return;
        var visible=new List<Sensor>();
        for(int i=0;i<selected.Count;i++)if(selector.GetItemChecked(i) && shown.ContainsKey(selected[i]))visible.Add(shown[selected[i]]);
        plot.Series=visible;
        plot.slots=visible.Select(s=>selected.IndexOf(s.Id)).ToArray();
        string key=string.Join("|",visible.Select(s=>s.Id+"@"+selected.IndexOf(s.Id)));
        if(key!=legendKey){
            legendKey=key;legend.SuspendLayout();
            while(legend.Controls.Count>0)legend.Controls[0].Dispose();
            for(int i=0;i<visible.Count;i++){
                var s=visible[i];
                legend.Controls.Add(new Label{AutoSize=true,Text="━━  "+Plot.Caption(s)+" ("+s.Unit+")",ForeColor=Plot.Colors[plot.slots[i]%Plot.Colors.Length],UseMnemonic=false,Margin=new Padding(3,4,10,5)});
            }
            legend.ResumeLayout();
        }
        if(reset)plot.Follow=true;
        if(plot.Follow && visible.Count>0) {
            double start=double.PositiveInfinity,end=double.NegativeInfinity;
            foreach(var sensor in visible){
                var points=sensor.Points;
                if(points.Count==0)continue;
                start=Math.Min(start,points[0].Time);end=Math.Max(end,points[points.Count-1].Time);
            }
            if(start<=end){
                plot.RightTime=end+1;plot.LeftTime=liveView?Math.Max(start,end-900):start;
                if(plot.RightTime-plot.LeftTime<4)plot.LeftTime=plot.RightTime-4;
            }
        }
        plot.Invalidate();
    }
    private void LoadSession() {
        if(sessions.SelectedIndex==0) {
            liveView=true;shown=live;BuildTree();RefreshSelector();plot.ResetView();UpdatePlot(true);return;
        }
        string label=Convert.ToString(sessions.SelectedItem);
        if(!sessionFiles.ContainsKey(label))return;
        string file=sessionFiles[label];liveView=false;
        status.Text="Loading "+label; sessions.Enabled=false;
        ThreadPool.QueueUserWorkItem(_=>{
            try{
                var loaded=new Dictionary<string,Sensor>();
                if(file.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)) {
                    loaded["legacy/cpu"]=new Sensor {Id="legacy/cpu",Name="CPU",Origin="Legacy session",Type="Temperature",Unit="°C"};
                    loaded["legacy/gpu"]=new Sensor {Id="legacy/gpu",Name="GPU",Origin="Legacy session",Type="Temperature",Unit="°C"};
                    using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                    using(var reader=new StreamReader(fs)) {
                        var header=CsvFields(reader.ReadLine()??"");
                        int ti=header.IndexOf("Timestamp"),ci=header.IndexOf("CpuC"),gi=header.IndexOf("GpuC");
                        string line;
                        while((line=reader.ReadLine())!=null) {
                            try {
                                var f=CsvFields(line);
                                double t=DateTimeOffset.Parse(f[ti]).ToUnixTimeMilliseconds()/1000.0;
                                foreach(var pair in new[]{new[]{"legacy/cpu",f[ci]},new[]{"legacy/gpu",f[gi]}}) {
                                    double v=double.Parse(pair[1],System.Globalization.CultureInfo.InvariantCulture);
                                    var x=loaded[pair[0]];x.Value=v;x.Min=Math.Min(x.Min,v);x.Max=Math.Max(x.Max,v);x.Points.Add(new Sample(t,v));
                                }
                            }catch{}
                        }
                    }
                } else using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var reader=new StreamReader(fs)) {
                    string line;
                    while((line=reader.ReadLine())!=null) {
                        Dictionary<string,object> row;
                        try{row=json.Deserialize<Dictionary<string,object>>(line);}catch{continue;}
                        if(row.ContainsKey("meta"))foreach(var item in (System.Collections.IEnumerable)row["meta"]) {
                            var d=(Dictionary<string,object>)item;
                            string id=Convert.ToString(d["id"]);
                            if(!loaded.ContainsKey(id))loaded[id]=new Sensor {Id=id,Name=Convert.ToString(d["name"]),Origin=Convert.ToString(d["origin"]),Type=Convert.ToString(d["type"]),Unit=Convert.ToString(d["unit"])};
                        }
                        double t=Convert.ToDouble(row["time"]);
                        foreach(var kv in (Dictionary<string,object>)row["values"]) {
                            Sensor x;if(!loaded.TryGetValue(kv.Key,out x))continue;
                            double v=Convert.ToDouble(kv.Value);x.Value=v;x.Min=Math.Min(x.Min,v);x.Max=Math.Max(x.Max,v);x.Points.Add(new Sample(t,v));
                        }
                    }
                }
                if(!IsDisposed)BeginInvoke((Action)(()=>{
                    shown=loaded;BuildTree();RefreshSelector();if(selected.Count==0)Defaults();UpdatePlot(true);
                    sessions.Enabled=true;status.Text="Reviewing "+label;
                }));
            }catch(Exception ex){
                if(!IsDisposed)BeginInvoke((Action)(()=>{sessions.Enabled=true;status.Text="History error: "+ex.Message;}));
            }
        });
    }
    private static List<string> CsvFields(string line) {
        var fields=new List<string>();var b=new StringBuilder();bool quoted=false;
        for(int i=0;i<line.Length;i++) {
            char c=line[i];
            if(c=='"') {
                if(quoted && i+1<line.Length && line[i+1]=='"'){b.Append('"');i++;}
                else quoted=!quoted;
            } else if(c==',' && !quoted){fields.Add(b.ToString());b.Length=0;}
            else b.Append(c);
        }
        fields.Add(b.ToString());return fields;
    }
    public string ValidateSensors() { api.Connect();
        var samples=GetSensors();
        Apply(samples,UnixNow());Apply(samples,UnixNow()+2);
        return "dashboard sensors "+samples.Count+", graph series "+plot.Series.Count;
    }
    protected override void OnFormClosed(FormClosedEventArgs e) {
        base.OnFormClosed(e);
    }
    public static void Run() {
        bool created;
        using(var mutex=new Mutex(true,@"Local\TempMonitorDesktop",out created)) {
            if(!created) {
                try{using(var ev=EventWaitHandle.OpenExisting(@"Local\TempMonitorDesktopShow"))ev.Set();}catch{}
                return;
            }
            using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\TempMonitorDesktopShow"))
            using(var form=new Dashboard(mutex,ev))Application.Run(form);
            mutex.ReleaseMutex();
        }
    }
}
public static class Program {
    [DllImport("user32.dll")]private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [STAThread] public static void Main(string[] args) {
        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            if(args.Length>0 && args[0]=="--validate") {
                var api=new Api();api.Connect();
                
                using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\TempMonitorValidate"))
                using(var mutex=new Mutex(false))
                using(var form=new Dashboard(mutex,ev)) {
                    string result=form.ValidateSensors();
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"validation.txt"),"OK: "+result);
                }
                return;
            }
            Dashboard.Run();
        }catch(Exception ex){
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"startup-error.log"),ex.ToString());
            if(args.Length==0)MessageBox.Show(ex.Message,"Temp Monitor");
        }
    }
}

