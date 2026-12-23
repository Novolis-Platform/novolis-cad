using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;

namespace Novolis.Cad.Query;

/// <summary>Fluent CAD model that records operations onto a <see cref="CadDocument"/>.</summary>
public sealed class CadModel
{
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    internal CadModel(CadDocument document, bool restoring = false)
    {
        Document = document;
        CadVec.EnsureDefaultLayer(document);
        if (string.IsNullOrWhiteSpace(document.CreatedAt))
            document.CreatedAt = DateTime.UtcNow.ToString("O");
        if (!restoring)
            document.Generator = new CadGenerator { Name = "Novolis.Cad.Query", Version = "2027.0.0" };
        if (restoring)
        {
            foreach (var entity in document.Entities)
                if (entity.Name is { } name)
                    _names.Add(name);
            RestoreCurrentSolid();
        }
    }

    public CadDocument Document { get; }

    internal Guid? CurrentSolidId { get; set; }

    internal CadEntity? PendingProfile { get; set; }

    internal int NameSeq { get; set; }

    public static Workplane Workplane(CadPlane plane) =>
        new(new CadModel(new CadDocument { Name = "Untitled" }), CadWorkplaneFrame.FromPlane(plane));

    public static CadModel Load(string path) => new(CadQuery.Load(path), restoring: true);

    public void Save(string path) => CadQuery.Save(Document, path);

    public CadPhysDocument EvaluatePhys() => new CadPhysExporter().Build(Document);

    public void ExportPhys(string path)
    {
        var exporter = new CadPhysExporter();
        exporter.Write(EvaluatePhys(), path);
    }

    public Novolis.Cad.Evaluation.CadMassReport Measure(
        string? name = null,
        CadClassificationFilter? classification = null,
        float fluidDensityKgPerM3 = CadMaterials.FreshWaterDensity) =>
        CadQuery.Measure(Document, name, classification, fluidDensityKgPerM3);

    public void ExportBom(string path, CadClassificationFilter? classification = null) =>
        Novolis.Cad.Evaluation.CadMassProperties.WriteBom(CadQuery.Bom(Document, classification), path);

    public Novolis.Cad.Evaluation.CadValidationReport Validate(CadClassificationFilter? classification = null) =>
        CadQuery.Validate(Document, classification);

    public void ExportStl(string path) => CadStlWriter.Write(Document, path, CurrentSolidId);

    public void ExportObj(string path) => CadObjWriter.Write(Document, path, CurrentSolidId);

    public void ExportStep(string path) => CadStepWriter.Write(Document, path, CurrentSolidId);

    public void ExportScene(string path) => CadSceneBridge.SaveNov3dJson(Document, path);

    public void ExportPng(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WritePng(Document, path, CadPreview.Resolve(camera), CurrentSolidId);

    public void ExportSvg(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WriteSvg(Document, path, CadPreview.Resolve(camera), CurrentSolidId);

    internal CadEntity Add(CadEntity entity)
    {
        entity.LayerId ??= CadVec.EnsureDefaultLayer(Document);
        if (entity.Name is { } name && !_names.Add(name))
        {
            var suffix = 2;
            while (!_names.Add($"{name}_{suffix}"))
                suffix++;
            entity.Name = $"{name}_{suffix}";
        }
        Document.Entities.Add(entity);
        return entity;
    }

    internal CadEntity RequireSolid()
    {
        if (CurrentSolidId is not { } id)
            throw new InvalidOperationException("No current solid. Create a Box, Cylinder, Sphere, or Extrude first.");
        return Document.Entities.First(e => e.Id == id);
    }

    internal string NextName(string prefix)
    {
        // An imported subgraph can already contain the next generated name.
        string name;
        do
        {
            name = $"{prefix}{++NameSeq}";
        } while (_names.Contains(name)
                 || Document.Entities.Any(entity =>
                     string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)));
        _names.Add(name);
        return name;
    }

    private void RestoreCurrentSolid()
    {
        NameSeq = Document.Entities.Count;
        for (var i = Document.Entities.Count - 1; i >= 0; i--)
        {
            if (!CadKinds.IsSolid(Document.Entities[i]))
                continue;
            CurrentSolidId = Document.Entities[i].Id;
            return;
        }
    }
}
