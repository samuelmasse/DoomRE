namespace DoomRE;

/// <summary>Drives DOOM v1.9/v1.10 <c>.lmp</c> demo playback and recording for <see cref="WorldSession"/>.</summary>
[World]
public class WorldDemoRunner
{
    private readonly List<WadDemoTic> recordedTics = [];
    private WadDemo? activeDemo;
    private int ticCursor;
    private bool recording;
    private byte recordSkill;
    private byte recordEpisode;
    private byte recordMap;
    private byte recordConsolePlayer;

    /// <summary>Gets whether a demo is currently playing back.</summary>
    public bool IsPlaying => activeDemo != null;
    /// <summary>Gets whether live tics are currently being recorded.</summary>
    public bool IsRecording => recording;
    /// <summary>Gets the active playback demo, if any.</summary>
    public WadDemo? ActiveDemo => activeDemo;
    /// <summary>Gets the current playback cursor index into the active demo's tic stream.</summary>
    public int TicCursor => ticCursor;
    /// <summary>Gets the number of recorded tic entries buffered so far.</summary>
    public int RecordedTicCount => recordedTics.Count;

    /// <summary>Starts playing back <paramref name="demo"/> from tic 0.</summary>
    public void StartPlayback(WadDemo demo)
    {
        activeDemo = demo;
        ticCursor = 0;
        recording = false;
    }

    /// <summary>Starts recording player tics for a new demo file.</summary>
    public void StartRecording(DoomSkill skill, int episode, int map, int consolePlayer)
    {
        activeDemo = null;
        recording = true;
        recordedTics.Clear();
        recordSkill = (byte)skill;
        recordEpisode = (byte)episode;
        recordMap = (byte)map;
        recordConsolePlayer = (byte)consolePlayer;
    }

    /// <summary>Stops any active demo playback or recording.</summary>
    public void Stop()
    {
        activeDemo = null;
        ticCursor = 0;
        recording = false;
    }

    /// <summary>Reads one tic of commands for all active players from the playing demo. Returns false at demo end.</summary>
    public bool TryReadNextTic(Span<DoomTicCmd> commands)
    {
        if (activeDemo == null)
            return false;

        var activeCount = activeDemo.ActivePlayerCount;

        if (activeCount <= 0 || ticCursor + activeCount > activeDemo.Tics.Length)
        {
            activeDemo = null;
            return false;
        }

        commands.Clear();
        var players = activeDemo.PlayersInGame;
        var tics = activeDemo.Tics;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!players[i])
                continue;

            var t = tics[ticCursor++];
            commands[i] = new()
            {
                ForwardMove = t.ForwardMove,
                SideMove = t.SideMove,
                AngleTurn = (short)(t.AngleTurnHigh << 8),
                Buttons = t.Buttons,
            };
        }

        return true;
    }

    /// <summary>Appends active player commands to the live recording buffer.</summary>
    public void RecordTic(ReadOnlySpan<DoomTicCmd> commands, ReadOnlySpan<bool> playersInGame)
    {
        if (!recording)
            return;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!playersInGame[i])
                continue;

            var c = commands[i];
            recordedTics.Add(new(c.ForwardMove, c.SideMove, (sbyte)((c.AngleTurn + 128) >> 8), c.Buttons));
        }
    }

    /// <summary>Builds a serialized DOOM v1.10 <c>.lmp</c> demo from recorded tics.</summary>
    public byte[] FinishRecording(ReadOnlySpan<bool> playersInGame)
    {
        recording = false;
        var mask = new bool[WorldSession.MaxPlayers];

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            mask[i] = playersInGame[i];

        var demo = new WadDemo(
            WadDemo.Version110,
            recordSkill,
            recordEpisode,
            recordMap,
            0,
            false,
            false,
            false,
            recordConsolePlayer,
            mask,
            [.. recordedTics]);
        return demo.ToBytes();
    }
}
