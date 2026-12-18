namespace DoomRE;

/// <summary>Handles save-slot persistence and <c>-record</c> demo flushing for <see cref="AppWorldLifecycle"/>.</summary>
[App]
public class AppWorldPersistence(
    Log log,
    AppWadContent wadContent,
    AppGameCatalog catalog,
    AppLaunchOptions options,
    AppSavePaths savePaths)
{
    private int lastSaveSlot;

    /// <summary>Gets the most recently used save slot index for F6/F9 quick save and load.</summary>
    public int LastSaveSlot => lastSaveSlot;

    /// <summary>Writes the active level state to save slot <paramref name="slotIndex"/> (0..5).</summary>
    public void SaveSlot(WorldScope activeWorld, LevelScope activeLevel, int slotIndex, string? description)
    {
        lastSaveSlot = Math.Clamp(slotIndex, 0, AppSavePaths.SlotCount - 1);
        Directory.CreateDirectory(savePaths.SaveDirectory);
        var path = savePaths.GetSlotPath(lastSaveSlot);
        var session = activeWorld.Get<WorldSession>();
        var title = string.IsNullOrWhiteSpace(description)
            ? catalog.GetMapTitle(wadContent.Identity, session.State.Episode, session.State.Map)
            : description.Trim();

        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
            activeLevel.Get<LevelSaveCodec>().Write(bw, title);

        session.Players[session.State.Totals.ConsolePlayer].Data.Message = "Game Saved.";
        log.Info($"Saved game slot {lastSaveSlot} ({title}) to '{path}'.");
    }

    /// <summary>Peeks save slot <paramref name="slotIndex"/> header metadata if present.</summary>
    public bool TryBeginLoadSlot(int slotIndex, out string path, out int skill, out int episode, out int map)
    {
        var slot = Math.Clamp(slotIndex, 0, AppSavePaths.SlotCount - 1);
        path = savePaths.GetSlotPath(slot);

        if (!savePaths.TryPeekHeader(path, out skill, out episode, out map))
            return false;

        lastSaveSlot = slot;
        return true;
    }

    /// <summary>Reads saved level state from <paramref name="path"/> into <paramref name="activeLevel"/>.</summary>
    public void FinishLoadSlot(WorldScope? activeWorld, LevelScope activeLevel, string path)
    {
        using (var fs = File.OpenRead(path))
        using (var br = new BinaryReader(fs))
            activeLevel.Get<LevelSaveCodec>().Read(br);

        activeWorld?.Get<WorldSession>().Players[0].Data.Message = "Game Loaded.";
        log.Info($"Loaded game slot {lastSaveSlot} from '{path}'.");
    }

    /// <summary>Flushes any active <c>-record</c> demo capture to disk.</summary>
    public void FlushRecordedDemo(WorldScope world)
    {
        if (string.IsNullOrWhiteSpace(options.RecordDemo))
            return;

        var runner = world.Get<WorldDemoRunner>();

        if (!runner.IsRecording)
            return;

        var session = world.Get<WorldSession>();
        var bytes = runner.FinishRecording(session.PlayersInGame);
        var path = options.RecordDemo.EndsWith(".lmp", StringComparison.OrdinalIgnoreCase)
            ? options.RecordDemo
            : $"{options.RecordDemo}.lmp";
        var dir = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllBytes(path, bytes);
        log.Info($"Saved recorded demo ({bytes.Length} bytes) to '{path}'.");
    }

    /// <summary>Captures a summary snapshot of the active demo playback session.</summary>
    public DemoCompletionSummary CaptureDemoSummary(WorldScope? activeWorld, bool aborted)
    {
        if (activeWorld == null)
            return new(aborted, DoomGameState.DemoScreen, 0, 0, 0, 0, 0, 0);

        var s = activeWorld.Get<WorldSession>();
        var p = s.Players[s.State.Totals.ConsolePlayer];
        return new(aborted, s.State.GameState, s.State.Episode, s.State.Map, s.State.Totals.GameTic,
            p.Data.Combat.Health, p.Data.Meta.KillCount, activeWorld.Get<WorldRandom>().SimulationIndex);
    }
}
