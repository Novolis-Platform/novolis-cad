using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.SceneBridge;

namespace Novolis.Cad.Query;

/// <summary>Entry helper for file-based CAD scripts invoked by <c>novolis-cad run</c>.</summary>
public static class CadScript
{
    public static int Run(string[] args, Func<CadModel> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (!TryParse(args, out var flags))
            return 2;

        var model = build();
        model.Save(flags.Output!);
        if (flags.Stl is { } stl)
            model.ExportStl(stl);
        if (flags.Scene is { } scene)
            model.ExportScene(scene);
        if (flags.Phys is { } phys)
            model.ExportPhys(phys);
        WritePreviews(model.Document, model.CurrentSolidId, flags);
        Console.WriteLine(CadQuery.Describe(model.Document));
        return 0;
    }

    /// <summary>Run a named-face <see cref="Body"/> script with the same export flags as a workplane script.</summary>
    public static int Run(string[] args, Func<Body> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (!TryParse(args, out var flags))
            return 2;

        var body = build();
        body.Save(flags.Output!);
        if (flags.Stl is { } stl)
            body.ExportStl(stl);
        if (flags.Scene is { } scene)
            CadSceneBridge.SaveNov3dJson(body.Document, scene);
        if (flags.Phys is { } phys)
        {
            var exporter = new CadPhysExporter();
            exporter.Write(exporter.Build(body.Document), phys);
        }

        WritePreviews(body.Document, body.RootId, flags);
        Console.WriteLine(CadQuery.Describe(body.Document));
        return 0;
    }

    public static int DescribeFile(string path)
    {
        var doc = CadQuery.Load(path);
        Console.WriteLine(CadQuery.Describe(doc));
        return 0;
    }

    public static CadDocument Load(string path) => CadQuery.Load(path);

    private static void WritePreviews(CadDocument document, Guid? solidId, ScriptFlags flags)
    {
        if (flags.Png is { } png)
            CadPreview.WritePng(document, png, solidId: solidId);
        if (flags.Svg is { } svg)
            CadPreview.WriteSvg(document, svg, solidId: solidId);
        if (flags.Snapshot is { } snapshot)
            CadPreview.WriteContactSheet(document, snapshot, solidId);
    }

    private static bool TryParse(string[] args, out ScriptFlags flags)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? output = null;
        string? stl = null;
        string? scene = null;
        string? phys = null;
        string? png = null;
        string? svg = null;
        string? snapshot = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (arg)
            {
                case "--out":
                    output = Next();
                    break;
                case "--stl":
                    stl = Next();
                    break;
                case "--scene":
                    scene = Next();
                    break;
                case "--phys":
                    phys = Next();
                    break;
                case "--png":
                    png = Next();
                    break;
                case "--svg":
                    svg = Next();
                    break;
                case "--snapshot":
                    snapshot = Next();
                    break;
            }
        }

        flags = new ScriptFlags(output, stl, scene, phys, png, svg, snapshot);
        if (!string.IsNullOrWhiteSpace(output))
            return true;
        Console.Error.WriteLine("CadScript requires --out <file.cadjson>.");
        return false;
    }

    private readonly record struct ScriptFlags(
        string? Output,
        string? Stl,
        string? Scene,
        string? Phys,
        string? Png,
        string? Svg,
        string? Snapshot);
}
