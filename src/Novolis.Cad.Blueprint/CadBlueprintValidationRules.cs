namespace Novolis.Cad.Blueprint;

internal static class CadBlueprintValidationRules
{
    internal static void ValidateHeader(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        if (!string.Equals(blueprint.Format, CadBlueprintJson.FormatId, StringComparison.Ordinal))
        {
            list.Add(CadBlueprintValidatorDiagnostics.Err(
                "BP001",
                $"Format must be '{CadBlueprintJson.FormatId}', got '{blueprint.Format}'.",
                "format"));
        }

        if (blueprint.SchemaVersion < 1)
        {
            list.Add(CadBlueprintValidatorDiagnostics.Err(
                "BP002",
                $"SchemaVersion must be >= 1, got {blueprint.SchemaVersion}.",
                "schemaVersion"));
        }

        if (string.IsNullOrWhiteSpace(blueprint.Name))
            list.Add(CadBlueprintValidatorDiagnostics.Warn("BP003", "Blueprint name is empty.", "name"));

        if (blueprint.UnitScaleMeters <= 0)
            list.Add(CadBlueprintValidatorDiagnostics.Err("BP004", "UnitScaleMeters must be > 0.", "unitScaleMeters"));
    }

    internal static HashSet<int> ValidateLevels(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        var levelIndexes = blueprint.Levels.Select(l => l.Index).ToHashSet();
        if (blueprint.Levels.Count == 0)
            list.Add(CadBlueprintValidatorDiagnostics.Warn("BP010", "No levels defined.", "levels"));

        foreach (var idx in blueprint.Levels.GroupBy(l => l.Index).Where(g => g.Count() > 1).Select(g => g.Key))
            list.Add(CadBlueprintValidatorDiagnostics.Err("BP011", $"Duplicate level index {idx}.", "levels"));
        return levelIndexes;
    }

    internal static void ValidateEntityIds(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        CadBlueprintValidatorDiagnostics.CheckGuidDupes(list, blueprint.Walls.Select(w => w.Id), "walls", "BP020");
        CadBlueprintValidatorDiagnostics.CheckGuidDupes(list, blueprint.Spaces.Select(s => s.Id), "spaces", "BP021");
        CadBlueprintValidatorDiagnostics.CheckGuidDupes(list, blueprint.Openings.Select(o => o.Id), "openings", "BP022");
        CadBlueprintValidatorDiagnostics.CheckGuidDupes(list, blueprint.Shells.Select(s => s.Id), "shells", "BP023");
    }

    internal static void ValidateWalls(
        CadBlueprint blueprint,
        HashSet<int> levelIndexes,
        List<CadBlueprintDiagnostic> list)
    {
        foreach (var wall in blueprint.Walls)
        {
            if (!levelIndexes.Contains(wall.LevelIndex) && blueprint.Levels.Count > 0)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP030",
                    $"Wall '{wall.Name ?? wall.Id.ToString()}' level {wall.LevelIndex} not in levels[].",
                    $"walls/{wall.Id}"));
            }

            if (wall.A is null || wall.B is null)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP031",
                    $"Wall '{wall.Name ?? wall.Id.ToString()}' missing A/B endpoints.",
                    $"walls/{wall.Id}"));
            }
        }
    }

    internal static void ValidateSpaces(
        CadBlueprint blueprint,
        HashSet<int> levelIndexes,
        List<CadBlueprintDiagnostic> list)
    {
        foreach (var space in blueprint.Spaces)
        {
            if (!levelIndexes.Contains(space.LevelIndex) && blueprint.Levels.Count > 0)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP040",
                    $"Space '{space.Name}' level {space.LevelIndex} not in levels[].",
                    $"spaces/{space.Id}"));
            }

            if (space.Footprint is null || space.Footprint.Count < 3)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP041",
                    $"Space '{space.Name}' missing plan footprint.",
                    $"spaces/{space.Id}"));
            }
        }
    }

    internal static void ValidateOpenings(
        CadBlueprint blueprint,
        HashSet<int> levelIndexes,
        HashSet<Guid> wallIds,
        HashSet<Guid> shellIds,
        List<CadBlueprintDiagnostic> list)
    {
        foreach (var opening in blueprint.Openings)
        {
            if (!levelIndexes.Contains(opening.LevelIndex) && blueprint.Levels.Count > 0)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP050",
                    $"Opening '{opening.Name ?? opening.Id.ToString()}' level {opening.LevelIndex} not in levels[].",
                    $"openings/{opening.Id}"));
            }

            if (opening.HostWallId is { } hw && !wallIds.Contains(hw))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP051",
                    $"Opening '{opening.Name ?? opening.Id.ToString()}' hostWallId {hw} not found in walls[].",
                    $"openings/{opening.Id}"));
            }

            if (opening.HostShellId is { } hs && !shellIds.Contains(hs))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP052",
                    $"Opening '{opening.Name ?? opening.Id.ToString()}' hostShellId {hs} not found in shells[].",
                    $"openings/{opening.Id}"));
            }

            if (opening.HostWallId is null && opening.HostShellId is null)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP053",
                    $"Opening '{opening.Name ?? opening.Id.ToString()}' has no host wall/shell.",
                    $"openings/{opening.Id}"));
            }
        }
    }

    internal static void ValidateShells(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        foreach (var shell in blueprint.Shells)
        {
            if (shell.PlanRing is null || shell.PlanRing.Count < 3)
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP060",
                    $"Shell '{shell.Name}' missing plan ring.",
                    $"shells/{shell.Id}"));
            }
        }
    }

    internal static void ValidatePopulation(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        if (blueprint.Walls.Count == 0 && blueprint.Spaces.Count == 0 && blueprint.Shells.Count == 0)
            list.Add(CadBlueprintValidatorDiagnostics.Warn("BP070", "Blueprint has no walls, spaces, or shells.", null));
    }

    internal static void ValidateSheets(CadBlueprint blueprint, List<CadBlueprintDiagnostic> list)
    {
        var sheetIds = new HashSet<string>(StringComparer.Ordinal);
        for (var si = 0; si < blueprint.Sheets.Count; si++)
            ValidateSheet(blueprint.Sheets[si], si, sheetIds, list);
    }

    private static void ValidateSheet(
        CadBlueprintSheet sheet,
        int sheetIndex,
        HashSet<string> sheetIds,
        List<CadBlueprintDiagnostic> list)
    {
        var prefix = $"sheets[{sheetIndex}]";
        if (string.IsNullOrWhiteSpace(sheet.Id))
        {
            list.Add(CadBlueprintValidatorDiagnostics.Err("BP080", "Sheet id is empty.", prefix));
            return;
        }

        if (!sheetIds.Add(sheet.Id))
            list.Add(CadBlueprintValidatorDiagnostics.Err("BP081", $"Duplicate sheet id '{sheet.Id}'.", prefix));

        var layerIds = ValidateSheetLayers(sheet, prefix, list);
        ValidateSheetLayerPaths(sheet, prefix, layerIds, list);
        ValidateSheetPresets(sheet, prefix, layerIds, list);
    }

    private static HashSet<string> ValidateSheetLayers(
        CadBlueprintSheet sheet,
        string prefix,
        List<CadBlueprintDiagnostic> list)
    {
        var layerIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layer in sheet.Layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Id))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Err(
                    "BP082",
                    $"Sheet '{sheet.Id}' has a layer with empty id.",
                    $"{prefix}/layers"));
                continue;
            }

            if (!layerIds.Add(layer.Id))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Err(
                    "BP083",
                    $"Sheet '{sheet.Id}' duplicate layer id '{layer.Id}'.",
                    $"{prefix}/layers"));
            }
        }

        return layerIds;
    }

    private static void ValidateSheetLayerPaths(
        CadBlueprintSheet sheet,
        string prefix,
        HashSet<string> layerIds,
        List<CadBlueprintDiagnostic> list)
    {
        var folderPaths = sheet.Folders.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var layer in sheet.Layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Path))
                continue;
            var root = layer.Path.Split('/')[0];
            if (folderPaths.Count > 0 && !folderPaths.Contains(root) && !folderPaths.Contains(layer.Path))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Warn(
                    "BP084",
                    $"Sheet '{sheet.Id}' layer '{layer.Id}' path root '{root}' not in folders[].",
                    $"{prefix}/layers"));
            }
        }
    }

    private static void ValidateSheetPresets(
        CadBlueprintSheet sheet,
        string prefix,
        HashSet<string> layerIds,
        List<CadBlueprintDiagnostic> list)
    {
        var presetIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var preset in sheet.Presets)
        {
            if (string.IsNullOrWhiteSpace(preset.Id))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Err(
                    "BP085",
                    $"Sheet '{sheet.Id}' has a preset with empty id.",
                    $"{prefix}/presets"));
                continue;
            }

            if (!presetIds.Add(preset.Id))
            {
                list.Add(CadBlueprintValidatorDiagnostics.Err(
                    "BP086",
                    $"Sheet '{sheet.Id}' duplicate preset id '{preset.Id}'.",
                    $"{prefix}/presets"));
            }

            foreach (var lid in preset.VisibleLayerIds)
            {
                if (!layerIds.Contains(lid))
                {
                    list.Add(CadBlueprintValidatorDiagnostics.Err(
                        "BP087",
                        $"Sheet '{sheet.Id}' preset '{preset.Id}' references unknown layer '{lid}'.",
                        $"{prefix}/presets"));
                }
            }
        }

        if (sheet.DefaultPresetId is { } def && !presetIds.Contains(def) && sheet.Presets.Count > 0)
        {
            list.Add(CadBlueprintValidatorDiagnostics.Err(
                "BP088",
                $"Sheet '{sheet.Id}' defaultPresetId '{def}' not found.",
                prefix));
        }
    }
}

internal static class CadBlueprintValidatorDiagnostics
{
    internal static void CheckGuidDupes(
        List<CadBlueprintDiagnostic> list,
        IEnumerable<Guid> ids,
        string collection,
        string code)
    {
        foreach (var g in ids.GroupBy(x => x).Where(g => g.Count() > 1 && g.Key != Guid.Empty))
            list.Add(Err(code, $"Duplicate id {g.Key} in {collection}.", collection));
    }

    internal static CadBlueprintDiagnostic Err(string code, string message, string? path) =>
        new(CadBlueprintDiagnosticSeverity.Error, code, message, path);

    internal static CadBlueprintDiagnostic Warn(string code, string message, string? path) =>
        new(CadBlueprintDiagnosticSeverity.Warning, code, message, path);
}