namespace DoomRE;

/// <summary>Orchestrates DOOM's front-to-back BSP traversal, wall, visplane, sky, and sprite rendering passes.</summary>
[Level]
public class LevelBspRenderer(
    LevelMap map,
    LevelThinkerOrder thinkers,
    BspViewContext view,
    BspPlanePass planes,
    BspSegPass segs,
    BspSpritePass sprites)
{
    public const int StatusBarHeight = 32;

    private int activeBlocks = -1;
    private int viewerSlot = -1;
    private int lastSubsectors;
    private double lastRenderMs;

    /// <summary>Gets the number of BSP subsectors traversed in the last rendered frame.</summary>
    public int LastSubsectorCount => lastSubsectors;
    /// <summary>Gets the CPU duration in milliseconds of the last rendered player view.</summary>
    public double LastRenderMs => lastRenderMs;

    /// <summary>Initializes viewport tables for the default status-bar layout (10 blocks = 320x168).</summary>
    public void Initialize() => EnsureViewBlocks(10);

    /// <summary>Renders the active player view into <see cref="AppFrameBuffer"/>.</summary>
    public void RenderPlayerView(WorldPlayerSession player, int viewBlocks)
    {
        if (!thinkers.TryGet(player.Data.MobjSlot, out var mobj))
            return;

        var startTicks = Stopwatch.GetTimestamp();
        EnsureViewBlocks(viewBlocks);
        viewerSlot = mobj.Slot;
        lastSubsectors = 0;
        var pos = mobj.Position;
        var eye = new Vec3i(pos.X, pos.Y, player.Data.View.ViewZ);

        map.ValidCount++;
        view.BeginFrame(eye, mobj.Angle, player.Data.View.ExtraLight, player.Data.View.FixedColormap);
        segs.Clear();
        planes.Clear();
        sprites.Clear();

        if (map.Nodes.Length > 0)
            RenderBspNode(map.Nodes.Length - 1);
        else if (map.Subsectors.Length > 0)
            RenderSubsector(0);

        planes.DrawPlanes();
        sprites.DrawMasked(player, map.Sectors[mobj.Sector]);
        lastRenderMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
    }

    private void EnsureViewBlocks(int blocks)
    {
        var clamped = Math.Clamp(blocks, AppUserSettings.MinScreenBlocks, AppUserSettings.MaxScreenBlocks);

        if (clamped == activeBlocks)
            return;

        activeBlocks = clamped;
        Vec2i viewOrigin;
        Vec2i viewSize;

        if (clamped >= 10)
        {
            var height = clamped == 11 ? AppFrameBuffer.DefaultHeight : AppFrameBuffer.DefaultHeight - StatusBarHeight;
            viewOrigin = Vec2i.Zero;
            viewSize = (AppFrameBuffer.DefaultWidth, height);
        }
        else
        {
            var viewW = clamped * 32;
            var viewH = (clamped * (AppFrameBuffer.DefaultHeight - StatusBarHeight) / 10) & ~7;
            var vx = (AppFrameBuffer.DefaultWidth - viewW) / 2;
            var vy = (AppFrameBuffer.DefaultHeight - StatusBarHeight - viewH) / 2;
            viewOrigin = (vx, vy);
            viewSize = (viewW, viewH);
        }

        view.SetupViewport(viewOrigin, viewSize);
        planes.Resize(viewSize.Y);
        segs.Resize(viewSize);
        sprites.Resize(viewSize.X);
    }

    private void RenderBspNode(int nodeNum)
    {
        if ((nodeNum & WadMapNode.SubsectorFlag) != 0)
        {
            RenderSubsector(nodeNum == -1 ? 0 : nodeNum & ~WadMapNode.SubsectorFlag);
            return;
        }

        ref readonly var node = ref map.Nodes[nodeNum];
        var side = Fixed16.PointOnSide((view.Camera.Position.X, view.Camera.Position.Y), node.Origin, node.Delta);
        RenderBspNode(side == 0 ? node.RightChild : node.LeftChild);

        var backBox = side == 0 ? node.LeftBox : node.RightBox;

        if (segs.CheckBBox(backBox))
            RenderBspNode(side == 0 ? node.LeftChild : node.RightChild);
    }

    private void RenderSubsector(int subsectorIndex)
    {
        lastSubsectors++;
        ref readonly var sub = ref map.Subsectors[subsectorIndex];
        var sector = map.Sectors[sub.Sector];
        var vz = view.Camera.Position.Z;

        var floorPlane = sector.Metrics.FloorHeight < vz
            ? planes.FindPlane(sector.Metrics.FloorHeight, sector.Metrics.FloorPic, sector.Metrics.LightLevel)
            : null;
        var ceilingPlane = sector.Metrics.CeilingHeight > vz || sector.Metrics.CeilingPic == map.SkyFlatIndex
            ? planes.FindPlane(sector.Metrics.CeilingHeight, sector.Metrics.CeilingPic, sector.Metrics.LightLevel)
            : null;

        sprites.AddSprites(sector, viewerSlot);
        var endSeg = sub.FirstSeg + sub.SegCount;

        for (var i = sub.FirstSeg; i < endSeg; i++)
            segs.AddLine(i, sector, ref floorPlane, ref ceilingPlane);
    }
}
