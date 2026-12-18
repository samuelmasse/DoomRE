namespace DoomRE;

/// <summary>Top-level campaign, demo, and multiplayer-ready session state owned by <see cref="WorldScope"/>.</summary>
[World]
public class WorldSession
{
    public const int MaxPlayers = 4;
    public const int TicRate = 35;

    private readonly WorldPlayerSession[] players = CreatePlayers();
    private readonly bool[] playersInGame = new bool[MaxPlayers];
    private readonly WorldIntermissionData intermission = new();
    private WorldSessionState state = new()
    {
        Episode = 1,
        Map = 1,
        GameState = DoomGameState.DemoScreen,
        Rules = new() { Skill = DoomSkill.Medium },
    };

    /// <summary>Gets the four multiplayer-ready player sessions.</summary>
    public WorldPlayerSession[] Players => players;
    /// <summary>Gets the active-player mask across slots 0..3.</summary>
    public Span<bool> PlayersInGame => playersInGame;
    /// <summary>Gets the intermission transition snapshot.</summary>
    public WorldIntermissionData Intermission => intermission;
    /// <summary>Gets mutable access to the active session state record.</summary>
    public ref WorldSessionState State => ref state;

    /// <summary>Initializes a new singleplayer or multiplayer game session (<c>G_DoNewGame</c>).</summary>
    public void StartNewGame(DoomSkill skill, int episode, int map, AppLaunchOptions options)
    {
        state.Episode = episode;
        state.Map = map;
        state.IsPaused = false;
        state.Rules = new()
        {
            Skill = skill,
            NoMonsters = options.NoMonsters,
            FastMonsters = options.FastMonsters || skill == DoomSkill.Nightmare,
            RespawnMonsters = options.RespawnMonsters || skill == DoomSkill.Nightmare,
            Deathmatch = options.Deathmatch,
        };
        state.Totals = new();

        playersInGame.AsSpan().Clear();
        playersInGame[0] = true;

        for (var i = 0; i < MaxPlayers; i++)
        {
            players[i].Frags.Clear();
            players[i].ResetReborn(i);
            players[i].Data.Combat.LifeState = DoomPlayerState.Reborn;
        }
    }

    private static WorldPlayerSession[] CreatePlayers()
    {
        var arr = new WorldPlayerSession[MaxPlayers];

        for (var i = 0; i < MaxPlayers; i++)
            arr[i] = new();

        return arr;
    }
}
