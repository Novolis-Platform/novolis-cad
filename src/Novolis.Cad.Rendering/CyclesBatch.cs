using System.Diagnostics;
using System.Text.Json;

namespace Novolis.Cad.Rendering;

/// <summary>Run one persistent Blender scene per worker and deliver completed raw frames to the caller.</summary>
public static class CyclesBatch
{
    public static void Run(string folder, RenderOptions options, object scene, IReadOnlyList<string> names,
        Action<string>? ready = null, CancellationToken cancellation = default)
    {
        var batches = options.Assign(names.Count);
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count ||
            names.Any(n => string.IsNullOrWhiteSpace(n) || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArgumentException("Expected unique frame names.", nameof(names));
        folder = Directory.CreateDirectory(folder).FullName;
        const string windows = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe";
        string exe = Environment.GetEnvironmentVariable("BLENDER_PATH") ?? (File.Exists(windows) ? windows : "blender");
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = File.Create(path + ".json"))
                JsonSerializer.Serialize(output, new { scene, names, options, device = options.Device.ToString(),
                    cache = options.CacheDirectory is null ? null : Path.GetFullPath(options.CacheDirectory), batches });
            using (var script = typeof(CyclesBatch).Assembly.GetManifestResourceStream("Novolis.Cad.Rendering.cycles.py")!)
            using (var output = File.Create(path + ".py")) script.CopyTo(output);
            Parallel.For(0, batches.Length, new ParallelOptions { MaxDegreeOfParallelism = batches.Length, CancellationToken = cancellation }, worker =>
            {
                var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                foreach (var arg in new[] { "-b", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1",
                    "--python", path + ".py", "--", path + ".json", worker.ToString(System.Globalization.CultureInfo.InvariantCulture) })
                    start.ArgumentList.Add(arg);
                using var process = Process.Start(start)!;
                void Stop()
                {
                    try { if (!process.HasExited) process.Kill(true); }
                    catch (InvalidOperationException) { }
                }
                using var registration = cancellation.Register(Stop);
                var pending = batches[worker].ToHashSet();
                try
                {
                    while (process.StandardOutput.ReadLine() is { } line)
                    {
                        Console.WriteLine(line);
                        if (!line.StartsWith("CAD_READY ", StringComparison.Ordinal)) continue;
                        int i = int.Parse(line.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
                        if (!pending.Remove(i) || !File.Exists(Path.Combine(folder, names[i] + ".png")))
                            throw new IOException("Unexpected or missing output from Blender.");
                        ready?.Invoke(names[i]);
                    }
                    process.WaitForExit();
                    cancellation.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0 || pending.Count != 0)
                        throw new IOException($"Blender worker {worker} exited {process.ExitCode}, {pending.Count} incomplete frames.");
                }
                finally { Stop(); process.WaitForExit(); }
            });
        }
        finally
        {
            File.Delete(path + ".py");
            File.Delete(path + ".json");
        }
    }
}
