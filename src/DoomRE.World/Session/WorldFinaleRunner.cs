namespace DoomRE;

/// <summary>Pure 35 Hz finale and DOOM II Cast Call state machine (<c>f_finale.c</c>).</summary>
[World]
public class WorldFinaleRunner(AppWadContent wadContent, WorldSession session)
{
    private const int TextSpeed = 3;
    private const int TextWait = 250;
    private const int CastAttackFlag = 1;
    private const int CastMeleeFlag = 2;
    private const int CastDeathFlag = 4;

    private static readonly (string Name, DoomMobjType Type)[] CastOrder =
    [
        ("ZOMBIEMAN", DoomMobjType.MT_POSSESSED),
        ("SHOTGUN GUY", DoomMobjType.MT_SHOTGUY),
        ("HEAVY WEAPON DUDE", DoomMobjType.MT_CHAINGUY),
        ("IMP", DoomMobjType.MT_TROOP),
        ("DEMON", DoomMobjType.MT_SERGEANT),
        ("LOST SOUL", DoomMobjType.MT_SKULL),
        ("CACODEMON", DoomMobjType.MT_HEAD),
        ("HELL KNIGHT", DoomMobjType.MT_KNIGHT),
        ("BARON OF HELL", DoomMobjType.MT_BRUISER),
        ("ARACHNOTRON", DoomMobjType.MT_BABY),
        ("PAIN ELEMENTAL", DoomMobjType.MT_PAIN),
        ("REVENANT", DoomMobjType.MT_UNDEAD),
        ("MANCUBUS", DoomMobjType.MT_FATSO),
        ("ARCH-VILE", DoomMobjType.MT_VILE),
        ("THE SPIDER MASTERMIND", DoomMobjType.MT_SPIDER),
        ("THE CYBERDEMON", DoomMobjType.MT_CYBORG),
        ("OUR HERO", DoomMobjType.MT_PLAYER),
    ];

    private string flatName = "FLOOR4_8";
    private string storyText = string.Empty;
    private FinaleStateData state;
    private DoomSfxId pendingSound;
    private string? pendingMusic;
    private bool pendingWipe;

    /// <summary>Gets the tiled flat background lump name for the text screen.</summary>
    public string FlatName => flatName;
    /// <summary>Gets the resolved finale story text.</summary>
    public string StoryText => storyText;
    /// <summary>Gets whether this finale ends the current episode or campaign.</summary>
    public bool IsEndOfGame => state.IsEndOfGame;
    /// <summary>Gets the current stage (0 = text, 1 = Doom 1 art/bunny, 2 = DOOM II Cast Call).</summary>
    public int Stage => state.Stage;
    /// <summary>Gets the elapsed tics in the active finale stage (<c>finalecount</c>).</summary>
    public int Count => state.Count;
    /// <summary>Gets the active Cast Call monster display name.</summary>
    public string CastName => CastOrder[state.CastIndex].Name;
    /// <summary>Gets the active Cast Call actor animation state.</summary>
    public DoomStateId CastState => state.CastState;

    /// <summary>Enters the finale screen for the current episode and map (<c>F_StartFinale</c>).</summary>
    public void Start()
    {
        session.State.PendingAction = DoomGameAction.None;
        session.State.GameState = DoomGameState.Finale;
        var (flat, text, isEnd) = WorldFinaleTexts.Resolve(wadContent.Identity, session.State.Episode, session.State.Map);
        flatName = flat;
        storyText = text;
        state = new() { IsEndOfGame = isEnd };
        pendingSound = DoomSfxId.sfx_None;
        pendingMusic = wadContent.Identity.Mode == DoomGameMode.Commercial ? "D_READ_M" : "D_VICTOR";
        pendingWipe = false;
    }

    /// <summary>Advances the finale state machine by one 35 Hz tic (<c>F_Ticker</c>).</summary>
    public void Tick(ReadOnlySpan<DoomTicCmd> commands)
    {
        pendingSound = DoomSfxId.sfx_None;
        pendingMusic = null;
        pendingWipe = false;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i] && i < commands.Length)
                session.Players[i].Data.Cmd = commands[i];
        }

        if (wadContent.Identity.Mode == DoomGameMode.Commercial && state.Count > 50 && AnyPlayerButtonPressed())
        {
            if (session.State.Map == 30)
                StartCast();
            else session.State.PendingAction = DoomGameAction.WorldDone;
        }

        state.Count++;
        session.State.Totals.GameTic++;

        if (state.Stage == 2)
        {
            TickCast();
            return;
        }

        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
            return;

        if (state.Stage == 0 && state.Count > storyText.Length * TextSpeed + TextWait)
        {
            state.Count = 0;
            state.Stage = 1;
            pendingWipe = true;

            if (session.State.Episode == 3)
                pendingMusic = "D_BUNNY";
        }
    }

    private bool AnyPlayerButtonPressed()
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i] && session.Players[i].Data.Cmd.Buttons != 0)
                return true;
        }

        return false;
    }

    /// <summary>Triggers the active Cast Call monster's death animation (<c>F_CastResponder</c>).</summary>
    public void TriggerCastDeath()
    {
        if (state.Stage != 2 || (state.CastFlags & CastDeathFlag) != 0)
            return;

        var info = DoomInfoCatalog.GetMobjInfo(CastOrder[state.CastIndex].Type);
        state.CastFlags = CastDeathFlag;
        state.CastState = info.DeathState;
        state.CastTics = Math.Max(1, DoomInfoCatalog.GetState(state.CastState).Tics);
        state.CastFrames = 0;
        pendingSound = info.DeathSound;
    }

    /// <summary>Consumes any one-shot sound effect cue emitted during the latest tic.</summary>
    public DoomSfxId ConsumeSound()
    {
        var sfx = pendingSound;
        pendingSound = DoomSfxId.sfx_None;
        return sfx;
    }

    /// <summary>Consumes any music track change requested during start or stage transition.</summary>
    public string? ConsumeMusic()
    {
        var track = pendingMusic;
        pendingMusic = null;
        return track;
    }

    /// <summary>Consumes whether the latest tic triggered a melt wipe between finale stages.</summary>
    public bool ConsumeWipe()
    {
        var wipe = pendingWipe;
        pendingWipe = false;
        return wipe;
    }

    private void StartCast()
    {
        pendingWipe = true;
        state.Stage = 2;
        state.CastIndex = 0;
        var info = DoomInfoCatalog.GetMobjInfo(CastOrder[0].Type);
        state.CastState = info.SeeState != DoomStateId.S_NULL ? info.SeeState : info.SpawnState;
        state.CastTics = Math.Max(1, DoomInfoCatalog.GetState(state.CastState).Tics);
        state.CastFrames = 0;
        state.CastFlags = 0;
        pendingMusic = "D_EVIL";
    }

    private void TickCast()
    {
        if (--state.CastTics > 0)
            return;

        var cur = DoomInfoCatalog.GetState(state.CastState);

        if (cur.Tics == -1 || cur.NextState == DoomStateId.S_NULL)
        {
            state.CastIndex = (state.CastIndex + 1) % CastOrder.Length;
            state.CastFlags &= ~CastDeathFlag;
            var nextInfo = DoomInfoCatalog.GetMobjInfo(CastOrder[state.CastIndex].Type);
            pendingSound = nextInfo.SeeSound;
            state.CastState = nextInfo.SeeState != DoomStateId.S_NULL ? nextInfo.SeeState : nextInfo.SpawnState;
            state.CastFrames = 0;
        }
        else if (state.CastState == DoomStateId.S_PLAY_ATK1)
            StopCastAttack();
        else
        {
            state.CastState = cur.NextState;
            state.CastFrames++;
            pendingSound = ResolveCastSound(state.CastState);
        }

        if (state.CastFrames == 12)
            EnterCastAttack();

        if ((state.CastFlags & CastAttackFlag) != 0)
        {
            var seeState = DoomInfoCatalog.GetMobjInfo(CastOrder[state.CastIndex].Type).SeeState;

            if (state.CastFrames == 24 || state.CastState == seeState)
                StopCastAttack();
        }

        var nextTics = DoomInfoCatalog.GetState(state.CastState).Tics;
        state.CastTics = nextTics == -1 ? 15 : nextTics;
    }

    private void EnterCastAttack()
    {
        var info = DoomInfoCatalog.GetMobjInfo(CastOrder[state.CastIndex].Type);
        state.CastFlags |= CastAttackFlag;
        var useMelee = (state.CastFlags & CastMeleeFlag) != 0;
        state.CastState = useMelee ? info.MeleeState : info.MissileState;
        state.CastFlags ^= CastMeleeFlag;

        if (state.CastState == DoomStateId.S_NULL)
            state.CastState = (state.CastFlags & CastMeleeFlag) != 0 ? info.MeleeState : info.MissileState;
    }

    private void StopCastAttack()
    {
        var info = DoomInfoCatalog.GetMobjInfo(CastOrder[state.CastIndex].Type);
        state.CastFlags &= ~CastAttackFlag;
        state.CastFrames = 0;
        state.CastState = info.SeeState != DoomStateId.S_NULL ? info.SeeState : info.SpawnState;
    }

    private static DoomSfxId ResolveCastSound(DoomStateId st) => st switch
    {
        DoomStateId.S_PLAY_ATK1 => DoomSfxId.sfx_dshtgn,
        DoomStateId.S_POSS_ATK2 => DoomSfxId.sfx_pistol,
        DoomStateId.S_SPOS_ATK2 => DoomSfxId.sfx_shotgn,
        DoomStateId.S_VILE_ATK2 => DoomSfxId.sfx_vilatk,
        DoomStateId.S_SKEL_FIST2 => DoomSfxId.sfx_skeswg,
        DoomStateId.S_SKEL_FIST4 => DoomSfxId.sfx_skepch,
        DoomStateId.S_SKEL_MISS2 => DoomSfxId.sfx_skeatk,
        DoomStateId.S_FATT_ATK8 or DoomStateId.S_FATT_ATK5 or DoomStateId.S_FATT_ATK2 => DoomSfxId.sfx_firsht,
        DoomStateId.S_CPOS_ATK2 or DoomStateId.S_CPOS_ATK3 or DoomStateId.S_CPOS_ATK4 => DoomSfxId.sfx_shotgn,
        DoomStateId.S_TROO_ATK3 => DoomSfxId.sfx_claw,
        DoomStateId.S_SARG_ATK2 => DoomSfxId.sfx_sgtatk,
        DoomStateId.S_BOSS_ATK2 or DoomStateId.S_BOS2_ATK2 or DoomStateId.S_HEAD_ATK2 => DoomSfxId.sfx_firsht,
        DoomStateId.S_SKULL_ATK2 or DoomStateId.S_PAIN_ATK3 => DoomSfxId.sfx_sklatk,
        DoomStateId.S_SPID_ATK2 or DoomStateId.S_SPID_ATK3 => DoomSfxId.sfx_shotgn,
        DoomStateId.S_BSPI_ATK2 => DoomSfxId.sfx_plasma,
        DoomStateId.S_CYBER_ATK2 or DoomStateId.S_CYBER_ATK4 or DoomStateId.S_CYBER_ATK6 => DoomSfxId.sfx_rlaunc,
        _ => DoomSfxId.sfx_None,
    };

    private struct FinaleStateData
    {
        public bool IsEndOfGame;
        public int Stage;
        public int Count;
        public int CastIndex;
        public DoomStateId CastState;
        public int CastTics;
        public int CastFrames;
        public int CastFlags;
    }
}
