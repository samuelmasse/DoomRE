namespace DoomRE;

/// <summary>Supplies DoomRE renderer, map, Mobj, and player-position telemetry rows to <see cref="RootPerf"/>.</summary>
[App]
public class DoomPerfSection(
    RootText text,
    AppWadContent wadContent,
    AppUserSettings settings,
    AppWorldLifecycle lifecycle) : IPerfSection
{
    private const string SessionTooltip =
        "DoomRE Session\nActive renderer (press F5 to toggle Classic / Modern).\nCurrent map lump and 35 Hz simulation tic counter.";

    private const string SceneTooltip =
        "Active Level Scene\nmobj: live actors, items, and projectiles.\nsec: player's current BSP sector index.\npos: player (X, Y) map coordinates.";

    /// <inheritdoc />
    public void WriteRows(PerfRowBuffer rows)
    {
        var mode = settings.RenderMode == DoomRenderMode.Modern ? "Modern" : "Classic";
        var world = lifecycle.ActiveWorld;
        var level = lifecycle.ActiveLevel;

        if (world != null && level != null)
        {
            var desc = level.Get<LevelDescriptor>();
            var session = world.Get<WorldSession>();
            var mobjs = level.Get<LevelMobjBag>();
            var thinkers = level.Get<LevelThinkerOrder>();
            var player = session.Players[session.State.Totals.DisplayPlayer];

            rows.SetBadge(text.Format("{0} {1}", mode, desc.MapLumpName));

            if (settings.RenderMode == DoomRenderMode.Modern && settings.RenderScale != 100)
                rows.AddRow(text.Format("DoomRE Modern {0}% (F5)  {1}  tic {2}", settings.RenderScale, desc.MapLumpName, session.State.Totals.GameTic), SessionTooltip);
            else rows.AddRow(text.Format("DoomRE {0} (F5)  {1}  tic {2}", mode, desc.MapLumpName, session.State.Totals.GameTic), SessionTooltip);

            if (thinkers.TryGet(player.Data.MobjSlot, out var mo))
            {
                var px = Fixed16.ToInt(mo.Position.X);
                var py = Fixed16.ToInt(mo.Position.Y);
                rows.AddRow(text.Format("Scene  mobj {0}  sec {1}  pos ({2},{3})", mobjs.Count, mo.Sector, px, py), SceneTooltip);
            }
            else rows.AddRow(text.Format("Scene  mobj {0}", mobjs.Count), SceneTooltip);

            return;
        }

        rows.SetBadge(mode);
        var title = wadContent.IsLoaded ? wadContent.Identity.DisplayName : "No WAD";
        rows.AddRow(text.Format("DoomRE {0} (F5)  {1}", mode, title), SessionTooltip);
    }
}
