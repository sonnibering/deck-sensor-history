using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Diagnostics;
using System.Collections.Generic;



partial class App {
 static readonly string[] Names={"CPU load","CPU package","CPU power","CPU frequency","GPU load","GPU temperature","GPU power","GPU fan 1","RAM usage","DIMM 1","DIMM 2","Chassis fan"};
 static readonly string[] Units={"%","°C"," W"," MHz","%","°C"," W"," RPM","%","°C","°C"," RPM"};
 static readonly string[] Tones={"#67E8AF","#66B9FF","#FF8590","#A6DDED"};
 static readonly int[] Ranges={10,60,360,1440,10080,10};
 DateTime? previousEnd;
 static readonly string HistoryDir=Logs.Folder;
 static string GraphSignal(int n){return @"Local\"+Product+"Graph"+n;}
 static string Tone(int n){return Tones[n==11?3:n/4];}
 const int Count=12;
 int metric=0,span=0,serial;
 readonly List<int[]> recent=new List<int[]>();
 int[] valuesNow=Enumerable.Repeat(-1,12).ToArray();
 readonly Button[] sensors=new Button[Count], periods=new Button[Ranges.Length];
 readonly TextBlock[] levels=new TextBlock[Count];
 readonly Canvas[] minis=new Canvas[Count];
 readonly EventWaitHandle[] signals=new EventWaitHandle[12];
 readonly RegisteredWaitHandle[] subscriptions=new RegisteredWaitHandle[12];
 DateTime sampleAt,chartEnd;

 Point[] shown=new Point[0];

 void InitSignals(){
   for(int i=0;i<12;i++){
     int n=i;
     signals[i]=new EventWaitHandle(false,EventResetMode.AutoReset,GraphSignal(n));
     subscriptions[i]=ThreadPool.RegisterWaitForSingleObject(signals[i],delegate(object state,bool timeout){
       if(!w.Dispatcher.HasShutdownStarted)w.Dispatcher.BeginInvoke(new Action(()=>ShowGraph(n)));
     },null,Timeout.Infinite,false);
   }
 }
 void EndPanel(){
    serial++;
    for(int i=0;i<12;i++){if(subscriptions[i]!=null)subscriptions[i].Unregister(null);if(signals[i]!=null)signals[i].Dispose();}
    Logs.Close();
 }
 Logs.ChartCache chart=new Logs.ChartCache();
 bool suspended;
 bool VisiblePanel(){return w.IsVisible&&w.WindowState!=WindowState.Minimized;}
 void ReleaseHistory(){
    serial++;
    chart=new Logs.ChartCache();
    shown=new Point[0];
    Get<Canvas>("Detail").Children.Clear();
    foreach(var mini in minis)mini.Children.Clear();
 }
 void PanelVisibility(bool visible){
    if(!visible){
        if(!suspended)ReleaseHistory();
        suspended=true;
    }else if(suspended){
        suspended=false;
        if(sampleAt!=default(DateTime))DisplaySample(true);
    }
 }
 void ShowGraph(int n){
    metric=n;
    bool refresh=!suspended;
    if(loaded)ShowWindow();else PanelVisibility(true);
    // Restoring the viewer already refreshed the selected metric.
    if(refresh)RefreshPanel(true);
 }
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 void SetupPanel(bool check){
   if(!check)previousEnd=Logs.PreviousEnd();
   w.IsVisibleChanged+=delegate{if(loaded)PanelVisibility(VisiblePanel());};
   w.StateChanged+=delegate{if(loaded)PanelVisibility(VisiblePanel());};

   Wire("OpenFolder",delegate{Directory.CreateDirectory(HistoryDir);Process.Start("explorer.exe","\""+HistoryDir+"\"");});
   var grid=Get<Panel>("Tiles");
   w.SourceInitialized+=delegate{
     try{int on=1;DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(w).Handle,20,ref on,4);}catch{}
   };
   for(int i=0;i<Count;i++){
     int n=i;
     var canvas=minis[i]=new Canvas{Width=208,Height=79,ClipToBounds=true,IsHitTestVisible=false};
     var label=new TextBlock{Text=Names[i],Foreground=Ink(Tone(i)),FontSize=14,FontWeight=FontWeights.SemiBold};
     var val=levels[i]=new TextBlock{FontSize=25,FontWeight=FontWeights.SemiBold,Foreground=Ink("#F6FAFF")};
     var stack=new StackPanel{Margin=new Thickness(13,7,0,0),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left};
     stack.Children.Add(label);stack.Children.Add(val);
     var content=new Grid();
     content.Children.Add(new Viewbox{Child=canvas,Stretch=Stretch.Fill});content.Children.Add(stack);
     var btn=sensors[i]=new Button{Content=content,Margin=new Thickness(4),Height=87,Padding=new Thickness(0),ClipToBounds=true,
        ToolTip=(n==7?"GPU fan 1 speed or NVIDIA target":n==3?"Windows aggregate frequency":Names[n])+"   /   Show history"};
     System.Windows.Automation.AutomationProperties.SetName(btn,Names[i]+" history");
     btn.SizeChanged+=delegate{content.Width=Math.Max(1,btn.ActualWidth-4);content.Height=Math.Max(1,btn.ActualHeight-4);};
     btn.Click+=delegate{metric=n;RefreshPanel(true);};
     grid.Children.Add(btn);
   }
   for(int i=0;i<Ranges.Length;i++){
      int j=i;var b=periods[i]=new Button{Content=new[]{"10 min","1 hour","6 hours","24 h","7 days","Previous session"}[i],Padding=new Thickness(9,5,9,5),Margin=new Thickness(5,0,0,0)};
      if(j==5){
          b.IsEnabled=previousEnd.HasValue;
          b.ToolTip=previousEnd.HasValue?"Last 10 minutes before this launch. Ends "+previousEnd.Value.ToLocalTime().ToString("g"):"Available after the next launch with recorded data.";
          ToolTipService.SetShowOnDisabled(b,true);
      }
      b.Click+=delegate{span=j;RefreshPanel(true);};Get<Panel>("Ranges").Children.Add(b);
   }
   var c=Get<Canvas>("Detail");
   c.MouseMove+=(s,e)=>InspectAt((e.GetPosition(c).X-52)/847);
   c.MouseLeave+=delegate{var old=c.Children.OfType<Line>().FirstOrDefault(z=>z.Tag as string=="cursor");if(old!=null)c.Children.Remove(old);Txt("Hover").Text="Move across the trace to inspect a reading.";};
 }
 void CheckDisplay(){
   RefreshPanel(true);
   var path=minis[0].Children[0];
   RefreshPanel(false);
   if(minis[0].Children[0]!=path)throw new Exception("Mini trace reuse");
   recent.Clear();RefreshPanel(false);
   if(minis[0].Children.Count!=0)throw new Exception("Stale mini trace");
   recent.Add(valuesNow);
   var oldChart=chart;
   shown=new[]{new Point(1,42)};
   int oldRequest=serial;
   PanelVisibility(false);
   if(!suspended||oldChart==chart||serial==oldRequest||shown.Length!=0||Get<Canvas>("Detail").Children.Count!=0)
       throw new Exception("Chart retirement");
   // Hidden startup can precede the first sample. The initial key press
   // must restore the latest values without waiting for another timer tick.
   sampleAt=DateTime.UtcNow;
   PanelVisibility(true);
   if(suspended||serial!=oldRequest+2||minis[0].Children.Count!=3)
       throw new Exception("First tray restore");
 }
 void InspectAt(double x){
   if(shown.Length==0)return;
   var c=Get<Canvas>("Detail");var prior=c.Children.OfType<Line>().FirstOrDefault(z=>z.Tag as string=="cursor");
   if(prior!=null)c.Children.Remove(prior);
   if(x>=0&&x<=1)c.Children.Add(new Line{X1=52+847*x,X2=52+847*x,Y1=8,Y2=161,Tag="cursor",Stroke=Ink("#A2C0D8"),StrokeThickness=1,IsHitTestVisible=false});
   Point point=shown.OrderBy(p=>Math.Abs(x-p.X)).First();
   var time=chartEnd.AddMinutes((point.X-1)*Ranges[span]).ToLocalTime();
   Txt("Hover").Text=point.Y<0||Math.Abs(x-point.X)>Math.Max(.007,.075/Ranges[span])?"No sample here":time.ToString("ddd d MMM   HH:mm:ss")+"     "+point.Y+Units[metric];
 }
 static void Trace(Canvas c,Point[] pts,double left,double bottom,double width,double height,double max,string tone,bool tiny){
   var line=new StreamGeometry();var area=new StreamGeometry();var ends=new GeometryGroup();
   bool run=false;Point end=new Point();int valid=0;
   using(var l=line.Open())using(var a=area.Open()){
     foreach(var p in pts){
       if(p.Y<0){if(run)a.LineTo(new Point(end.X,bottom),true,false);run=false;continue;}
       var q=new Point(left+p.X*width,bottom-p.Y/max*height);
       if(!run){l.BeginFigure(q,false,false);a.BeginFigure(new Point(q.X,bottom),true,true);if(!tiny)ends.Children.Add(new EllipseGeometry(q,1.8,1.8));}
       else l.LineTo(q,true,false);
       a.LineTo(q,true,false);run=true;end=q;valid++;
     }
     if(run)a.LineTo(new Point(end.X,bottom),true,false);
   }
   if(valid==0){if(tiny)c.Children.Clear();return;}
   ends.Children.Add(new EllipseGeometry(end,tiny?2:3,tiny?2:3));
   line.Freeze();area.Freeze();ends.Freeze();
   if(tiny&&c.Children.Count==3){
      ((System.Windows.Shapes.Path)c.Children[0]).Data=area;
      ((System.Windows.Shapes.Path)c.Children[1]).Data=line;
      ((System.Windows.Shapes.Path)c.Children[2]).Data=ends;
      return;
   }
   var color=Ink(tone);
   var fill=new LinearGradientBrush(color.Color,Color.FromArgb(0,color.Color.R,color.Color.G,color.Color.B),90){Opacity=tiny?.46:.26};
   c.Children.Add(new System.Windows.Shapes.Path{Data=area,Fill=fill});
   c.Children.Add(new System.Windows.Shapes.Path{Data=line,Stroke=color,StrokeThickness=tiny?1.6:2,StrokeLineJoin=PenLineJoin.Round});
   c.Children.Add(new System.Windows.Shapes.Path{Data=ends,Fill=color});
 }
 async void RefreshPanel(bool selection){
   if(loaded&&!VisiblePanel())return;
   int index=metric,window=Ranges[span];
   for(int i=0;i<Count;i++){
     var brush=Tone(i);levels[i].Text=Val(valuesNow[i],Units[i]);
     if(selection){
        sensors[i].BorderBrush=Ink(i==index?brush:"#596888A7");
        var surface=new LinearGradientBrush(Ink(i==index?"#CC25516A":"#8A243B50").Color,Ink("#DC091522").Color,75);
        surface.GradientStops.Add(new GradientStop(Ink(i==index?"#C4123547":"#A4102031").Color,.54));surface.Freeze();
        sensors[i].Background=surface;
     }
     var c=minis[i];
     var points=recent.Select((v,k)=>new Point(1-(recent.Count-1-k)/59.0,v[i])).ToArray();
     double limit=Math.Max(1,points.Length==0?1:points.Max(p=>p.Y)*1.12);
     if(Units[i]=="%")limit=100;
     Trace(c,points,4,77,200,25,limit,brush,true);
   }
   if(selection)for(int i=0;i<Ranges.Length;i++)Mark(periods[i],i==span);
   bool previous=span==5&&previousEnd.HasValue;
   Txt("Metric").Text=previous?Names[index]:Names[index]+"   /   "+Val(valuesNow[index],Units[index]);
   var plot=Get<Canvas>("Detail");
   if(selection){plot.Children.Clear();shown=new Point[0];Txt("Stats").Text="Reading local history…";Txt("Hover").Text="Move across the trace to inspect a reading.";}
   if(!selection&&shown.Length>0&&previous)return;
   int id=++serial;
   var now=previous?previousEnd.Value:DateTime.UtcNow;
   var reader=chart;
   Point[] pointsRead;
   try{pointsRead=loaded?await Task.Run(()=>reader.Series(index,window,847,now)):new Point[0];}
   catch{if(id==serial)Txt("Stats").Text="Could not read the log. Check Open logs.";return;}
   if(id!=serial)return;
   shown=pointsRead;chartEnd=now;
   var valid=shown.Where(p=>p.Y>=0).ToArray();
   plot.Children.Clear();
   Action<double,double,string> label=(x,y,t)=>{var l=new TextBlock{Text=t,Foreground=Ink("#ADC3D9"),FontSize=12};Canvas.SetLeft(l,x);Canvas.SetTop(l,y);plot.Children.Add(l);};
   if(valid.Length==0){
      Txt("Stats").Text="No readings in this range. Select another period or check the source.";
      label(360,82,"Waiting for a recorded sample");return;
   }
   var hi=valid.Max(p=>p.Y);var lo=valid.Min(p=>p.Y);
   string unit=Units[index];
   Txt("Stats").Text=(previous?"Previous 10 min ending "+now.ToLocalTime().ToString("g")+"     /     ":"")+"Low   "+lo+unit+"       High   "+hi+unit+"       Peak at   "+now.AddMinutes((valid.First(p=>p.Y==hi).X-1)*window).ToLocalTime().ToString("ddd d MMM, HH:mm:ss");
   double step=hi<20?1:hi<200?5:hi<1000?25:100;
   double ceiling=unit=="%"?100:Math.Max(step*4,4*step*Math.Ceiling(hi*1.08/(step*4)));
   for(int i=0;i<=4;i++){
      double y=160-36*i;
      plot.Children.Add(new Line{X1=52,Y1=y,X2=900,Y2=y,Stroke=Ink("#21374B"),StrokeThickness=1});
      label(5,y-9,(ceiling*i/4).ToString("0"));
      label(52+i*847/4-(i==4?28:12),168,i==4&&!previous?"Now":now.AddMinutes(-window*(4-i)/4.0).ToLocalTime().ToString(window>1440?"ddd HH:mm":"HH:mm"));
   }
   Trace(plot,shown,52,160,847,144,ceiling,Tone(index),false);
 }
}
