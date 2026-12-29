namespace Novolis.Cad.Atlas;

/// <summary>Drawing-set companion. File extension <c>.cadatlas.json</c>.</summary>
public sealed class CadAtlasDocument
{
    public string Format { get; set; } = "novolis.cad.atlas";

    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = "Untitled";

    public string Document { get; set; } = "";

    public string? Spec { get; set; }

    public string? Title { get; set; }

    public float? StationOriginM { get; set; }

    public string StationAxis { get; set; } = "z";

    public List<string>? OmitProperties { get; set; }

    public List<string>? IncludeMeshes { get; set; }

    public List<CadAtlasPaletteRule>? Palette { get; set; }

    public int DefaultColor { get; set; } = 0x83ADC5;

    public int? ShadeNoiseRgb { get; set; }

    public List<string>? Outputs { get; set; }

    public List<CadAtlasLabelRule>? Labels { get; set; }

    public List<CadAtlasCallout>? Callouts { get; set; }

    public CadAtlasTicks? StationTicks { get; set; }

    public List<string>? AlwaysLabelSpaces { get; set; }

    public List<CadAtlasSheet> Sheets { get; set; } = [];

    public List<CadAtlasExpand>? Expand { get; set; }

    public List<CadAtlasStep>? Steps { get; set; }
}

public sealed class CadAtlasStep
{
    public CadAtlasSheet? Sheet { get; set; }

    public CadAtlasExpand? Expand { get; set; }
}

public sealed class CadAtlasLabelRule
{
    public string Name { get; set; } = "";

    public string Text { get; set; } = "";
}

public sealed class CadAtlasCallout
{
    public string Entity { get; set; } = "";

    public string Text { get; set; } = "";
}

public sealed class CadAtlasTicks
{
    public float From { get; set; }

    public float To { get; set; }

    public float Step { get; set; } = 5;

    public string Caption { get; set; } = "";
}

public sealed class CadAtlasPaletteRule
{
    public string? NamePrefix { get; set; }

    public string? NameContains { get; set; }

    public string? NameEquals { get; set; }

    public int Rgb { get; set; }
}

public sealed class CadAtlasFilter
{
    public List<string>? NamePrefix { get; set; }

    public List<string>? NameContains { get; set; }

    public List<string>? NameSuffix { get; set; }

    public List<string>? NameEquals { get; set; }

    public List<string>? Tags { get; set; }

    public List<string>? Layers { get; set; }

    public List<string>? Spaces { get; set; }

    public List<string>? Assemblies { get; set; }

    public List<Guid>? EntityIds { get; set; }

    public List<string>? HasProperty { get; set; }

    public int? Level { get; set; }

    public List<CadAtlasFilter>? Any { get; set; }
}

public sealed class CadAtlasCrop
{
    public float[]? Min { get; set; }

    public float[]? Max { get; set; }

    public string? Entity { get; set; }

    public float[]? PadMin { get; set; }

    public float[]? PadMax { get; set; }
}

public sealed class CadAtlasCropRule
{
    public CadAtlasFilter? Match { get; set; }

    public CadAtlasCrop? Crop { get; set; }

    public float[]? PadMin { get; set; }

    public float[]? PadMax { get; set; }

    public float? MaxX { get; set; }

    public float? MinX { get; set; }
}

public sealed class CadAtlasBand
{
    public string Axis { get; set; } = "y";

    public float? Min { get; set; }

    public float? Max { get; set; }

    public float? Floor { get; set; }

    public float Height { get; set; } = 1.25f;
}

public sealed class CadAtlasSection
{
    public string Axis { get; set; } = "y";

    public float? Offset { get; set; }

    public float? Station { get; set; }
}

public sealed class CadAtlasSheet
{
    public string? Id { get; set; }

    public string Group { get; set; } = "";

    public string Title { get; set; } = "";

    public string Subject { get; set; } = "all";

    public string? Selection { get; set; }

    public string? Space { get; set; }

    public string? Assembly { get; set; }

    public List<string>? Entities { get; set; }

    public CadAtlasFilter? Include { get; set; }

    public CadAtlasFilter? Exclude { get; set; }

    public List<string>? OmitProperties { get; set; }

    public CadAtlasCrop? Crop { get; set; }

    public List<CadAtlasCropRule>? CropRules { get; set; }

    public CadAtlasBand? Band { get; set; }

    public CadAtlasSection? Section { get; set; }

    public string Layout { get; set; } = "standard";

    public string? Note { get; set; }

    public string? WhenProperty { get; set; }

    public CadAtlasModule? Module { get; set; }

    public CadAtlasPassage? Passage { get; set; }

    public CadAtlasHold? Hold { get; set; }

    public Dictionary<string, int>? RequireCount { get; set; }

    public List<string>? RequireNames { get; set; }
}

public sealed class CadAtlasModule
{
    public List<string>? LidNamePrefixes { get; set; }

    public float[]? LidPadMin { get; set; }

    public float[]? LidPadMax { get; set; }

    public string DoorNameSuffix { get; set; } = "-swing-leaf";

    public string RotorNameSuffix { get; set; } = "-rotor";

    public string OpeningProperty { get; set; } = "closureFor";

    public string? FrameNamePrefix { get; set; }

    public float[]? FramePad { get; set; }

    public List<string>? CropNamePrefix { get; set; }

    public List<string>? CropNameContains { get; set; }

    public string? RequireNameContains { get; set; }

    public string? RequireNamePrefix { get; set; }

    public int RequireNamePrefixCount { get; set; }
}

public sealed class CadAtlasPassage
{
    public string SheetNamePrefix { get; set; } = "passage-sheet-";

    public string? SheetExcludeContains { get; set; }

    public float[]? PadMin { get; set; }

    public float[]? PadMax { get; set; }

    public bool Side { get; set; }

    public float? XMin { get; set; }

    public float? XMax { get; set; }

    public List<string>? ExcludeNamePrefix { get; set; }

    public List<string>? ExcludeNameContains { get; set; }

    public List<string>? ExcludeNameSuffix { get; set; }

    public float? FaceTopMaxX { get; set; }

    public float? FaceTopMinX { get; set; }

    public string? RequireProperty { get; set; }

    public string? PostNameContains { get; set; }

    public string? PostNameSuffix { get; set; }

    public int PostCount { get; set; }
}

public sealed class CadAtlasHold
{
    public List<string>? OmitProperties { get; set; }

    public List<string>? ExcludeNamePrefix { get; set; }

    public string? CropNamePrefix { get; set; }

    public CadAtlasCrop? Crop { get; set; }
}

public sealed class CadAtlasExpand
{
    public string Kind { get; set; } = "";

    public string? Group { get; set; }

    public string? DefaultGroup { get; set; }

    public string? DefaultNote { get; set; }

    public List<CadAtlasGroupRule>? GroupIfTitleContains { get; set; }

    public List<string>? OmitProperties { get; set; }

    public string? Property { get; set; }

    public List<string>? Values { get; set; }

    public float? OriginM { get; set; }

    public string Axis { get; set; } = "z";

    public List<CadAtlasBandDecl>? Bands { get; set; }

    public List<CadAtlasRecipe>? Recipes { get; set; }
}

public sealed class CadAtlasGroupRule
{
    public string Contains { get; set; } = "";

    public string Group { get; set; } = "";
}

public sealed class CadAtlasBandDecl
{
    public string Title { get; set; } = "";

    public float Floor { get; set; }

    public float Height { get; set; } = 1.25f;

    public int? Level { get; set; }
}

public sealed class CadAtlasRecipe
{
    public List<string>? WhenNameSuffix { get; set; }

    public List<string>? WhenHasNamePrefix { get; set; }

    public List<string>? WhenHasNameContains { get; set; }

    public string? Group { get; set; }

    public string? Layout { get; set; }

    public CadAtlasModule? Module { get; set; }

    public CadAtlasPassage? Passage { get; set; }

    public CadAtlasHold? Hold { get; set; }

    public CadAtlasSheet? Also { get; set; }
}

public sealed class CadAtlasIndexRow
{
    public string Id { get; set; } = "";

    public string Reference { get; set; } = "";

    public string Title { get; set; } = "";

    public string Group { get; set; } = "";

    public string Plate { get; set; } = "";

    public string Image { get; set; } = "";

    public string PlateSvg { get; set; } = "";

    public string ImageSvg { get; set; } = "";

    public List<Guid> Entities { get; set; } = [];

    public string Source { get; set; } = "";
}
