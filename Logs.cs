using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;

// Local, daily, append-only files. No process names or window titles.
internal static class Logs {
    internal static readonly string Folder=Path.Combine(App.DataFolder,"history");
    internal const string Header="utc_ms,cpu_pct,cpu_c,cpu_w,cpu_mhz,gpu_pct,gpu_c,gpu_w,gpu_rpm,ram_pct,dimm1_c,dimm2_c,chassis_rpm";
    const int Channels=12, Cadence=3000;
    const long DayMs=86400000L;
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static long Now(){return (DateTime.UtcNow.Ticks-Epoch.Ticks)/TimeSpan.TicksPerMillisecond;}
    static string FileFor(long day){return Path.Combine(Folder,Epoch.AddDays(day).ToString("yyyy-MM-dd",Inv)+".csv");}
    static readonly object Output=new object();
    static FileStream writer;
    static long currentDay;
    static Timer sync;
    static bool dirty;
    static volatile string status="Waiting for readings";
    public static volatile string LastFlush="First save pending";
    public static string Status {get{return status;}}

    static void WriteLine(string line){
        byte[] bytes=Encoding.ASCII.GetBytes(line+"\r\n");
        writer.Write(bytes,0,bytes.Length);
        writer.Flush(false); // Immediately visible to concurrent chart readers.
        dirty=true;
    }
    static void Release(){
        if(sync!=null){sync.Dispose();sync=null;}
        if(writer!=null){
            try{if(dirty)writer.Flush(true);}
            finally{var file=writer;writer=null;dirty=false;file.Dispose();}
        }
    }
    static void Failed(){
        try{Release();}catch(IOException){}catch(UnauthorizedAccessException){}
        status="History write failed. Retrying on next sample.";
    }
    static void FlushDisk(object unused){
        lock(Output){
            if(writer==null || !dirty)return;
            try{writer.Flush(true);dirty=false;LastFlush="Saved at "+DateTime.Now.ToString("HH:mm:ss");}
            catch(IOException){Failed();}
            catch(UnauthorizedAccessException){Failed();}
        }
    }
    static void Open(long day){
        Release();
        Directory.CreateDirectory(Folder);
        writer=new FileStream(FileFor(day),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read,4096);
        currentDay=day;
        if(writer.Length==0)WriteLine(Header);
        else{
            writer.Seek(-1,SeekOrigin.End);
            int last=writer.ReadByte();
            writer.Seek(0,SeekOrigin.End);
            // Preserve a torn tail but prevent treating its truncated last number as real.
            if(last!='\n')WriteLine(",partial");
        }
        sync=new Timer(FlushDisk,null,12000,12000);
    }
    public static void Append(int[] values){
        if(values==null || values.Length!=Channels)throw new ArgumentException("Expected 12 readings.","values");
        lock(Output){
            try{
                long now=Now(),day=now/DayMs;
                if(writer==null || currentDay!=day)Open(day);
                var line=new StringBuilder(96);
                line.Append(now.ToString(Inv));
                for(int i=0;i<Channels;i++)line.Append(',').Append(Math.Max(-1,values[i]).ToString(Inv));
                WriteLine(line.ToString());status="History saved locally";
                LogRetention.Schedule(Folder,Epoch.AddTicks(now*TimeSpan.TicksPerMillisecond),Header);
            }catch(IOException){Failed();}
             catch(UnauthorizedAccessException){Failed();}
        }
    }
    public static void Close(){
        lock(Output){
            try{Release();status="History closed";}
            catch(IOException){Failed();}
            catch(UnauthorizedAccessException){Failed();}
        }
    }

    // Only read newly appended complete rows. The reader lock never blocks Append.
    struct Row {public long At; public int[] Values;}
    sealed class Day {
        public readonly List<Row> Rows=new List<Row>();
        long offset;
        internal static bool Parse(byte[] data,int length,long day,out Row row){
            row=new Row();
            if(length<1)return false;
            if(data[length-1]=='\r')length--;
            int p=0;
            for(int col=-1;col<Channels;col++){
                bool negative=p<length && data[p]=='-';
                if(negative)p++;
                int start=p;long n=0;
                while(p<length && data[p]>='0' && data[p]<='9'){
                    if(p-start>=14)return false;
                    n=n*10+(data[p++]-'0');
                }
                if(p==start || (col==Channels-1?p!=length:p>=length || data[p]!=','))return false;
                p++;
                if(col<0){
                    if(negative || n/DayMs!=day)return false;
                    row.At=n;row.Values=new int[Channels];
                }else{
                    if(n>Int32.MaxValue || (negative && n!=1))return false;
                    row.Values[col]=negative?-1:(int)n;
                }
            }
            return true;
        }
        public void Update(long day){
            string path=FileFor(day);
            if(!File.Exists(path)){Rows.Clear();offset=0;return;}
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,4096,FileOptions.SequentialScan)){
                long limit=file.Length;
                if(limit<offset){Rows.Clear();offset=0;}
                if(limit==offset)return;
                file.Position=offset;
                var buffer=new byte[32768];var line=new byte[256];
                int n=0;long pos=offset;
                bool reorder=false;
                try{
                    while(pos<limit){
                        int read=file.Read(buffer,0,(int)Math.Min(buffer.Length,limit-pos));
                        if(read==0)break;
                        for(int i=0;i<read;i++){
                            byte b=buffer[i];
                            if(b!='\n'){if(n<line.Length)line[n++]=b;continue;}
                            Row row;
                            if(n<line.Length && Parse(line,n,day,out row)){
                                if(Rows.Count>0 && Rows[Rows.Count-1].At>row.At)reorder=true;
                                Rows.Add(row);
                            }
                            offset=pos+i+1;n=0;
                        }
                        pos+=read;
                    }
                }finally{if(reorder)Rows.Sort((a,b)=>a.At.CompareTo(b.At));}
            }
        }
        public int First(long at){
            int lo=0,hi=Rows.Count;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                if(Rows[mid].At<at)lo=mid+1;else hi=mid;
            }
            return lo;
        }
    }

    // Keep a bucket's first, last, highest and lowest readings in time order.
    // Carry the latest break with every candidate so decimation cannot bridge a gap.
    struct Candidate {
        public int Seq,Value;
        public long At,Gap;
    }
    sealed class Chart {
        readonly long start,end;
        readonly int width;
        readonly List<Point> output=new List<Point>();
        readonly Candidate[] selection=new Candidate[4];
        int column=-1,sequence,used;
        long last=-1,gap=-1,drawnGap=-1;
        public Chart(long from,long to,int columns){start=from;end=to;width=columns;}
        void PointAt(long at,int value){
            output.Add(new Point((at-start)/(double)(end-start),value));
        }
        void Break(long at){
            if(at>=0 && at>drawnGap){
                PointAt(at,-1);drawnGap=at;
            }
        }
        void Emit(){
            if(used==0)return;
            // Min/max are the only two that can be out of order.
            if(selection[1].Seq>selection[2].Seq){
                Candidate temp=selection[1];selection[1]=selection[2];selection[2]=temp;
            }
            int prev=-1;
            foreach(var item in selection){
                if(item.Seq==prev)continue;
                Break(item.Gap);
                PointAt(item.At,item.Value);
                prev=item.Seq;
            }
            used=0;
        }
        public void Add(long at,int value){
            if(last>=0 && at-last>Cadence*2)gap=last+Cadence;
            last=at;
            if(value<0){gap=at;return;}
            int next=Math.Min(width-1,(int)((at-start)*width/(end-start)));
            if(next!=column){Emit();column=next;}
            var c=new Candidate{At=at,Seq=sequence++,Value=value,Gap=gap};
            if(used++==0){selection[0]=selection[1]=selection[2]=c;}
            else{
                if(value<selection[1].Value)selection[1]=c;
                if(value>selection[2].Value)selection[2]=c;
            }
            selection[3]=c;
        }
        public Point[] Finish(){
            Emit();
            if(last>=0 && end-last>Cadence*2)gap=last+Cadence;
            Break(gap);
            return output.ToArray();
        }
    }
    // Capture once, before this process publishes its first sample. Never infer
    // a crash from a gap. Ignore partial tails and records from a different day.
    public static DateTime? PreviousEnd() {
        long today=Now()/DayMs;
        for(long day=today; day>today-LogRetention.Days; day--){
            string path=FileFor(day);
            try{
                if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
                    byte[] prefix=Encoding.ASCII.GetBytes(Header+"\r\n");
                    bool ok=true;
                    foreach(byte b in prefix)if(f.ReadByte()!=b){ok=false;break;}
                    if(!ok)continue;
                    long start=Math.Max(prefix.Length,f.Length-8192);
                    f.Position=start;
                    var buffer=new byte[(int)(f.Length-start)];
                    int n=0,got;
                    while(n<buffer.Length&&(got=f.Read(buffer,n,buffer.Length-n))>0)n+=got;
                    int end=-1;
                    for(int i=n-1;i>=-1;i--){
                        if(i>=0&&buffer[i]!=10)continue;
                        if(i<0&&start!=prefix.Length)break;
                        int len=end-i-1;
                        if(end>=0&&len>0&&len<256){
                            var line=new byte[len];Array.Copy(buffer,i+1,line,0,len);
                            Row row;
                            if(Day.Parse(line,len,day,out row)&&row.At<=Now())
                                return Epoch.AddTicks(row.At*TimeSpan.TicksPerMillisecond);
                        }
                        end=i;
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return null;
    }
    // One instance per visible chart session. A pending read retains only
    // its original days and cannot repopulate the restored viewer's cache.
    internal sealed class ChartCache {
        internal volatile bool ReadError;
        readonly Dictionary<long,Day> days=new Dictionary<long,Day>();
        internal Point[] Series(int index,int minutes,int width,DateTime? until=null){
            if(index<0 || index>=Channels)throw new ArgumentOutOfRangeException("index");
            minutes=Math.Min(7*24*60,Math.Max(1,minutes));
            width=Math.Max(1,Math.Min(8192,width));
            lock(days){
                long end=until.HasValue?(until.Value.Ticks-Epoch.Ticks)/TimeSpan.TicksPerMillisecond:Now(),start=end-60000L*minutes,today=end/DayMs;
                var chart=new Chart(start,end,width);
                foreach(long d in new List<long>(days.Keys))if(d<today-7 || d>today)days.Remove(d);
                bool error=false;
                for(long d=start/DayMs;d<=today;d++){
                    Day day;
                    if(!days.TryGetValue(d,out day))days.Add(d,day=new Day());
                    try{day.Update(d);}
                    catch(IOException){error=true;}
                    catch(UnauthorizedAccessException){error=true;}
                    for(int i=day.First(start);i<day.Rows.Count;i++){
                        var row=day.Rows[i];
                        if(row.At>end)break;
                        chart.Add(row.At,row.Values[index]);
                    }
                }
                ReadError=error;
                return chart.Finish();
            }
        }
    }
}
