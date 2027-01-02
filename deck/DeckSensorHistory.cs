// Deck Sensor History Stream Deck plugin. Uses Elgato's native WebSocket interface.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]

internal static class DeckSensorHistory {
    const string Prefix="org.airflowcommunity.monitor.";
    static readonly string Feed=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DeckSensorHistory","live.csv");
    const int Window=48;
    static readonly string[] labels={"CPU LOAD","CPU TEMP","CPU PWR","CPU CLK","GPU LOAD","GPU TEMP","GPU PWR","GPU FAN","MEMORY","DIMM 1","DIMM 2","CHASSIS"};
    static readonly string[] units={"%","°C"," W"," MHz","%","°C"," W"," RPM","%","°C","°C"," RPM"};
    static readonly int[] tops={100,100,250,5800,100,90,320,2500,100,65,65,1800};
    static readonly int[] floors={0,25,0,0,0,25,0,0,0,20,20,0};
    static readonly List<int[]> history=new List<int[]>();
    static Dictionary<string,int> active=new Dictionary<string,int>();
    static DateTime lastWrite=DateTime.MinValue;
    internal static bool stale=true,dirty=true,delayed;
    static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=1024*1024};
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static string Key(int i){return Prefix+"sensor"+i.ToString(Inv);}
    static int[] Missing(){int[] r=new int[12];for(int i=0;i<12;i++)r[i]=-1;return r;}
    static void Push(int[] row){history.Add(row);if(history.Count>Window)history.RemoveAt(0);dirty=true;}
    static void CheckAge(DateTime now){
        if(stale)return;
        double age=(now-lastWrite).TotalSeconds;
        if(age>12||age< -2){
            stale=true;delayed=false;
            Push(Missing());
        }else if(delayed!=(age>6)){
            delayed=age>6;dirty=true;
        }
    }
    internal static void ReadFrame(string file,DateTime now){
        try{
            DateTime stamp=File.GetLastWriteTimeUtc(file);
            double age=(now-stamp).TotalSeconds;
            if(age>12||age< -2||(!stale&&stamp<lastWrite))return;
            if(lastWrite==stamp&&!stale)return;
            string line;
            using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(f.Length>8192)throw new IOException();
                using(var sr=new StreamReader(f,Encoding.UTF8,true)){
                    line=sr.ReadLine();
                    if(sr.ReadLine()!=null)throw new IOException();
                }
            }
            if(line==null)throw new IOException();
            string[] a=line.Split(',');
            if(a.Length!=12)throw new IOException();
            var row=Missing();
            for(int i=0;i<row.Length;i++){
                int n;
                if(!int.TryParse(a[i],NumberStyles.Integer,Inv,out n)||n< -1||n>100000)throw new IOException();
                row[i]=n;
            }
            if(!stale&&(stamp-lastWrite).TotalSeconds>9)Push(Missing());
            Push(row);lastWrite=stamp;stale=false;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        finally{CheckAge(now);}
    }
    static string Field(Dictionary<string,object> msg,string k){object o;return msg.TryGetValue(k,out o)?o as string:null;}
    static Color Tone(int i){return i<4?Color.FromArgb(28,190,146):i<8?Color.FromArgb(56,139,255):i<11?Color.FromArgb(182,105,244):Color.FromArgb(37,194,163);}
    static void Text(Graphics g,string value,int size,float y,Color color){
        using(var style=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
        using(var brush=new SolidBrush(color)){
            for(int pt=size;pt>=14;pt--){
                using(var font=new Font("Segoe UI",pt,FontStyle.Bold,GraphicsUnit.Pixel)){
                    if(g.MeasureString(value,font).Width>139&&pt>14)continue;
                    float h=pt*1.6f;
                    using(var shadow=new SolidBrush(Color.FromArgb(174,0,0,0)))g.DrawString(value,font,shadow,new RectangleF(0,y-h/2+2,144,h),style);
                    g.DrawString(value,font,brush,new RectangleF(0,y-h/2,144,h),style);return;
                }
            }
        }
    }
    internal static byte[] Draw(int index){
        using(var bmp=new Bitmap(144,144,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bmp)){
            g.Clear(Color.FromArgb(10,16,24));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            int current=history.Count==0?-1:history[history.Count-1][index];
            bool dim=stale||current<0;
            Color color=dim?Color.FromArgb(61,67,73):Tone(index);
            using(var wash=new LinearGradientBrush(new Point(0,42),new Point(0,144),Color.FromArgb(113,color),Color.FromArgb(215,color)))
            using(var pen=new Pen(color,3f)){
                float dx=144f/Window;
                for(int n=0;n<history.Count;n++){
                    int value=history[n][index]; if(value<0)continue;
                    float fraction=Math.Min(1,Math.Max(0,(value-floors[index])/(float)(tops[index]-floors[index])));
                    float x=dx*(Window-history.Count+n),y=141-fraction*101;
                    if(n==history.Count-1&&history.Count==1)x=0;
                    float w=history.Count==1?144:dx+0.25f;
                    g.FillRectangle(wash,x,y,w,144-y);
                    g.DrawLine(pen,x,y,x+w,y);
                }
            }
            Text(g,labels[index],20,27,dim?Color.FromArgb(135,144,155):Color.FromArgb(211,216,221));
            Text(g,dim?"—":current.ToString(Inv)+units[index],34,78,dim?Color.FromArgb(160,168,178):Color.White);
            if(dim)Text(g,stale?"OFFLINE":"N/A",17,119,Color.FromArgb(146,154,163));
            else if(delayed)Text(g,"DELAYED",17,119,Color.FromArgb(255,215,140));
            using(var buf=new MemoryStream()){bmp.Save(buf,ImageFormat.Png);return buf.ToArray();}
        }
    }
    static async Task Send(ClientWebSocket sock,object obj){
        byte[] raw=Encoding.UTF8.GetBytes(json.Serialize(obj));
        using(var timeout=new CancellationTokenSource(5000))await sock.SendAsync(new ArraySegment<byte>(raw),WebSocketMessageType.Text,true,timeout.Token).ConfigureAwait(false);
    }
    static async Task Run(string[] args){
        var flags=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i+1<args.Length;i+=2)flags[args[i]]=args[i+1];
        int port;
        if(!flags.ContainsKey("-port")||!int.TryParse(flags["-port"],out port)||port<1||port>65535||!flags.ContainsKey("-registerEvent")||flags["-registerEvent"]!="registerPlugin"||!flags.ContainsKey("-pluginUUID"))return;
        using(var socket=new ClientWebSocket()){
            socket.Options.Proxy=null;
            using(var cts=new CancellationTokenSource(8000))await socket.ConnectAsync(new Uri("ws://127.0.0.1:"+port.ToString(Inv)),cts.Token).ConfigureAwait(false);
            await Send(socket,new { @event=flags["-registerEvent"],uuid=flags["-pluginUUID"] }).ConfigureAwait(false);
            var buffer=new byte[32768];var message=new MemoryStream();
            Task<WebSocketReceiveResult> receive=null;
            // Serialize launches on this event loop. Keep only the most recent
            // pending key during the initial tray startup and rapid presses.
            Launch(-1);
            Stopwatch sinceLaunch=Stopwatch.StartNew();
            int pendingIndex=-1;
            string pendingContext=null;
            int delay=1200;
            var clock=Stopwatch.StartNew();
            long next=0;
            while(socket.State==WebSocketState.Open){
                if(receive==null)receive=socket.ReceiveAsync(new ArraySegment<byte>(buffer),CancellationToken.None);
                if(pendingIndex>=0&&sinceLaunch.ElapsedMilliseconds>=delay){
                    int shown;
                    if(active.TryGetValue(pendingContext,out shown)&&shown==pendingIndex){
                        if(!Launch(shown))
                            await Send(socket,new {@event="showAlert",context=pendingContext}).ConfigureAwait(false);
                        sinceLaunch.Restart();
                        delay=400;
                    }
                    pendingIndex=-1;
                }
                if(clock.ElapsedMilliseconds>=next){
                    next=clock.ElapsedMilliseconds+450;
                    ReadFrame(Feed,DateTime.UtcNow);
                    if(dirty&&active.Count>0){
                        var frames=new Dictionary<int,string>();
                        foreach(var kv in active){
                            if(!frames.ContainsKey(kv.Value))frames[kv.Value]="data:image/png;base64,"+Convert.ToBase64String(Draw(kv.Value));
                            await Send(socket,new {@event="setImage",context=kv.Key,payload=new {image=frames[kv.Value],target=0}}).ConfigureAwait(false);
                        }
                        dirty=false;
                    }
                }
                if(await Task.WhenAny(receive,Task.Delay(300)).ConfigureAwait(false)!=receive)continue;
                var r=await receive.ConfigureAwait(false);receive=null;
                if(r.MessageType==WebSocketMessageType.Close)break;
                if(r.MessageType!=WebSocketMessageType.Text||message.Length+r.Count>1024*1024)break;
                message.Write(buffer,0,r.Count);
                if(!r.EndOfMessage)continue;
                string context;
                int index=Message(Encoding.UTF8.GetString(message.ToArray()),out context);
                message.SetLength(0);
                if(index>=0){
                    pendingIndex=index;
                    pendingContext=context;
                }
            }
        }
    }

    // Only keys currently visible in the SDK can open a graph.
    internal static int Message(string raw,out string context){
        var msg=json.Deserialize<Dictionary<string,object>>(raw);
        context=Field(msg,"context");
        if(String.IsNullOrEmpty(context))return -1;
        string action=Field(msg,"action");
        int index=0;
        while(index<12&&Key(index)!=action)index++;
        if(index==12)return -1;
        int previous;
        switch(Field(msg,"event")){
            case "willAppear":
                active[context]=index;
                dirty=true;
                break;
            case "willDisappear":
                if(active.TryGetValue(context,out previous)&&previous==index)active.Remove(context);
                break;
            case "keyDown":
                if(active.TryGetValue(context,out previous)&&previous==index)return index;
                break;
        }
        return -1;
    }

    internal static ProcessStartInfo Dashboard(int index){
        if(index< -1||index>=12)throw new ArgumentOutOfRangeException("index");
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        string path=Path.Combine(folder,"SensorHistory.exe");
        string args=index==-1?"--tray":"--graph "+index.ToString(Inv);
        return new ProcessStartInfo(path,args){WorkingDirectory=folder,UseShellExecute=false};
    }

    static bool Launch(int index){
        try{
            var info=Dashboard(index);
            if(!File.Exists(info.FileName))return false;
            using(var child=Process.Start(info))return child!=null;
        }catch(System.ComponentModel.Win32Exception){return false;}
         catch(IOException){return false;}
         catch(UnauthorizedAccessException){return false;}
    }

    static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="--assets"){
                for(int i=0;i<12;i++)File.WriteAllBytes("sensor"+i+"@2x.png",Draw(i));
                return 0;
            }
            Run(args).GetAwaiter().GetResult();
            return 0;
        }catch{return 1;}
    }
}
