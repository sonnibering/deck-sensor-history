using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Threading;
using System.Threading.Tasks;

// Reads only the optional local LibreHardwareMonitor WMI provider.
// Missing data stays missing. Do not select generic thermal zones by temperature.
internal static class OptionalSensors {
    internal sealed class Sample {
        internal readonly Dictionary<int,int> Values=new Dictionary<int,int>();
        internal readonly DateTime Created=DateTime.UtcNow;
        internal void Add(string group,string type,string name,double value) {
            if(double.IsNaN(value)||double.IsInfinity(value)||value<0||value>30000)return;
            int index=-1;
            string parent=group.ToLowerInvariant();
            if(type=="Temperature" && (value<=0||value>130))return;
            if(type=="Load"&&value>100)return;
            if(parent.EndsWith("cpu/0")){
                if(type=="Temperature" && (name=="CPU Package"||name=="Core (Tctl/Tdie)"||name=="CPU (Tctl/Tdie)"))index=1;
                if(type=="Power"&&name=="CPU Package")index=2;
            }else if(parent.StartsWith("/gpu-")&&parent.EndsWith("/0")){
                if(name=="GPU Core"&&type=="Temperature")index=5;
                if(name=="GPU Core"&&type=="Load")index=4;
                if(type=="Power"&&(name=="GPU Package"||name=="GPU Power"))index=6;
                if(type=="Fan"&&(name=="GPU Fan"||name=="GPU Fan #1"))index=7;
            }else if(type=="Temperature" && parent.StartsWith("/memory/dimm/")){
                if(name=="DIMM #1")index=9;
                if(name=="DIMM #2")index=10;
            }else if(type=="Fan" && (name=="Chassis Fan #1"||name=="Chassis Fan"||name=="Chassis #1"))index=11;
            if(index>=0&&!Values.ContainsKey(index))Values.Add(index,(int)Math.Round(value));
        }
    }
    static volatile Sample last;
    static int active;
    static DateTime next;
    internal static void AddAvailable(int[] row){
        var old=last;var now=DateTime.UtcNow;
        if(old!=null && now>=old.Created && (now-old.Created).TotalSeconds<10)
            foreach(var pair in old.Values)if(row[pair.Key]<0)row[pair.Key]=pair.Value;
        if(now<next||Interlocked.Exchange(ref active,1)!=0)return;
        next=now.AddSeconds(old==null?30:3);
        Task.Run(delegate{
            try{
                var result=new Sample();
                using(var query=new ManagementObjectSearcher(@"root\LibreHardwareMonitor","SELECT Parent, SensorType, Name, Value FROM Sensor")){
                    query.Options.Timeout=TimeSpan.FromSeconds(2);
                    using(var values=query.Get()){
                        foreach(ManagementObject item in values)using(item){
                            if(item["Value"]!=null)result.Add(Convert.ToString(item["Parent"]),Convert.ToString(item["SensorType"]),
                                Convert.ToString(item["Name"]),Convert.ToDouble(item["Value"],CultureInfo.InvariantCulture));
                        }
                    }
                }
                last=result;
            }catch(Exception){last=null;}
            finally{Interlocked.Exchange(ref active,0);}
        });
    }
    internal static void Test(){
        var s=new Sample();s.Add("/intelcpu/0","Temperature","CPU Package",61);
        s.Add("/gpu-amd/0","Load","GPU Core",14);s.Add("/memory/dimm/0","Temperature","DIMM #1",37);
        s.Add("/lpc/0","Fan","Chassis Fan #1",780);
        s.Add("/gpu-nvidia/1","Temperature","GPU Core",45);
        s.Add("/gpu-nvidia/0","Temperature","GPU Core",999);
        if(s.Values.Count!=4||s.Values[1]!=61||s.Values[4]!=14||s.Values[9]!=37||s.Values[11]!=780)
            throw new Exception("Sensor mapping failed.");
    }
}
