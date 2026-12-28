using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// One UTC file per day. Keep today and the preceding 27 dates.
// Only the dashboard calls this, after opening its own daily log.
internal static class LogRetention {
    internal const int Days = 28;
    internal static volatile bool Deferred;
    static long nextCheck;
    static int running;

    internal static void Schedule(string directory, DateTime utc, string header) {
        if (utc.Ticks < Interlocked.Read(ref nextCheck) ||
            Interlocked.CompareExchange(ref running, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(delegate(object unused) {
            try {
                Deferred = !Prune(directory, utc.Date, header);
                DateTime next = utc.Date.AddDays(1);
                if (Deferred && utc.AddHours(1) < next) next = utc.AddHours(1);
                Interlocked.Exchange(ref nextCheck, next.Ticks);
            } finally { Interlocked.Exchange(ref running, 0); }
        });
    }

    static bool RegularPath(string path) {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    // Only delete this app's dated CSV files with the exact sensor header.
    // Read a bounded prefix. Never recurse, follow links, or override read-only flags.
    internal static bool Prune(string directory, DateTime today, string header) {
        bool complete = true;
        try {
            if (!RegularPath(directory)) return false;
            var firstKept = today.Date.AddDays(1 - Days);
            byte[] signature = Encoding.ASCII.GetBytes(header + "\r\n");
            foreach (string file in Directory.EnumerateFiles(directory, "*.csv", SearchOption.TopDirectoryOnly)) {
                string name = Path.GetFileName(file);
                DateTime date;
                if (name.Length != 14 || !name.EndsWith(".csv", StringComparison.Ordinal) ||
                    !DateTime.TryParseExact(name.Substring(0,10), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out date) || date >= firstKept) continue;
                try {
                    var attributes = File.GetAttributes(file);
                    if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) {
                        bool owned = true;
                        foreach (byte b in signature) if (stream.ReadByte() != b) { owned = false; break; }
                        if (!owned) continue;
                        if ((attributes & FileAttributes.ReadOnly) != 0) { complete = false; continue; }
                        File.Delete(file);
                    }
                } catch (IOException) { complete = false; }
                  catch (UnauthorizedAccessException) { complete = false; }
                  catch (System.Security.SecurityException) { complete = false; }
            }
        } catch (IOException) { return false; }
          catch (UnauthorizedAccessException) { return false; }
          catch (System.Security.SecurityException) { return false; }
        return complete;
    }
}
