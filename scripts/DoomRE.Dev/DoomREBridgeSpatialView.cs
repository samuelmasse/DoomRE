namespace DoomRE;

/// <summary>Exposes DOOM's Z-up player camera and 3D map-unit bounds for mobjs and active sector thinkers to AlvorBridge.</summary>
public class DoomREBridgeSpatialView(DoomREBridgeLookup lookup, RootCanvas canvas) : IBridgeSpatialView
{
    /// <inheritdoc />
    public bool TryCaptureCamera(InjectorScope scope, out BridgeCameraSnapshot camera)
    {
        if (scope is not LevelScope level || !lookup.TryGetConsolePlayer(level, out _, out var player, out var mo))
        {
            camera = default;
            return false;
        }

        var eye = new Vec3(
            mo.Position.X * DoomREBridgeLookup.InvFracUnit,
            mo.Position.Y * DoomREBridgeLookup.InvFracUnit,
            player.Data.View.ViewZ * DoomREBridgeLookup.InvFracUnit);
        var forward = lookup.BamToForward(mo.Angle);
        var size = canvas.Size;
        var width = (int)Math.Max(1u, size.X);
        var height = (int)Math.Max(1u, size.Y);
        var aspect = (float)width / height;
        var fovY = 2f * MathF.Atan(1f / Math.Max(0.5f, aspect));

        camera = new(
            eye,
            forward,
            Vec3.UnitZ,
            Vec3.UnitZ,
            fovY,
            width,
            height,
            (Ent)mo);
        return true;
    }

    /// <inheritdoc />
    public bool TryGetTransform(InjectorScope scope, Ent ent, out BridgeEntTransform transform)
    {
        if (scope is not LevelScope level)
        {
            transform = default;
            return false;
        }

        if (ent.HasIsMobj && ent.IsMobj && ent.HasPosition)
            return TryGetMobjTransform(ent, out transform);

        if (ent.HasIsSectorThinker && ent.IsSectorThinker && ent.HasSectorThinker)
            return TryGetSectorThinkerTransform(level, ent, out transform);

        transform = default;
        return false;
    }

    private bool TryGetMobjTransform(Ent ent, out BridgeEntTransform transform)
    {
        var basePos = lookup.ToWorldPos(ent.Position);
        var radius = ent.HasRadius && ent.Radius > 0 ? ent.Radius * DoomREBridgeLookup.InvFracUnit : 16f;
        var height = ent.HasHeight && ent.Height > 0 ? ent.Height * DoomREBridgeLookup.InvFracUnit : 16f;
        var center = new Vec3(basePos.X, basePos.Y, basePos.Z + height * 0.5f);
        var min = new Vec3(basePos.X - radius, basePos.Y - radius, basePos.Z);
        var max = new Vec3(basePos.X + radius, basePos.Y + radius, basePos.Z + height);
        Vec3? forward = ent.HasAngle ? lookup.BamToForward(ent.Angle) : null;
        var boundRadius = MathF.Max(8f, MathF.Max(radius, height * 0.5f));

        transform = new(center, forward, boundRadius, new Box3(min, max));
        return true;
    }

    private bool TryGetSectorThinkerTransform(LevelScope level, Ent ent, out BridgeEntTransform transform)
    {
        var map = lookup.FindService<LevelMap>(level);
        var secIdx = ent.SectorThinker.SectorIndex;

        if (map == null || (uint)secIdx >= (uint)map.Sectors.Length)
        {
            transform = default;
            return false;
        }

        var sector = map.Sectors[secIdx];
        var origin = sector.Audio.SoundOrigin;
        var floorZ = sector.Metrics.FloorHeight * DoomREBridgeLookup.InvFracUnit;
        var ceilZ = sector.Metrics.CeilingHeight * DoomREBridgeLookup.InvFracUnit;
        var center = new Vec3(
            origin.X * DoomREBridgeLookup.InvFracUnit,
            origin.Y * DoomREBridgeLookup.InvFracUnit,
            (floorZ + ceilZ) * 0.5f);
        var min = new Vec3(center.X - 24f, center.Y - 24f, MathF.Min(floorZ, ceilZ));
        var max = new Vec3(center.X + 24f, center.Y + 24f, MathF.Max(floorZ, ceilZ + 8f));

        transform = new(center, null, 28f, new Box3(min, max));
        return true;
    }
}
