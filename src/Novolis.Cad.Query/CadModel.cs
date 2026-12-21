using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;

namespace Novolis.Cad.Query;

/// <summary>Fluent CAD model that records operations onto a <see cref="CadDocument"/>.</summary>
public sealed class CadModel
{
    internal CadModel(CadDocument document)
    {
        Document = document;
        CadVec.EnsureDefaultLayer(document);
        if (string.IsNullOrWhiteSpace(document.CreatedAt))
            document.CreatedAt = DateTime.UtcNow.ToString("O");
        document.Generator = new CadGenerator { Name = "Novolis.Cad.Query", Version = "2027.0.0" };
    }

    public CadDocument Document { get; }

    internal Guid? CurrentSolidId { get; set; }

    internal CadEntity? PendingProfile { get; set; }

    internal int NameSeq { get; set; }

    public static Workplane Workplane(string plane) =>
        new(new CadModel(new CadDocument { Name = "Untitled" }), CadWorkplaneFrame.FromPlane(plane));

    public static CadModel Load(string path) => new(CadQuery.Load(path));

    public void Save(string path) => CadQuery.Save(Document, path);

    public CadPhysDocument EvaluatePhys() => new CadPhysExporter().Build(Document);

    public void ExportPhys(string path)
    {
        var exporter = new CadPhysExporter();
        exporter.Write(EvaluatePhys(), path);
    }

    public void ExportStl(string path) => CadStlWriter.Write(Document, path, CurrentSolidId);

    public void ExportScene(string path) => CadSceneBridge.SaveNov3dJson(Document, path);

    internal CadEntity Add(CadEntity entity)
    {
        entity.LayerId ??= CadVec.EnsureDefaultLayer(Document);
        Document.Entities.Add(entity);
        return entity;
    }

    internal CadEntity RequireSolid()
    {
        if (CurrentSolidId is not { } id)
            throw new InvalidOperationException("No current solid. Create a Box, Cylinder, Sphere, or Extrude first.");
        return Document.Entities.First(e => e.Id == id);
    }

    internal string NextName(string prefix) => $"{prefix}{++NameSeq}";
}
