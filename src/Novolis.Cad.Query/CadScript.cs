using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Entry helper for file-based CAD scripts invoked by <c>novolis-cad run</c>.</summary>
public static class CadScript
{
    public static int Run(string[] args, Func<CadModel> build)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(build);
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

        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("CadScript requires --out <file.cadjson>.");
            return 2;
        }

        var model = build();
        model.Save(output);
        if (!string.IsNullOrWhiteSpace(stl))
            model.ExportStl(stl);
        if (!string.IsNullOrWhiteSpace(scene))
            model.ExportScene(scene);
        if (!string.IsNullOrWhiteSpace(phys))
            model.ExportPhys(phys);
        if (!string.IsNullOrWhiteSpace(png))
            model.ExportPng(png);
        if (!string.IsNullOrWhiteSpace(svg))
            model.ExportSvg(svg);
        if (!string.IsNullOrWhiteSpace(snapshot))
            CadPreview.WriteContactSheet(model.Document, snapshot, model.CurrentSolidId);
        Console.WriteLine(CadQuery.Describe(model.Document));
        return 0;
    }

    public static int DescribeFile(string path)
    {
        var doc = CadQuery.Load(path);
        Console.WriteLine(CadQuery.Describe(doc));
        return 0;
    }

    public static CadDocument Load(string path) => CadQuery.Load(path);
}
