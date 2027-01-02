using System;
using System.IO;
using System.Drawing;
using System.Web.Script.Serialization;

internal static class DeckTests {
    static void Check(bool success){
        if(!success)throw new Exception("Sensor test failed.");
    }

    static int Event(string kind,int index){
        var json=new JavaScriptSerializer();
        string context;
        return DeckSensorHistory.Message(json.Serialize(new {
            @event=kind,action="org.airflowcommunity.monitor.sensor"+index,context="key",
            payload=new {settings=new {index=42,arguments="--unknown"}}
        }),out context);
    }

    static void Main(){
        string file=Path.GetTempFileName();
        try {
            File.WriteAllText(file,"42,not-a-sensor");
            DeckSensorHistory.ReadFrame(file,DateTime.UtcNow);
            Check(DeckSensorHistory.stale);
            File.WriteAllText(file,"42,51,60,4499,13,39,85,1100,40,25,-1,860");
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddSeconds(-20));
            DeckSensorHistory.ReadFrame(file,DateTime.UtcNow);
            Check(DeckSensorHistory.stale);
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow);
            DeckSensorHistory.ReadFrame(file,DateTime.UtcNow);
            Check(!DeckSensorHistory.stale);
            var stamp=File.GetLastWriteTimeUtc(file);
            DeckSensorHistory.dirty=false;
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(6));
            Check(!DeckSensorHistory.dirty&&!DeckSensorHistory.delayed);
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(7));
            Check(DeckSensorHistory.dirty&&DeckSensorHistory.delayed&&!DeckSensorHistory.stale);
            DeckSensorHistory.dirty=false;
            File.WriteAllText(file,"42,51,60,4499,13,39,85,1100,40,25,-1,860\nbad");
            File.SetLastWriteTimeUtc(file,stamp.AddSeconds(12));
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(12));
            Check(!DeckSensorHistory.dirty&&DeckSensorHistory.delayed);
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(13));
            Check(DeckSensorHistory.stale&&!DeckSensorHistory.delayed&&DeckSensorHistory.dirty);
            File.WriteAllText(file,"42,51,60,4499,13,39,85,0,40,25,-1,860");
            File.SetLastWriteTimeUtc(file,stamp.AddSeconds(14));
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(14));
            Check(!DeckSensorHistory.stale&&!DeckSensorHistory.delayed);
            DeckSensorHistory.ReadFrame(file,stamp);
            Check(DeckSensorHistory.stale);
            DeckSensorHistory.ReadFrame(file,stamp.AddSeconds(14));
            Check(!DeckSensorHistory.stale);
            Check(DeckSensorHistory.Dashboard(-1).Arguments=="--tray");
            for(int i=0;i<12;i++){
                Check(Event("keyDown",i)==-1);
                Check(Event("willAppear",i)==-1);
                Check(Event("keyDown",i+1)==-1);
                Check(Event("keyUp",i)==-1);
                Check(Event("keyDown",i)==i);
                Check(Event("willDisappear",i)==-1);
                Check(Event("keyDown",i)==-1);
                var launch=DeckSensorHistory.Dashboard(i);
                Check(!launch.UseShellExecute&&launch.Arguments=="--graph "+i);
                Check(launch.FileName==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SensorHistory.exe"));
                using(var stream=new MemoryStream(DeckSensorHistory.Draw(i)))
                using(var image=Image.FromStream(stream))Check(image.Width==144&&image.Height==144);
            }
            Check(Event("willAppear",12)==-1&&Event("keyDown",12)==-1);
            Console.WriteLine("Passed 12 key routes, fixed companion arguments, sensor frames, delayed and stale readings, malformed CSV, clock changes and recovery.");
        } finally { File.Delete(file); }
    }
}
