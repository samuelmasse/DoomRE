namespace DoomRE;

/// <summary>Frontend-only previous-tic snapshot enabling smooth uncapped-framerate interpolation without touching 35 Hz simulation.</summary>
[Level]
public class LevelRenderSnapshot(WorldSession session, LevelMap map, LevelMobjBag mobjs)
{
    private const int TeleportJumpThreshold = 128 * Fixed16.FracUnit;
    private const float FixedToFloat = 1f / Fixed16.FracUnit;

    private readonly PlayerSnapshot[] prevPlayers = new PlayerSnapshot[WorldSession.MaxPlayers];
    private int[] prevFloorZ = [];
    private int[] prevCeilZ = [];
    private int[] prevScrollX = [];
    private MobjPrev[] prevMobjs = [];
    private int snapshotTick;
    private int subTicYawOffset;

    /// <summary>Gets or sets the live sub-tic visual mouse yaw preview (BAM units) applied between 35 Hz ticks.</summary>
    public ref int SubTicYawOffset => ref subTicYawOffset;

    /// <summary>Advances the previous-tic angle for <paramref name="mobjSlot"/> by a committed mouse yaw delta to prevent 35 Hz sawtooth snap-back.</summary>
    public void ApplyCommittedMouseYaw(int mobjSlot, int bamDelta)
    {
        if (bamDelta != 0 && (uint)mobjSlot < (uint)prevMobjs.Length && prevMobjs[mobjSlot].Stamp == snapshotTick)
            prevMobjs[mobjSlot].Angle += (uint)bamDelta;
    }

    /// <summary>Initializes snapshot arrays for the newly loaded map and records initial poses.</summary>
    public void Initialize()
    {
        prevFloorZ = new int[map.Sectors.Length];
        prevCeilZ = new int[map.Sectors.Length];
        prevScrollX = new int[map.Sidedefs.Length];
        prevMobjs = new MobjPrev[Math.Max(256, mobjs.Ents.Length * 2)];
        snapshotTick = 0;
        subTicYawOffset = 0;
        CaptureBeforeTick();
    }

    /// <summary>Captures current sector heights, scrolling walls, player views, and Mobj poses immediately before a 35 Hz tick.</summary>
    public void CaptureBeforeTick()
    {
        snapshotTick++;
        subTicYawOffset = 0;

        for (var i = 0; i < map.Sectors.Length; i++)
        {
            var m = map.Sectors[i].Metrics;
            prevFloorZ[i] = m.FloorHeight;
            prevCeilZ[i] = m.CeilingHeight;
        }

        for (var i = 0; i < map.Sidedefs.Length; i++)
            prevScrollX[i] = map.Sidedefs[i].TextureOffset.X;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i])
                continue;

            var p = session.Players[i];
            prevPlayers[i] = new()
            {
                ViewZ = p.Data.View.ViewZ,
                Psp0 = p.Psprites[0].Offset,
                Psp1 = p.Psprites[1].Offset,
                Valid = true,
            };
        }

        foreach (var mo in mobjs.Ents)
        {
            var slot = mo.Slot;
            EnsureMobjCapacity(slot + 1);
            prevMobjs[slot] = new()
            {
                Position = mo.Position,
                Angle = mo.Angle,
                Stamp = snapshotTick,
            };
        }
    }

    /// <summary>Returns the interpolated floor height in floating-point map units for <paramref name="sectorIdx"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float LerpFloorZ(int sectorIdx, float alpha)
    {
        var curr = map.Sectors[sectorIdx].Metrics.FloorHeight;
        var prev = (uint)sectorIdx < (uint)prevFloorZ.Length ? prevFloorZ[sectorIdx] : curr;
        return (prev + (curr - prev) * alpha) * FixedToFloat;
    }

    /// <summary>Returns the interpolated ceiling height in floating-point map units for <paramref name="sectorIdx"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float LerpCeilZ(int sectorIdx, float alpha)
    {
        var curr = map.Sectors[sectorIdx].Metrics.CeilingHeight;
        var prev = (uint)sectorIdx < (uint)prevCeilZ.Length ? prevCeilZ[sectorIdx] : curr;
        return (prev + (curr - prev) * alpha) * FixedToFloat;
    }

    /// <summary>Returns the interpolated horizontal texture offset in texels for <paramref name="sidedefIdx"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float LerpScrollX(int sidedefIdx, float alpha)
    {
        var curr = map.Sidedefs[sidedefIdx].TextureOffset.X;
        var prev = (uint)sidedefIdx < (uint)prevScrollX.Length ? prevScrollX[sidedefIdx] : curr;
        return (prev + (curr - prev) * alpha) * FixedToFloat;
    }

    /// <summary>Returns the interpolated 3D position and BAM yaw angle for <paramref name="mo"/>.</summary>
    public (Vec3 Pos, uint Angle) LerpMobj(EntMutIdx mo, float alpha)
    {
        var currPos = mo.Position;
        var currAng = mo.Angle;
        var slot = mo.Slot;

        if ((uint)slot >= (uint)prevMobjs.Length || prevMobjs[slot].Stamp != snapshotTick)
            return ((currPos.X * FixedToFloat, currPos.Y * FixedToFloat, currPos.Z * FixedToFloat), currAng);

        var prev = prevMobjs[slot];

        if (Math.Abs(currPos.X - prev.Position.X) > TeleportJumpThreshold
            || Math.Abs(currPos.Y - prev.Position.Y) > TeleportJumpThreshold)
            return ((currPos.X * FixedToFloat, currPos.Y * FixedToFloat, currPos.Z * FixedToFloat), currAng);

        var x = (prev.Position.X + (currPos.X - prev.Position.X) * alpha) * FixedToFloat;
        var y = (prev.Position.Y + (currPos.Y - prev.Position.Y) * alpha) * FixedToFloat;
        var z = (prev.Position.Z + (currPos.Z - prev.Position.Z) * alpha) * FixedToFloat;
        var angDelta = (int)(currAng - prev.Angle);
        var ang = prev.Angle + (uint)(int)(angDelta * alpha);
        return ((x, y, z), ang);
    }

    /// <summary>Returns the interpolated camera eye Z in map units for <paramref name="playerIndex"/>.</summary>
    public float LerpPlayerViewZ(int playerIndex, float alpha)
    {
        var curr = session.Players[playerIndex].Data.View.ViewZ;
        var prev = (uint)playerIndex < (uint)prevPlayers.Length && prevPlayers[playerIndex].Valid
            ? prevPlayers[playerIndex].ViewZ
            : curr;

        if (Math.Abs(curr - prev) > TeleportJumpThreshold)
            return curr * FixedToFloat;

        return (prev + (curr - prev) * alpha) * FixedToFloat;
    }

    /// <summary>Returns the interpolated HUD weapon psprite offset in logical pixels for <paramref name="pspriteIndex"/> (0 or 1).</summary>
    public Vec2 LerpPspriteOffset(int playerIndex, int pspriteIndex, float alpha)
    {
        var curr = session.Players[playerIndex].Psprites[pspriteIndex].Offset;

        if ((uint)playerIndex >= (uint)prevPlayers.Length || !prevPlayers[playerIndex].Valid)
            return (curr.X * FixedToFloat, curr.Y * FixedToFloat);

        var prev = pspriteIndex == 0 ? prevPlayers[playerIndex].Psp0 : prevPlayers[playerIndex].Psp1;

        if (Math.Abs(curr.Y - prev.Y) > 64 * Fixed16.FracUnit)
            return (curr.X * FixedToFloat, curr.Y * FixedToFloat);

        var x = (prev.X + (curr.X - prev.X) * alpha) * FixedToFloat;
        var y = (prev.Y + (curr.Y - prev.Y) * alpha) * FixedToFloat;
        return (x, y);
    }

    private void EnsureMobjCapacity(int required)
    {
        if (required <= prevMobjs.Length)
            return;

        var grown = new MobjPrev[BitOperations.RoundUpToPowerOf2((uint)required)];
        prevMobjs.AsSpan().CopyTo(grown);
        prevMobjs = grown;
    }

    private struct MobjPrev
    {
        public Vec3i Position;
        public uint Angle;
        public int Stamp;
    }

    private struct PlayerSnapshot
    {
        public int ViewZ;
        public Vec2i Psp0;
        public Vec2i Psp1;
        public bool Valid;
    }
}
