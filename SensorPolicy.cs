using System;
using System.Collections.Generic;
using System.Linq;

public static class SensorPolicy {
    public static int Port() {
        int p;
        return int.TryParse(Environment.GetEnvironmentVariable("TEMP_MONITOR_PORT"), out p)
            && p > 0 && p <= 65535 ? p : 48620;
    }

    // Prefer package temperature and discrete GPU core. Keep other sensors selectable.
    public static IEnumerable<string> Pick(IEnumerable<Sensor> source) {
        var all = source.ToList();
        var temps = all.Where(s => s.Type == "Temperature" &&
            !s.Id.StartsWith("MCP Server/") && s.Value > 0).ToList();
        var cpu = temps.OrderByDescending(s => s.Name.Contains("Tctl"))
            .FirstOrDefault(s => s.Name.Contains("Tctl") || s.Name == "CPU Package" ||
                s.Name == "CPU" || (s.Name == "Package" && s.Id.ToLowerInvariant().Contains("cpu")));
        var gpu = temps.Where(s => s.Name == "GPU" || s.Name == "GPU Core" || s.Name == "GPU Temperature")
            .OrderByDescending(s => s.Origin.Contains("GeForce") || s.Origin.Contains("Radeon RX") ||
                s.Origin.Contains("Arc ") || s.Origin.Contains("RTX")).FirstOrDefault();
        if (cpu != null) yield return cpu.Id;
        if (gpu != null) yield return gpu.Id;
        if (cpu == null && gpu == null && all.Count > 0)
            yield return (temps.FirstOrDefault() ?? all[0]).Id;
    }
}
