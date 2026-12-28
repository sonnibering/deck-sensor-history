// Read-only telemetry. -1 means unavailable. No drivers, service activation,
// controller commands or process attachment. Installed providers only.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class Sensors
{
    static readonly object Gate = new object();
    static readonly Stopwatch Clock = Stopwatch.StartNew();

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct MemoryStatus { public uint Size, Load; }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    static long lastSample = -1, prevTotal, prevIdle;
    static int cpu = -1;
    public static int CpuLoad()
    {
        lock (Gate)
        {
            long now = Clock.ElapsedMilliseconds;
            if (lastSample >= 0 && now - lastSample < 200) return cpu;
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return -1;
            // Windows counts idle time within kernel time. The first call
            // establishes a baseline, instead of averaging since boot.
            long total = kernel + user;
            long elapsed = total - prevTotal, free = idle - prevIdle;
            cpu = lastSample >= 0 && elapsed > 0 && free >= 0 && free <= elapsed
                ? (int)Math.Round((elapsed - free) * 100.0 / elapsed) : -1;
            lastSample = now;
            prevTotal = total;
            prevIdle = idle;
            return cpu;
        }
    }

    public static int MemoryLoad()
    {
        MemoryStatus status = new MemoryStatus { Size = 64 };
        return GlobalMemoryStatusEx(ref status) && status.Load <= 100 ? (int)status.Load : -1;
    }

    // Only the Windows System32 driver library is eligible for resolution.
    const string Nvml = "nvml.dll";
    [StructLayout(LayoutKind.Sequential)]
    struct Usage { public uint Gpu, Memory; }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlShutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlDeviceGetTemperature(IntPtr device, uint type, out uint value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Usage usage);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
    [StructLayout(LayoutKind.Sequential)]
    struct FanSpeedInfo { public uint Version, Index, Rpm; }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, CallingConvention = CallingConvention.Cdecl)]
    static extern int nvmlDeviceGetFanSpeedRPM(IntPtr device, ref FanSpeedInfo fan);
    static bool readFan = true, readPower = true;
    static int gpuWatts = -1, gpuRpm = -1;
    static bool initialized;
    static IntPtr gpu;
    static int gpuTemp = -1, gpuLoad = -1;
    static long nextGpu;

    static void ReleaseGpu()
    {
        gpu = IntPtr.Zero;
        if (!initialized) return;
        initialized = false;
        try { nvmlShutdown(); }
        catch (DllNotFoundException) {}
        catch (EntryPointNotFoundException) {}
        catch (BadImageFormatException) {}
    }

    static void RefreshGpu()
    {
        long now = Clock.ElapsedMilliseconds;
        if (now < nextGpu) return;
        nextGpu = now + 5000;
        gpuTemp = gpuLoad = gpuWatts = gpuRpm = -1;
        try
        {
            if (!initialized) initialized = nvmlInit_v2() == 0;
            if (!initialized) return;
            if (gpu == IntPtr.Zero && nvmlDeviceGetHandleByIndex_v2(0, out gpu) != 0) return;
            uint degrees;
            Usage usage;
            if (nvmlDeviceGetTemperature(gpu, 0, out degrees) == 0 && degrees <= 130) gpuTemp = (int)degrees;
            if (nvmlDeviceGetUtilizationRates(gpu, out usage) == 0 && usage.Gpu <= 100) gpuLoad = (int)usage.Gpu;
            // NVML reports board power in mW and fan 0 intended speed in RPM.
            // Never estimate RPM from PWM duty. A successful zero is valid.
            if (readPower)
            {
                try
                {
                    uint mw;
                    if (nvmlDeviceGetPowerUsage(gpu, out mw) == 0 && mw <= 2000000)
                        gpuWatts = (int)Math.Round(mw / 1000.0);
                }
                catch (EntryPointNotFoundException) { readPower = false; }
            }
            if (readFan)
            {
                try
                {
                    var fan = new FanSpeedInfo {Version = 0x0100000c, Index = 0};
                    if (nvmlDeviceGetFanSpeedRPM(gpu, ref fan) == 0 && fan.Rpm <= 20000)
                        gpuRpm = (int)fan.Rpm;
                }
                catch (EntryPointNotFoundException) { readFan = false; }
            }
            if (gpuTemp >= 0 || gpuLoad >= 0) nextGpu = now + 500;
        }
        catch (DllNotFoundException) {}
        catch (EntryPointNotFoundException) {}
        catch (BadImageFormatException) {}
        finally { if (gpuTemp < 0 && gpuLoad < 0) ReleaseGpu(); }
    }

    public static int GpuTemp() { lock (Gate) { RefreshGpu(); return gpuTemp; } }
    public static int GpuLoad() { lock (Gate) { RefreshGpu(); return gpuLoad; } }

    // Use language-independent Windows performance counter paths. Both power
    // and processor performance take two samples, so the first poll is blank.
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }
    const string Pdh = "pdh.dll";
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Pdh, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhOpenQueryW(string source, IntPtr reserved, out IntPtr query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Pdh, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr reserved, out IntPtr counter);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Pdh)]
    static extern uint PdhCollectQueryData(IntPtr query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Pdh)]
    static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Pdh)]
    static extern uint PdhCloseQuery(IntPtr query);

    static IntPtr query, packagePower, performance, frequency;
    static long nextPoll, previousPoll = -1;
    static int cpuWatts = -1, cpuMHz = -1;
    static IntPtr Add(string path)
    {
        IntPtr counter;
        return PdhAddEnglishCounterW(query, path, IntPtr.Zero, out counter) == 0 ? counter : IntPtr.Zero;
    }
    static double Counter(IntPtr counter)
    {
        // DOUBLE | NOCAP100 keeps CPU turbo performance above 100%.
        CounterValue v;
        if (counter == IntPtr.Zero || PdhGetFormattedCounterValue(counter, 0x8200, IntPtr.Zero, out v) != 0 ||
            v.Status > 1 || !(v.Value >= 0) || Double.IsInfinity(v.Value)) return -1;
        return v.Value;
    }
    static void ReleaseCounters()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        query = packagePower = performance = frequency = IntPtr.Zero;
        previousPoll = -1;
    }
    static void RefreshCounters()
    {
        long now = Clock.ElapsedMilliseconds;
        if (now < nextPoll) return;
        nextPoll = now + 15000;
        cpuWatts = cpuMHz = -1;
        try
        {
            if (query == IntPtr.Zero)
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                packagePower = Add(@"\Energy Meter(RAPL_Package0_PKG)\Power");
                performance = Add(@"\Processor Information(_Total)\% Processor Performance");
                frequency = Add(@"\Processor Information(_Total)\Processor Frequency");
                if (packagePower == IntPtr.Zero && performance == IntPtr.Zero) { ReleaseCounters(); return; }
            }
            if (PdhCollectQueryData(query) != 0) { ReleaseCounters(); return; }
            nextPoll = now + 500;
            long previous = previousPoll;
            previousPoll = now;
            if (previous < 0 || now - previous > 10000) return;
            double power = Counter(packagePower);
            if (power > 0 && power <= 1500000) cpuWatts = (int)Math.Round(power / 1000);
            // Aggregate active frequency relative to nominal where the counter is available.
            // This is not the fastest core or an instantaneous multiplier.
            double pct = Counter(performance), basis = Counter(frequency);
            if (pct > 0 && basis > 0 && pct * basis <= 1200000)
                cpuMHz = (int)Math.Round(pct * basis / 100);
        }
        catch (DllNotFoundException) { ReleaseCounters(); }
        catch (EntryPointNotFoundException) { ReleaseCounters(); }
        catch (BadImageFormatException) { ReleaseCounters(); }
    }

    // Only a fresh, specifically identified provider may publish board data.
    // Generic ACPI thermal zones do not identify the CPU package or a DIMM.
    static int cpuTemp = -1, dimm1 = -1, dimm2 = -1, cpuFan = -1, chassisFan = -1;
    static long boardUntil;
    static int Temp(int t) { return t > 0 && t <= 130 ? t : -1; }
    static int Rpm(int r) { return r >= 0 && r <= 20000 ? r : -1; }
    public static void SetBoard(int cpuC, int dimm1C, int dimm2C, int cpuRpm, int chassisRpm)
    {
        lock (Gate)
        {
            cpuTemp = Temp(cpuC);
            dimm1 = Temp(dimm1C);
            dimm2 = Temp(dimm2C);
            cpuFan = Rpm(cpuRpm);
            chassisFan = Rpm(chassisRpm);
            boardUntil = Clock.ElapsedMilliseconds + 10000;
        }
    }
    static int Board(int value) { return Clock.ElapsedMilliseconds < boardUntil ? value : -1; }
    public static int CpuTemp() { lock (Gate) { return Board(cpuTemp); } }
    public static int CpuRpm() { lock (Gate) { return Board(cpuFan); } }
    public static int ChassisRpm() { lock (Gate) { return Board(chassisFan); } }
    public static int[] TileValues()
    {
        lock (Gate)
        {
            RefreshCounters();
            RefreshGpu();
            return new[] { CpuLoad(), Board(cpuTemp), cpuWatts, cpuMHz,
                           gpuLoad, gpuTemp, gpuWatts, gpuRpm,
                           MemoryLoad(), Board(dimm1), Board(dimm2), Board(chassisFan) };
        }
    }
    public static void Close()
    {
        lock (Gate)
        {
            ReleaseGpu();
            ReleaseCounters();
            boardUntil = nextGpu = nextPoll = 0;
            cpu = -1;
            lastSample = -1;
        }
    }
}
