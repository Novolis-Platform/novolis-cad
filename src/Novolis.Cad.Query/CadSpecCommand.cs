using System.Text.Json;

namespace Novolis.Cad.Query;

/// <summary>File app adapter over the same specification reader used in the editor.</summary>
public static class CadSpecCommand
{
    public static int Run(string[] args)
    {
        if (args.Contains("--help") || args.Length == 0)
        {
            Console.WriteLine("cadspec.cs <file.cadspec> [--model <file.cadjson>] [--json]");
            Console.WriteLine("cadspec.cs --emit <file.cadjson> --out <file.cadspec>");
            return args.Length == 0 ? 2 : 0;
        }
        string? Option(string flag)
        {
            var index = Array.IndexOf(args, flag);
            if (index < 0) return null;
            return index + 1 < args.Length ? args[index + 1] : throw new ArgumentException("Missing value for " + flag);
        }
        try
        {
            if (Option("--emit") is string input)
            {
                var output = Path.GetFullPath(Option("--out") ?? throw new ArgumentException("Missing --out"));
                var spec = CadSpec.EmitFile(input);
                spec.Document = Path.GetRelativePath(Path.GetDirectoryName(output)!, input).Replace('\\', '/');
                CadSpec.Save(spec, output);
                Console.WriteLine(output);
                return 0;
            }
            var model = Option("--model");
            var path = args.First(a => !a.StartsWith("--", StringComparison.Ordinal) && a != model);
            var report = CadSpec.CheckFile(path, model);
            if (args.Contains("--json"))
                Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
            else if (report.Ok)
                Console.WriteLine($"cadspec pass: {Path.GetFileName(path)} -> {Path.GetFileName(report.Document)}");
            else foreach (var finding in report.Findings) Console.Error.WriteLine(finding);
            return report.Ok ? 0 : 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
