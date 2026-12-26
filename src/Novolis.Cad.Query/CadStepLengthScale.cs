using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Converts STEP length units into the CAD metre document.</summary>
internal static class CadStepLengthScale
{
    public static IReadOnlyList<CadNamedMesh> ToMetres(
        CadStepReader.StepModel model,
        IReadOnlyList<CadNamedMesh> meshes)
    {
        var scale = Resolve(model);
        if (System.Math.Abs(scale - 1f) < 1e-12f)
            return meshes;

        var scaled = new List<CadNamedMesh>(meshes.Count);
        foreach (var mesh in meshes)
        {
            var vertices = new Vector3[mesh.Vertices.Count];
            for (var i = 0; i < mesh.Vertices.Count; i++)
                vertices[i] = mesh.Vertices[i] * scale;
            scaled.Add(mesh with { Vertices = vertices });
        }

        return scaled;
    }

    public static float Resolve(CadStepReader.StepModel model)
    {
        foreach (var args in UnitContexts(model))
        {
            if (args.Count == 0 || args[0] is not CadStepReader.StepList list)
                continue;
            foreach (var item in list.Items)
            {
                if (item is CadStepReader.StepRef unit && TryLength(model, unit.Id, out var scale))
                    return scale;
            }
        }

        foreach (var id in model.Complexes.Keys.Concat(model.Entities.Keys))
        {
            if (TryLength(model, id, out var scale))
                return scale;
        }

        return 1f;
    }

    private static IEnumerable<List<CadStepReader.StepValue>> UnitContexts(CadStepReader.StepModel model)
    {
        foreach (var entity in model.Entities.Values)
        {
            if (entity.Type == "GLOBAL_UNIT_ASSIGNED_CONTEXT")
                yield return entity.Args;
        }

        foreach (var parts in model.Complexes.Values)
        {
            foreach (var part in parts)
            {
                if (part.Type == "GLOBAL_UNIT_ASSIGNED_CONTEXT")
                    yield return part.Args;
            }
        }
    }

    private static bool TryLength(CadStepReader.StepModel model, int id, out float scale)
    {
        scale = 1f;
        if (model.Complexes.TryGetValue(id, out var parts))
            return TryComplexLength(model, parts, out scale);
        if (!model.Entities.TryGetValue(id, out var entity))
            return false;
        if (entity.Type == "SI_UNIT")
            return TrySi(entity.Args, out scale);
        if (entity.Type == "CONVERSION_BASED_UNIT")
            return TryConversion(model, entity.Args, out scale);
        return false;
    }

    private static bool TryComplexLength(
        CadStepReader.StepModel model,
        List<CadStepReader.StepPart> parts,
        out float scale)
    {
        scale = 1f;
        var length = parts.Any(part => part.Type is "LENGTH_UNIT" or "CONVERSION_BASED_UNIT");
        if (!length)
            return false;
        foreach (var part in parts)
        {
            if (part.Type == "SI_UNIT" && TrySi(part.Args, out scale))
                return true;
            if (part.Type == "CONVERSION_BASED_UNIT" && TryConversion(model, part.Args, out scale))
                return true;
        }

        return false;
    }

    private static bool TrySi(List<CadStepReader.StepValue> args, out float scale)
    {
        scale = 1f;
        if (args.Count < 2 || args[1] is not CadStepReader.StepEnum name)
            return false;
        if (!name.Value.Equals("METRE", StringComparison.OrdinalIgnoreCase)
            && !name.Value.Equals("METER", StringComparison.OrdinalIgnoreCase))
            return false;

        scale = args[0] switch
        {
            CadStepReader.StepEnum prefix when prefix.Value.Equals("MILLI", StringComparison.OrdinalIgnoreCase) => 0.001f,
            CadStepReader.StepEnum prefix when prefix.Value.Equals("CENTI", StringComparison.OrdinalIgnoreCase) => 0.01f,
            CadStepReader.StepEnum prefix when prefix.Value.Equals("KILO", StringComparison.OrdinalIgnoreCase) => 1000f,
            _ => 1f,
        };
        return true;
    }

    private static bool TryConversion(
        CadStepReader.StepModel model,
        List<CadStepReader.StepValue> args,
        out float scale)
    {
        scale = 1f;
        if (args.Count < 2)
            return false;
        var label = args[0] is CadStepReader.StepString text ? text.Value : "";
        if (args[1] is CadStepReader.StepRef measure
            && model.Entities.TryGetValue(measure.Id, out var entity)
            && entity.Type is "LENGTH_MEASURE_WITH_UNIT" or "MEASURE_WITH_UNIT"
            && entity.Args.Count >= 2
            && TryMeasure(entity.Args[0], out var value)
            && entity.Args[1] is CadStepReader.StepRef unit
            && TryLength(model, unit.Id, out var unitScale))
        {
            scale = (float)value * unitScale;
            return scale > 0f;
        }

        if (label.Contains("INCH", StringComparison.OrdinalIgnoreCase))
        {
            scale = 0.0254f;
            return true;
        }

        if (label.Contains("FOOT", StringComparison.OrdinalIgnoreCase) || label.Equals("FEET", StringComparison.OrdinalIgnoreCase))
        {
            scale = 0.3048f;
            return true;
        }

        if (label.Contains("MILLI", StringComparison.OrdinalIgnoreCase))
        {
            scale = 0.001f;
            return true;
        }

        return false;
    }

    private static bool TryMeasure(CadStepReader.StepValue value, out double measure)
    {
        measure = 0;
        if (value is CadStepReader.StepNumber number)
        {
            measure = number.Value;
            return true;
        }

        if (value is CadStepReader.StepList list)
        {
            foreach (var item in list.Items)
            {
                if (item is CadStepReader.StepNumber nested)
                {
                    measure = nested.Value;
                    return true;
                }
            }
        }

        return false;
    }
}
