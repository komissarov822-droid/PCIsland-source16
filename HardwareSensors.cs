using System;
using System.Linq;
using System.Net.NetworkInformation;
using LibreHardwareMonitor.Hardware;

static class HardwareSensors
{
    static readonly Computer computer = Create();
    static Computer Create()
    {
        var c = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        try { c.Open(); } catch { }
        return c;
    }

    public static (float? CpuTemp, float? GpuTemp) Read()
    {
        float? cpu = null, gpu = null;
        try
        {
            foreach (var hardware in computer.Hardware)
            {
                try { hardware.Update(); } catch { continue; }
                ReadHardware(hardware, ref cpu, ref gpu);
            }
        }
        catch { }
        return (cpu, gpu);
    }

    static void ReadHardware(IHardware hardware, ref float? cpu, ref float? gpu)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature || sensor.Value == null) continue;
            if (hardware.HardwareType == HardwareType.Cpu && (cpu == null || sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)))
                cpu = sensor.Value;
            if (hardware.HardwareType.ToString().StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)
                && (gpu == null || sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))) gpu = sensor.Value;
        }
        foreach (var sub in hardware.SubHardware)
        {
            try { sub.Update(); ReadHardware(sub, ref cpu, ref gpu); } catch { }
        }
    }
}

static class NetworkRate
{
    static long previousDown, previousUp;
    static DateTime previousAt;
    static bool initialized;
    static double smoothDown, smoothUp;

    public static (double Down, double Up) Read()
    {
        long down = 0, up = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            try { var s = nic.GetIPv4Statistics(); down += s.BytesReceived; up += s.BytesSent; } catch { }
        }
        var now = DateTime.UtcNow;
        if (!initialized)
        {
            initialized = true; previousDown = down; previousUp = up; previousAt = now;
            smoothDown = smoothUp = 0;
            return (0, 0);
        }
        double seconds = Math.Max(.1, (now - previousAt).TotalSeconds);
        double rx = Math.Max(0, down - previousDown) / seconds;
        double tx = Math.Max(0, up - previousUp) / seconds;
        previousDown = down; previousUp = up; previousAt = now;
        // Smooth short bursts with an exponential moving average. This avoids
        // the display jumping between a burst peak and zero on every sample.
        const double alpha = 0.22;
        smoothDown += alpha * (rx - smoothDown);
        smoothUp += alpha * (tx - smoothUp);
        if (smoothDown < 1024) smoothDown = 0;
        if (smoothUp < 1024) smoothUp = 0;
        return (smoothDown, smoothUp);
    }

    public static string Format(double bytesPerSecond) => bytesPerSecond >= 1048576
        ? (bytesPerSecond / 1048576).ToString("0.0") + " МБ/с"
        : (bytesPerSecond / 1024).ToString("0") + " КБ/с";
}
