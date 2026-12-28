using System;
using System.IO;
using System.Threading;
using System.Globalization;
static class App {internal static string DataFolder {get {return Path.GetTempPath();}}}
class RetentionTest {
    static string folder;
    static readonly DateTime Today=new DateTime(2028,3,1,0,0,0,DateTimeKind.Utc);
    static string Day(int age){return Path.Combine(folder,Today.AddDays(-age).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+".csv");}
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    static void Write(string file){File.WriteAllText(file,Logs.Header+"\r\n");}
    static int Main(){
        folder=Path.Combine(Path.GetTempPath(),"Airflow-retention-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            for(int i=-1;i<90;i++)Write(Day(i));
            string foreign=Day(120),nested=Path.Combine(folder,"nested"),odd=Path.Combine(folder,"2027-02-29.csv");
            Directory.CreateDirectory(nested);
            File.WriteAllText(foreign,"unrelated\r\n");
            Write(odd);Write(Path.Combine(nested,"2020-01-01.csv"));
            Write(Path.Combine(folder,"backup.csv"));
            using(var held=File.Open(Day(40),FileMode.Open,FileAccess.Read,FileShare.None)){
                Check(!LogRetention.Prune(folder,Today,Logs.Header),"locked log not deferred");
                Check(File.Exists(Day(40)),"locked file");
                Check(!File.Exists(Day(28)),"cutoff");
            }
            Check(LogRetention.Prune(folder,Today,Logs.Header),"retry");
            for(int i=-1;i<90;i++)Check(File.Exists(Day(i))==(i<28),"retention boundary "+i);
            Check(File.ReadAllText(foreign)=="unrelated\r\n" && File.Exists(odd) &&
                  File.Exists(Path.Combine(folder,"backup.csv")) &&
                  File.Exists(Path.Combine(nested,"2020-01-01.csv")),"non-log protection");
            Write(Day(60));LogRetention.Schedule(folder,Today,Logs.Header);
            Check(SpinWait.SpinUntil(()=>!File.Exists(Day(60)),3000),"startup");
            Write(Day(60));LogRetention.Schedule(folder,Today.AddHours(12),Logs.Header);
            Thread.Sleep(150);
            Check(File.Exists(Day(60)),"repeat in same day");
            LogRetention.Schedule(folder,Today.AddDays(1),Logs.Header);
            Check(SpinWait.SpinUntil(()=>!File.Exists(Day(27))&&!File.Exists(Day(60)),3000),"midnight");
            Check(File.Exists(Day(26)),"first retained day");
            Console.WriteLine("PASS 28 UTC dates, leap day, future date, invalid date, foreign header, nested folder, locked file, retry, startup and rollover.");
            return 0;
        }finally{
            foreach(var path in Directory.GetFiles(folder)) File.Delete(path);
            string child=Path.Combine(folder,"nested");
            if(Directory.Exists(child)){File.Delete(Path.Combine(child,"2020-01-01.csv"));Directory.Delete(child);}
            Directory.Delete(folder);
        }
    }
}
