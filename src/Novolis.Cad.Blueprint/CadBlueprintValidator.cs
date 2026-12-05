namespace Novolis.Cad.Blueprint;

/// <summary>Schema-level checks for <see cref="CadBlueprint"/> companion documents.</summary>
public static class CadBlueprintValidator
{
    public static IReadOnlyList<CadBlueprintDiagnostic> Validate(CadBlueprint blueprint)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        var list = new List<CadBlueprintDiagnostic>();

        CadBlueprintValidationRules.ValidateHeader(blueprint, list);
        var levelIndexes = CadBlueprintValidationRules.ValidateLevels(blueprint, list);
        CadBlueprintValidationRules.ValidateEntityIds(blueprint, list);

        var wallIds = blueprint.Walls.Select(w => w.Id).ToHashSet();
        var shellIds = blueprint.Shells.Select(s => s.Id).ToHashSet();

        CadBlueprintValidationRules.ValidateWalls(blueprint, levelIndexes, list);
        CadBlueprintValidationRules.ValidateSpaces(blueprint, levelIndexes, list);
        CadBlueprintValidationRules.ValidateOpenings(blueprint, levelIndexes, wallIds, shellIds, list);
        CadBlueprintValidationRules.ValidateShells(blueprint, list);
        CadBlueprintValidationRules.ValidatePopulation(blueprint, list);
        CadBlueprintValidationRules.ValidateSheets(blueprint, list);

        return list;
    }

    public static bool HasErrors(IEnumerable<CadBlueprintDiagnostic> diagnostics) =>
        diagnostics.Any(d => d.Severity == CadBlueprintDiagnosticSeverity.Error);
}