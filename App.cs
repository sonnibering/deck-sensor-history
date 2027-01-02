using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
[assembly: AssemblyTitle("Deck Sensor History")]
[assembly: AssemblyCompany("CyberDad")]
[assembly: AssemblyVersion("0.2.0.0")]

partial class App {
    const string Product="DeckSensorHistory";
    const string Title="Deck Sensor History";
    internal static string DataFolder { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Product);} }
    Window w;
    bool loaded;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    Forms.NotifyIcon tray;
    System.Drawing.Icon icon;
    T Get<T>(string name) where T:class{return (T)w.FindName(name);}
    TextBlock Txt(string name){return Get<TextBlock>(name);}
    static SolidColorBrush Ink(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    static string Val(int n,string unit){return n<0?"—":n+unit;}
    static void Mark(Button b,bool active){
        b.Background=Ink(active?"#CE14494A":"#8F1D3045");b.BorderBrush=Ink(active?"#67E0C5":"#505F7990");
        b.Foreground=Ink(active?"#8AF1D7":"#D7E1EE");
    }
    void Wire(string name,Action action){
        Get<Button>(name).Click+=delegate{try{action();}catch(Exception e){MessageBox.Show(w,e.Message,Title);}};
    }
    void ShowWindow(){
        w.ShowInTaskbar=true;w.ShowActivated=true;w.Opacity=1;
        if(!w.IsVisible)w.Show();
        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        w.Activate();
    }
    string sampleInfo;
    void DisplaySample(bool selection){
        Txt("Pulse").Text="Sample  "+sampleAt.ToLocalTime().ToString("HH:mm:ss")+"     /     "+sampleInfo;
        Txt("SourceInfo").Text=valuesNow.Count(x=>x>=0)+" of 12 reporting    /    A dash means unavailable";
        RefreshPanel(selection);
    }
    void Tick(){
        valuesNow=Sensors.TileValues();
        OptionalSensors.AddAvailable(valuesNow);
        var now=DateTime.UtcNow;
        if((now-sampleAt).TotalSeconds>7)recent.Clear();
        recent.Add(valuesNow);
        if(recent.Count>60)recent.RemoveAt(0);
        bool first=sampleAt==default(DateTime);
        sampleAt=now;
        Logs.Append(valuesNow);
        string info=Logs.Status=="History saved locally"?Logs.LastFlush:Logs.Status;
        if(chart.ReadError)info+="   /   Some history is unavailable";
        if(LogRetention.Deferred)info+="   /   Cleanup pending";
        try{
            Directory.CreateDirectory(DataFolder);
            string feed=Path.Combine(DataFolder,"live.csv");
            File.WriteAllText(feed+".tmp",String.Join(",",valuesNow.Select(x=>x.ToString(CultureInfo.InvariantCulture))),Encoding.ASCII);
            if(File.Exists(feed))File.Replace(feed+".tmp",feed,null);else File.Move(feed+".tmp",feed);
        }catch(IOException){info+="   /   Feed busy";}catch(UnauthorizedAccessException){info+="   /   Feed unavailable";}
        sampleInfo=info;
        if(VisiblePanel())DisplaySample(first);
    }
    void Setup(bool check){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            w=(Window)XamlReader.Load(stream);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Icon.ico")){
            icon=new System.Drawing.Icon(stream,32,32);
            w.Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            Get<Image>("Logo").Source=w.Icon;
        }
        SetupPanel(check);

        Wire("Sources",delegate{
            MessageBox.Show(w,"Windows supplies CPU and memory usage. Power and clock counters depend on your PC. Supported NVIDIA drivers supply GPU metrics for the first adapter.\n\nFor CPU temperature and additional sensors, optionally run Libre Hardware Monitor with its local WMI provider. Only recognized sensor names are shown. Some machines have no DIMM temperature or fan sensor. A dash means no valid reading.\n\nFiles stay local for 28 UTC dates. Previous session shows the final 10 minutes before this launch. It becomes available after a restart with saved data.\n\nTo tray keeps recording. Close the window to stop.",Title+"  /  Sensor sources");
        });
        Wire("TrayButton",delegate{w.Hide();});
    }
    void Run(bool hidden){
        loaded=true;InitSignals();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Show "+Title,null,delegate{ShowWindow();});
        menu.Items.Add("Exit",null,delegate{w.Close();});
        tray=new Forms.NotifyIcon{Text=Title,Icon=icon,ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left){ShowWindow();}};
        w.Closed+=delegate{
            loaded=false;timer.Stop();tray.Visible=false;tray.Dispose();menu.Dispose();
            EndPanel();Sensors.Close();icon.Dispose();
        };
        if(hidden){w.Opacity=0;w.ShowInTaskbar=false;w.ShowActivated=false;}
        w.Loaded+=delegate{
            if(sampleAt!=default(DateTime))return;
            if(hidden)w.Hide();
            Tick();timer.Tick+=delegate{Tick();};timer.Start();
        };
        Application.Current.Run(w);
    }
    void Check(){
        OptionalSensors.Test();

        if(!String.Equals(HistoryDir,Path.Combine(DataFolder,"history")))throw new Exception("Path");
        valuesNow=Enumerable.Repeat(42,Count).ToArray();
        recent.Add(valuesNow);
        CheckDisplay();
        for(int i=0;i<Count;i++){
            PanelVisibility(false);
            ShowGraph(i);
            if(metric!=i||!Txt("Metric").Text.StartsWith(Names[i])||minis[i].Children.Count!=3)
                throw new Exception("Key restore");
        }
        var pane=(DockPanel)w.Content;
        pane.Background=w.Background;
        for(int i=0;i<1;i++){

            pane.Measure(new Size(996,785));pane.Arrange(new Rect(0,0,996,785));pane.UpdateLayout();
            if(Environment.GetEnvironmentVariable("RENDER_TEST")=="1"){
                var pic=new System.Windows.Media.Imaging.RenderTargetBitmap(996,785,96,96,PixelFormats.Pbgra32);
                pic.Render(pane);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pic));
                using(var f=File.Create("check"+i+".png"))png.Save(f);
            }
        }
        icon.Dispose();
    }
    [STAThread] public static int Main(string[] args){
        bool check=args.Length==1&&args[0]=="--check";
        bool hidden=args.Length==1&&args[0]=="--tray";
        int target=0;
        if(!check&&!hidden&&args.Length!=0&&(args.Length!=2||args[0]!="--graph"||!int.TryParse(args[1],out target)||target<0||target>=Count))return 2;
        using(var gate=new Mutex(false,@"Local\"+Product+(check?"Check":"Dashboard"))){
            bool owner;
            try{owner=gate.WaitOne(0);}catch(AbandonedMutexException){owner=true;}
            if(!owner){
                if(hidden)return 0;
                if(!check)for(int i=0;i<25;i++){
                    try{using(var signal=EventWaitHandle.OpenExisting(GraphSignal(target)))signal.Set();return 0;}
                    catch(WaitHandleCannotBeOpenedException){Thread.Sleep(100);}
                }
                return 3;
            }
            try{
                new Application();
                var app=new App{metric=target};
                app.Setup(check);
                if(check)app.Check();else app.Run(hidden);
                return 0;
            }catch(Exception e){
                if(check)Console.Error.WriteLine(e.GetBaseException().Message);
                else MessageBox.Show(e.Message,Title);
                return 1;
            }finally{gate.ReleaseMutex();}
        }
    }
}
