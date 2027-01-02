using System;
using System.IO;
using System.Linq;
using System.Globalization;
static class App {
    internal static readonly string DataFolder=Path.Combine(Path.GetTempPath(),"view-"+Guid.NewGuid().ToString("N"));
    static int Main(){
        var when=DateTime.UtcNow.Date.AddDays(-1).AddHours(12);
        var path=Path.Combine(DataFolder,"history");
        Directory.CreateDirectory(path);
        string file=Path.Combine(path,when.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+".csv");
        try {
            if(Logs.Folder!=path||Logs.PreviousEnd()!=null)throw new Exception("Test isolation");
            var epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
            long time=(long)(when-epoch).TotalMilliseconds;
            File.WriteAllText(file,Logs.Header+"\r\n"+(time-3000)+",33,45,20,1,1,1,1,1,1,1,1,1\r\n"+time+",27,58,20,1,1,1,1,1,1,1,1,1\r\n"+(time+3000)+",1,2");
            var end=Logs.PreviousEnd();
            if(end!=when)throw new Exception("Did not recover last complete record");
            Logs.Append(new int[12]);Logs.Close();
            var chart=new Logs.ChartCache();
            var points=chart.Series(1,10,500,end);
            if(points.Length!=2||points[0].Y!=45||points.Last().Y!=58||points.Last().X!=1)throw new Exception("Graph did not end at previous reading");
            var restored=new Logs.ChartCache();
            File.WriteAllText(file,File.ReadAllText(file).Replace(",27,58,",",27,70,"));
            if(chart.Series(1,10,500,end).Last().Y!=58||restored.Series(1,10,500,end).Last().Y!=70)
                throw new Exception("A retired reader must not repopulate the new cache");
            Console.WriteLine("PASS empty history, torn tail, fixed past window, separate chart caches and live session separation");
            return 0;
        }finally{
            Logs.Close();
            foreach(string item in Directory.GetFiles(path))File.Delete(item);
            Directory.Delete(path);Directory.Delete(DataFolder);
        }
    }
}
