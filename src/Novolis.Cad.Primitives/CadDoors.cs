using System.Numerics;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Door assemblies: a clear opening plus one or more swinging or sliding leaves.</summary>
public static class CadDoors
{
    public static bool IsDoor(CadEntity entity) =>
        entity.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase)
        && (entity.OpeningType is "door" or "ramp" or "hatch" or "sliding"
            || entity.Leaves is { Count: > 0 });

    /// <summary>Give every leafless door, hatch, ramp, or slider an operable leaf.</summary>
    public static void EnsureLeaves(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
            EnsureLeaves(entity);
    }

    /// <summary>
    /// Build a leaf from the opening footprint when the CAD file stored a hole
    /// instead of a swinging or sliding leaf. Returns true when a leaf was added.
    /// </summary>
    public static bool EnsureLeaves(CadEntity opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (!IsDoor(opening) || opening.Leaves is { Count: > 0 })
            return false;
        if (!TryJambs(opening, out var hinge, out var latch))
            return false;

        var height = opening.Height > 0.05f ? opening.Height : 2.1f;
        var thickness = opening.Thickness > 0.005f ? opening.Thickness : 0.04f;
        var name = string.IsNullOrWhiteSpace(opening.Name) ? "OPENING" : opening.Name!;
        CadLeaf leaf;
        if (string.Equals(opening.OpeningType, "sliding", StringComparison.OrdinalIgnoreCase))
        {
            var along = SillAxis(hinge, latch);
            leaf = SlideLeaf(name + "-LEAF", hinge, latch, height, thickness, "left", -along);
        }
        else if (IsDeckHatch(opening, height))
        {
            var along = SillAxis(hinge, latch);
            leaf = RampLeaf(name, hinge, along, HorizontalDistance(hinge, latch), height, thickness, 90f);
        }
        else
        {
            leaf = ClassicLeaf(name + "-LEAF", hinge, latch, height, thickness, "left", "in", 90f);
        }

        opening.Leaves = [leaf];
        SetOpenPercent(opening, InitialOpenPercent(opening));
        return true;
    }

    /// <summary>Authored open percent from leafState, tags, or closed by default.</summary>
    public static float InitialOpenPercent(CadEntity opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (opening.Leaves is { Count: > 0 })
            return OpenPercent(opening.Leaves[0]);
        if (TryLeafState(opening, out var state))
            return state.Equals("open", StringComparison.OrdinalIgnoreCase) ? 100f : 0f;
        if (opening.Tags is { Count: > 0 })
        {
            if (opening.Tags.Any(tag => tag.Equals("closed", StringComparison.OrdinalIgnoreCase)))
                return 0f;
            if (opening.Tags.Any(tag => tag.Equals("open", StringComparison.OrdinalIgnoreCase)))
                return 100f;
        }

        return 0f;
    }

    public static CadEntity Classic(
        string name,
        Vector3 hinge,
        Vector3 latch,
        float height = 2.1f,
        float thickness = 0.04f,
        string hand = "left",
        string face = "in",
        float maxDegrees = 90f)
    {
        var width = HorizontalDistance(hinge, latch);
        var outward = Outward(hinge, latch, face);
        var leaf = new CadLeaf
        {
            Name = name + "-LEAF",
            Hinge = CadVec.From(hinge),
            Latch = CadVec.From(latch),
            Width = width,
            Height = height,
            Thickness = thickness,
            Hand = hand,
            Face = face,
            Swing = new CadLeafSwing
            {
                Axis = [0f, 1f, 0f],
                Direction = CadVec.From(outward),
                MinDegrees = 0f,
                MaxDegrees = maxDegrees,
            },
        };
        return Opening(name, "door", hinge, latch, height, thickness, [leaf]);
    }

    public static CadEntity French(
        string name,
        Vector3 leftHinge,
        Vector3 rightHinge,
        float height = 2.1f,
        float thickness = 0.04f,
        string face = "in",
        float maxDegrees = 90f)
    {
        var mid = (leftHinge + rightHinge) * 0.5f;
        var inward = Outward(leftHinge, rightHinge, face);
        var left = ClassicLeaf(name + "-LEFT", leftHinge, mid, height, thickness, "left", face, maxDegrees, inward);
        var right = ClassicLeaf(name + "-RIGHT", rightHinge, mid, height, thickness, "right", face, maxDegrees, inward);
        return Opening(name, "door", leftHinge, rightHinge, height, thickness, [left, right]);
    }

    public static CadEntity BradleyRearRamp(
        string name,
        Vector3 sillLeft,
        Vector3 sillRight,
        float height = 1.68f,
        float thickness = 0.08f,
        float maxDegrees = 90f)
    {
        var along = SillAxis(sillLeft, sillRight);
        var leaf = RampLeaf(name, sillLeft, along, Vector3.Distance(sillLeft, sillRight), height, thickness, maxDegrees);
        var door = Opening(name, "ramp", sillLeft, sillRight, height, thickness, [leaf]);
        door.Tags = ["opening", "ramp", "door"];
        return door;
    }

    public static CadEntity Sliding(
        string name,
        Vector3 jambA,
        Vector3 jambB,
        float height = 2.1f,
        float thickness = 0.04f,
        string hand = "left")
    {
        var along = SillAxis(jambA, jambB);
        var slide = hand.Equals("right", StringComparison.OrdinalIgnoreCase) ? along : -along;
        var leaf = SlideLeaf(name + "-LEAF", jambA, jambB, height, thickness, hand, slide);
        var door = Opening(name, "sliding", jambA, jambB, height, thickness, [leaf]);
        door.Tags = ["opening", "sliding", "door"];
        return door;
    }

    public static CadEntity DoubleSliding(
        string name,
        Vector3 leftJamb,
        Vector3 rightJamb,
        float height = 2.1f,
        float thickness = 0.04f)
    {
        var mid = (leftJamb + rightJamb) * 0.5f;
        var along = SillAxis(leftJamb, rightJamb);
        var left = SlideLeaf(name + "-LEFT", leftJamb, mid, height, thickness, "left", -along);
        var right = SlideLeaf(name + "-RIGHT", mid, rightJamb, height, thickness, "right", along);
        var door = Opening(name, "sliding", leftJamb, rightJamb, height, thickness, [left, right]);
        door.Tags = ["opening", "sliding", "door"];
        return door;
    }

    public static void SetDegrees(CadEntity door, float degrees, int leafIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.Leaves is not { Count: > 0 } || leafIndex < 0 || leafIndex >= door.Leaves.Count)
            throw new InvalidOperationException("Door has no leaf at that index.");
        var swing = door.Leaves[leafIndex].Swing;
        swing.Degrees = swing.Clamp(degrees);
    }

    public static void SetPercent(CadEntity door, float percent, int leafIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.Leaves is not { Count: > 0 } || leafIndex < 0 || leafIndex >= door.Leaves.Count)
            throw new InvalidOperationException("Door has no leaf at that index.");
        var swing = door.Leaves[leafIndex].Swing;
        if (!swing.IsSlide)
            throw new InvalidOperationException("Leaf does not slide.");
        swing.Percent = swing.ClampPercent(percent);
    }

    /// <summary>Open a leaf to a percent of its allowed sweep or slide. 0 is closed, 100 is the limit.</summary>
    public static void SetOpenPercent(CadEntity door, float percent, int leafIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.Leaves is not { Count: > 0 } || leafIndex < 0 || leafIndex >= door.Leaves.Count)
            throw new InvalidOperationException("Door has no leaf at that index.");
        var swing = door.Leaves[leafIndex].Swing;
        var open = percent < 0f ? 0f : percent > 100f ? 100f : percent;
        if (swing.IsSlide)
        {
            var span = swing.MaxPercent - swing.MinPercent;
            swing.Percent = swing.ClampPercent(swing.MinPercent + span * (open / 100f));
            return;
        }

        var range = swing.MaxDegrees - swing.MinDegrees;
        swing.Degrees = swing.Clamp(swing.MinDegrees + range * (open / 100f));
    }

    public static bool TryClearSize(CadEntity opening, out float width, out float height)
    {
        width = 0f;
        height = opening.Height;
        if (!opening.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase))
            return false;

        if (opening.Properties is not null
            && opening.Properties.TryGetValue("clearWidth", out var stamped)
            && stamped.ValueKind == JsonValueKind.Number)
            width = stamped.GetSingle();
        else if (opening.Leaves is { Count: > 0 })
            width = opening.Leaves.Sum(leaf => leaf.Width);

        if (opening.Properties is not null
            && opening.Properties.TryGetValue("clearHeight", out var stampedHeight)
            && stampedHeight.ValueKind == JsonValueKind.Number)
            height = stampedHeight.GetSingle();

        return width > 0f || height > 0f;
    }

    public static bool TrySetClearSize(CadEntity opening, string field, float value)
    {
        if (!opening.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase) || value <= 0f)
            return false;

        var key = field.Trim().ToLowerInvariant();
        if (key is "clearheight" or "height" or "openingheight")
        {
            opening.Height = value;
            if (opening.Leaves is { Count: > 0 })
            {
                foreach (var leaf in opening.Leaves)
                    leaf.Height = value;
            }

            StampClear(opening, clearHeight: value);
            return true;
        }

        if (key is not ("clearwidth" or "width" or "openingwidth"))
            return false;

        if (!TryClearSize(opening, out var current, out _) || current <= 1e-6f)
            return false;

        var scale = value / current;
        if (opening.Leaves is { Count: > 0 })
        {
            foreach (var leaf in opening.Leaves)
                leaf.Width *= scale;
        }

        StampClear(opening, clearWidth: value);
        return true;
    }

    private static void StampClear(CadEntity opening, float? clearWidth = null, float? clearHeight = null)
    {
        opening.Properties ??= new Dictionary<string, JsonElement>();
        if (clearWidth is { } width)
            opening.Properties["clearWidth"] = JsonSerializer.SerializeToElement(width);
        if (clearHeight is { } height)
            opening.Properties["clearHeight"] = JsonSerializer.SerializeToElement(height);
    }

    public static float OpenPercent(CadLeaf leaf)
    {
        ArgumentNullException.ThrowIfNull(leaf);
        var swing = leaf.Swing;
        if (swing.IsSlide)
        {
            var span = swing.MaxPercent - swing.MinPercent;
            return span <= 1e-6f ? 0f : (swing.ClampPercent(swing.Percent) - swing.MinPercent) / span * 100f;
        }

        var range = swing.MaxDegrees - swing.MinDegrees;
        return range <= 1e-6f ? 0f : (swing.Clamp(swing.Degrees) - swing.MinDegrees) / range * 100f;
    }

    public static void Validate(CadEntity door)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (!IsDoor(door))
            throw new InvalidOperationException("Entity is not a door, hatch, or ramp.");
        if (door.Leaves is not { Count: > 0 })
            throw new InvalidOperationException($"Door '{door.Name}' has no leaves.");
        foreach (var leaf in door.Leaves)
        {
            if (leaf.Width <= 0f || leaf.Height <= 0f)
                throw new InvalidOperationException($"Leaf '{leaf.Name}' needs a positive width and height.");
            if (leaf.Swing.IsSlide)
            {
                if (leaf.Swing.TravelMeters <= 0f)
                    throw new InvalidOperationException($"Leaf '{leaf.Name}' needs a positive slide travel.");
                if (leaf.Swing.MaxPercent < leaf.Swing.MinPercent)
                    throw new InvalidOperationException($"Leaf '{leaf.Name}' slide range is inverted.");
                continue;
            }

            if (leaf.Swing.MaxDegrees < leaf.Swing.MinDegrees)
                throw new InvalidOperationException($"Leaf '{leaf.Name}' swing range is inverted.");
        }
    }

    private static Vector3 SillAxis(Vector3 sillLeft, Vector3 sillRight)
    {
        var along = sillRight - sillLeft;
        return along.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(along);
    }

    private static CadLeaf RampLeaf(
        string name,
        Vector3 sillLeft,
        Vector3 along,
        float width,
        float height,
        float thickness,
        float maxDegrees)
    {
        var outward = Vector3.Cross(along, Vector3.UnitY);
        if (outward.LengthSquared() < 1e-8f)
            outward = Vector3.UnitZ;
        else
            outward = Vector3.Normalize(outward);
        return new CadLeaf
        {
            Name = name + "-RAMP",
            Hinge = CadVec.From(sillLeft),
            Latch = CadVec.From(sillLeft + Vector3.UnitY * height),
            Width = width,
            Height = height,
            Thickness = thickness,
            Hand = "bottom",
            Face = "out",
            Swing = new CadLeafSwing
            {
                Axis = CadVec.From(along),
                Direction = CadVec.From(outward),
                MinDegrees = 0f,
                MaxDegrees = maxDegrees,
            },
        };
    }

    private static CadLeaf SlideLeaf(
        string name,
        Vector3 hinge,
        Vector3 latch,
        float height,
        float thickness,
        string hand,
        Vector3 direction)
    {
        var width = HorizontalDistance(hinge, latch);
        return new CadLeaf
        {
            Name = name,
            Hinge = CadVec.From(hinge),
            Latch = CadVec.From(latch),
            Width = width,
            Height = height,
            Thickness = thickness,
            Hand = hand,
            Face = "in",
            Swing = new CadLeafSwing
            {
                Mode = "slide",
                Axis = [0f, 1f, 0f],
                Direction = CadVec.From(direction),
                MinDegrees = 0f,
                MaxDegrees = 0f,
                TravelMeters = width,
                MinPercent = 0f,
                MaxPercent = 100f,
            },
        };
    }

    private static CadLeaf ClassicLeaf(
        string name,
        Vector3 hinge,
        Vector3 latch,
        float height,
        float thickness,
        string hand,
        string face,
        float maxDegrees,
        Vector3? direction = null)
    {
        var outward = direction ?? Outward(hinge, latch, face);
        return new CadLeaf
        {
            Name = name,
            Hinge = CadVec.From(hinge),
            Latch = CadVec.From(latch),
            Width = HorizontalDistance(hinge, latch),
            Height = height,
            Thickness = thickness,
            Hand = hand,
            Face = face,
            Swing = new CadLeafSwing
            {
                Axis = [0f, 1f, 0f],
                Direction = CadVec.From(outward),
                MinDegrees = 0f,
                MaxDegrees = maxDegrees,
            },
        };
    }

    private static CadEntity Opening(
        string name,
        string openingType,
        Vector3 a,
        Vector3 b,
        float height,
        float thickness,
        List<CadLeaf> leaves)
    {
        var min = Vector3.Min(a, b);
        var max = Vector3.Max(a, b);
        var pad = MathF.Max(0.02f, thickness * 0.5f);
        return new CadEntity
        {
            Kind = "opening",
            Name = name,
            OpeningType = openingType,
            Height = height,
            Thickness = thickness,
            Footprint =
            [
                CadVec.From(new Vector3(min.X - pad, a.Y, min.Z - pad)),
                CadVec.From(new Vector3(max.X + pad, a.Y, min.Z - pad)),
                CadVec.From(new Vector3(max.X + pad, a.Y, max.Z + pad)),
                CadVec.From(new Vector3(min.X - pad, a.Y, max.Z + pad)),
            ],
            Leaves = leaves,
            Tags = ["opening", openingType],
            Properties = new Dictionary<string, JsonElement>
            {
                ["clearWidth"] = JsonSerializer.SerializeToElement(HorizontalDistance(a, b)),
                ["clearHeight"] = JsonSerializer.SerializeToElement(height),
            },
        };
    }

    private static Vector3 Outward(Vector3 hinge, Vector3 latch, string face)
    {
        var along = latch - hinge;
        along.Y = 0f;
        if (along.LengthSquared() < 1e-8f)
            along = Vector3.UnitX;
        along = Vector3.Normalize(along);
        var outward = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, along));
        return face.Equals("out", StringComparison.OrdinalIgnoreCase) ? outward : -outward;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var d = b - a;
        d.Y = 0f;
        return d.Length();
    }

    private static bool IsDeckHatch(CadEntity opening, float height) =>
        string.Equals(opening.OpeningType, "hatch", StringComparison.OrdinalIgnoreCase)
        && height < 1.5f
        && FootprintYSpan(opening) < 0.15f;

    private static float FootprintYSpan(CadEntity opening)
    {
        if (opening.Footprint is not { Count: > 0 })
            return 0f;
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var point in opening.Footprint)
        {
            var y = CadVec.To(point).Y;
            if (y < min) min = y;
            if (y > max) max = y;
        }

        return max - min;
    }

    private static bool TryJambs(CadEntity opening, out Vector3 hinge, out Vector3 latch)
    {
        hinge = default;
        latch = default;
        var points = new List<Vector3>();
        if (opening.Footprint is { Count: > 0 })
        {
            foreach (var point in opening.Footprint)
                points.Add(CadVec.To(point));
        }
        else
        {
            if (opening.A is { Length: >= 3 })
                points.Add(CadVec.To(opening.A));
            if (opening.B is { Length: >= 3 })
                points.Add(CadVec.To(opening.B));
        }

        if (points.Count < 2)
            return false;

        var sillY = points.Min(point => point.Y);
        var sill = points.Where(point => MathF.Abs(point.Y - sillY) <= 0.05f).ToList();
        if (sill.Count < 2)
            sill = points;

        var best = 0f;
        for (var i = 0; i < sill.Count; i++)
        {
            for (var j = i + 1; j < sill.Count; j++)
            {
                var span = HorizontalDistance(sill[i], sill[j]);
                if (span <= best)
                    continue;
                best = span;
                hinge = sill[i];
                latch = sill[j];
            }
        }

        return best > 0.02f;
    }

    private static bool TryLeafState(CadEntity opening, out string state)
    {
        state = "";
        if (opening.Properties is null)
            return false;
        if (!opening.Properties.TryGetValue("leafState", out var raw))
            return false;
        state = raw.ValueKind == JsonValueKind.String ? raw.GetString() ?? "" : raw.ToString();
        return !string.IsNullOrWhiteSpace(state);
    }
}
