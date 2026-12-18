namespace DoomRE;

/// <summary>Projection LUTs, diminishing light tables, and geometric helpers for the software BSP renderer.</summary>
[Level]
public class BspViewContext
{
    public const int LightLevels = 16;
    public const int LightSegShift = 4;
    public const int MaxLightScale = 48;
    public const int LightScaleShift = 12;
    public const int MaxLightZ = 128;
    public const int LightZShift = 20;
    public const int DistMap = 2;
    public const int FieldOfView = 2048;

    private readonly int[] viewAngleToX = new int[BamAngle.FineAngles / 2];
    private readonly int[] scaleLight = new int[LightLevels * MaxLightScale];
    private readonly int[] zLight = new int[LightLevels * MaxLightZ];
    private ViewArrays arrays;
    private BspCameraState camera;
    private ViewScalars scalars;

    /// <summary>Gets mutable access to the current frame's camera and viewport state.</summary>
    public ref BspCameraState Camera => ref camera;
    /// <summary>Gets the 4096-entry fine-angle-to-screen-X table.</summary>
    public int[] ViewAngleToX => viewAngleToX;
    /// <summary>Gets the screen-X-to-view-angle table.</summary>
    public uint[] XToViewAngle => arrays.XToViewAngle;
    /// <summary>Gets per-row inverse vertical slope table for visplane projection.</summary>
    public int[] YSlope => arrays.YSlope;
    /// <summary>Gets per-column secant distance correction table.</summary>
    public int[] DistScale => arrays.DistScale;
    /// <summary>Gets the half-frustum clip angle.</summary>
    public uint ClipAngle => scalars.ClipAngle;
    /// <summary>Gets viewport horizontal center in pixels.</summary>
    public int CenterX => scalars.CenterX;
    /// <summary>Gets viewport vertical center in pixels.</summary>
    public int CenterY => scalars.CenterY;
    /// <summary>Gets 16.16 fixed horizontal center.</summary>
    public int CenterXFrac => scalars.CenterXFrac;
    /// <summary>Gets 16.16 fixed vertical center.</summary>
    public int CenterYFrac => scalars.CenterYFrac;
    /// <summary>Gets 16.16 fixed projection focal length.</summary>
    public int Projection => scalars.Projection;
    /// <summary>Gets 16.16 fixed weapon psprite scale.</summary>
    public int PspriteScale => scalars.PspriteScale;
    /// <summary>Gets 16.16 fixed inverse weapon psprite scale.</summary>
    public int PspriteIScale => scalars.PspriteIScale;

    /// <summary>Precomputes projection, distance, and light tables for a viewport of <paramref name="viewSize"/>.</summary>
    public void SetupViewport(Vec2i viewOrigin, Vec2i viewSize)
    {
        camera.ViewOrigin = viewOrigin;
        camera.ViewSize = viewSize;
        var w = viewSize.X;
        var h = viewSize.Y;

        scalars = new()
        {
            CenterX = w / 2,
            CenterY = h / 2,
            CenterXFrac = Fixed16.FromInt(w / 2),
            CenterYFrac = Fixed16.FromInt(h / 2),
            Projection = Fixed16.FromInt(w / 2),
            PspriteScale = Fixed16.FracUnit * w / AppFrameBuffer.DefaultWidth,
            PspriteIScale = Fixed16.FracUnit * AppFrameBuffer.DefaultWidth / w,
        };

        arrays = new()
        {
            XToViewAngle = new uint[w + 1],
            YSlope = new int[h],
            DistScale = new int[w],
        };

        BuildTextureMapping(w);
        BuildPlaneTables(w, h);
        BuildLightTables(w);
    }

    /// <summary>Sets the active camera pose and frame lighting modifiers.</summary>
    public void BeginFrame(Vec3i eyePos, uint viewAngle, int extraLight, int fixedColormap)
    {
        camera.Position = eyePos;
        camera.Angle = viewAngle;
        camera.ViewSin = DoomTables.Sin(viewAngle);
        camera.ViewCos = DoomTables.Cos(viewAngle);
        camera.ExtraLight = extraLight;
        camera.FixedColormap = fixedColormap;
    }

    /// <summary>Computes the 32-bit BAM angle from the camera to fixed-point <paramref name="point"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint PointToAngle(Vec2i point) =>
        DoomTables.PointToAngle((point.X - camera.Position.X, point.Y - camera.Position.Y));

    /// <summary>Computes the fixed-point distance from the camera to <paramref name="point"/> (<c>R_PointToDist</c>).</summary>
    public int PointToDist(Vec2i point)
    {
        var dx = Math.Abs(point.X - camera.Position.X);
        var dy = Math.Abs(point.Y - camera.Position.Y);

        if (dy > dx)
            (dx, dy) = (dy, dx);

        if (dx == 0)
            return 0;

        var slope = Fixed16.Div(dy, dx) >> BamAngle.DBits;
        var angle = (DoomTables.TanToAngle[Math.Clamp(slope, 0, BamAngle.SlopeRange)] + BamAngle.Ang90)
            >> BamAngle.AngleToFineShift;
        return Fixed16.Div(dx, DoomTables.FineSin((int)angle));
    }

    /// <summary>Computes the projected vertical wall scale for <paramref name="visAngle"/> (<c>R_ScaleFromGlobalAngle</c>).</summary>
    public int ScaleFromGlobalAngle(uint visAngle, uint rwNormalAngle, int rwDistance)
    {
        var angleA = BamAngle.Ang90 + (visAngle - camera.Angle);
        var angleB = BamAngle.Ang90 + (visAngle - rwNormalAngle);
        var sineA = DoomTables.FineSin((int)(angleA >> BamAngle.AngleToFineShift));
        var sineB = DoomTables.FineSin((int)(angleB >> BamAngle.AngleToFineShift));
        var num = Fixed16.Mul(scalars.Projection, sineB);
        var den = Fixed16.Mul(rwDistance, sineA);

        if (den > (num >> 16))
        {
            var scale = Fixed16.Div(num, den);
            return Math.Clamp(scale, 256, 64 * Fixed16.FracUnit);
        }

        return 64 * Fixed16.FracUnit;
    }

    /// <summary>Resolves the colormap index (0..32) for a wall or sprite at scale <paramref name="scale"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetScaleColormap(int lightBand, int scale)
    {
        if (camera.FixedColormap != 0)
            return camera.FixedColormap;

        var band = Math.Clamp(lightBand, 0, LightLevels - 1);
        var idx = Math.Clamp(scale >> LightScaleShift, 0, MaxLightScale - 1);
        return scaleLight[band * MaxLightScale + idx];
    }

    /// <summary>Resolves the colormap index (0..32) for a visplane span at distance <paramref name="distance"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetZColormap(int lightBand, int distance)
    {
        if (camera.FixedColormap != 0)
            return camera.FixedColormap;

        var band = Math.Clamp(lightBand, 0, LightLevels - 1);
        var idx = Math.Clamp(distance >> LightZShift, 0, MaxLightZ - 1);
        return zLight[band * MaxLightZ + idx];
    }

    private void BuildTextureMapping(int viewWidth)
    {
        var focal = Fixed16.Div(scalars.CenterXFrac, DoomTables.FineTan(BamAngle.FineAngles / 4 + FieldOfView / 2));

        for (var i = 0; i < viewAngleToX.Length; i++)
        {
            var tan = DoomTables.FineTan(i);
            int t;

            if (tan > Fixed16.FracUnit * 2)
                t = -1;
            else if (tan < -Fixed16.FracUnit * 2)
                t = viewWidth + 1;
            else
            {
                t = Fixed16.Mul(tan, focal);
                t = (scalars.CenterXFrac - t + Fixed16.FracUnit - 1) >> Fixed16.FracBits;
                t = Math.Clamp(t, -1, viewWidth + 1);
            }

            viewAngleToX[i] = t;
        }

        for (var x = 0; x <= viewWidth; x++)
        {
            var i = 0;

            while (i < viewAngleToX.Length - 1 && viewAngleToX[i] > x)
                i++;

            arrays.XToViewAngle[x] = ((uint)i << BamAngle.AngleToFineShift) - BamAngle.Ang90;
        }

        for (var i = 0; i < viewAngleToX.Length; i++)
        {
            if (viewAngleToX[i] == -1)
                viewAngleToX[i] = 0;
            else if (viewAngleToX[i] == viewWidth + 1)
                viewAngleToX[i] = viewWidth;
        }

        scalars.ClipAngle = arrays.XToViewAngle[0];
    }

    private void BuildPlaneTables(int viewWidth, int viewHeight)
    {
        var halfW = Fixed16.FromInt(viewWidth / 2);

        for (var y = 0; y < viewHeight; y++)
        {
            var dy = Math.Abs(Fixed16.FromInt(y - viewHeight / 2) + Fixed16.FracUnit / 2);
            arrays.YSlope[y] = Fixed16.Div(halfW, dy);
        }

        for (var x = 0; x < viewWidth; x++)
        {
            var cosAdj = Math.Abs(DoomTables.FineCos((int)(arrays.XToViewAngle[x] >> BamAngle.AngleToFineShift)));
            arrays.DistScale[x] = Fixed16.Div(Fixed16.FracUnit, cosAdj);
        }
    }

    private void BuildLightTables(int viewWidth)
    {
        for (var i = 0; i < LightLevels; i++)
        {
            var startMap = ((LightLevels - 1 - i) * 2) * WadColormap.LightMapCount / LightLevels;

            for (var j = 0; j < MaxLightScale; j++)
            {
                var level = startMap - j * AppFrameBuffer.DefaultWidth / viewWidth / DistMap;
                scaleLight[i * MaxLightScale + j] = Math.Clamp(level, 0, WadColormap.LightMapCount - 1);
            }

            for (var j = 0; j < MaxLightZ; j++)
            {
                var scale = Fixed16.Div(Fixed16.FromInt(AppFrameBuffer.DefaultWidth / 2), (j + 1) << LightZShift);
                var level = startMap - (scale >> LightScaleShift) / DistMap;
                zLight[i * MaxLightZ + j] = Math.Clamp(level, 0, WadColormap.LightMapCount - 1);
            }
        }
    }

    private struct ViewArrays
    {
        public uint[] XToViewAngle;
        public int[] YSlope;
        public int[] DistScale;
    }

    private struct ViewScalars
    {
        public uint ClipAngle;
        public int CenterX;
        public int CenterY;
        public int CenterXFrac;
        public int CenterYFrac;
        public int Projection;
        public int PspriteScale;
        public int PspriteIScale;
    }
}
