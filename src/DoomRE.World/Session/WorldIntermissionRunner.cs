namespace DoomRE;

/// <summary>Pure 35 Hz intermission tally and transition state machine (<c>wi_stuff.c</c>).</summary>
[World]
public class WorldIntermissionRunner(
    AppWadContent wadContent,
    AppGameCatalog catalog,
    WorldSession session,
    WorldFinaleRunner finale)
{
    private const int ShowNextLocDelay = 4;

    private IntermissionFlow flow;
    private IntermissionCounters counters;

    /// <summary>Gets the current intermission sub-stage.</summary>
    public WorldIntermissionStage Stage => flow.Stage;
    /// <summary>Gets the intermission animation tick count (<c>bcnt</c>).</summary>
    public int BackgroundTicks => flow.Bcnt;
    /// <summary>Gets the currently displayed kills percentage, or -1 before revealed.</summary>
    public int DisplayKills => counters.Kills;
    /// <summary>Gets the currently displayed items percentage, or -1 before revealed.</summary>
    public int DisplayItems => counters.Items;
    /// <summary>Gets the currently displayed secrets percentage, or -1 before revealed.</summary>
    public int DisplaySecrets => counters.Secret;
    /// <summary>Gets the currently displayed elapsed time in seconds, or -1 before revealed.</summary>
    public int DisplayTimeSeconds => counters.Time;
    /// <summary>Gets the currently displayed par time in seconds, or -1 before revealed.</summary>
    public int DisplayParSeconds => counters.Par;
    /// <summary>Gets whether the flashing "You Are Here" pointer should be visible.</summary>
    public bool ShowNextPointer => flow.ShowNextPointer;

    /// <summary>Populates intermission tallies and transitions into intermission or finale (<c>G_DoCompleted</c>).</summary>
    public void BeginCompleted(int levelTimeTics)
    {
        session.State.PendingAction = DoomGameAction.None;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i])
                session.Players[i].FinishLevel();
        }

        if (wadContent.Identity.Mode != DoomGameMode.Commercial)
        {
            if (session.State.Map == 8)
            {
                finale.Start();
                return;
            }

            if (session.State.Map == 9)
            {
                for (var i = 0; i < WorldSession.MaxPlayers; i++)
                    session.Players[i].Data.Meta.DidSecret = true;
            }
        }

        PopulateSummary(levelTimeTics);
        session.State.GameState = DoomGameState.Intermission;
        flow = new()
        {
            Stage = WorldIntermissionStage.StatCount,
            SpState = 1,
            CntPause = WorldSession.TicRate,
        };
        counters = new() { Kills = -1, Items = -1, Secret = -1, Time = -1, Par = -1 };
    }

    /// <summary>Advances the intermission screen by one 35 Hz tic (<c>WI_Ticker</c>).</summary>
    public void Tick(ReadOnlySpan<DoomTicCmd> commands)
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i] && i < commands.Length)
                session.Players[i].Data.Cmd = commands[i];
        }

        flow.LastSound = DoomSfxId.sfx_None;
        flow.Bcnt++;
        CheckForAccelerate();

        if (flow.Stage == WorldIntermissionStage.StatCount)
            UpdateStats();
        else if (flow.Stage == WorldIntermissionStage.ShowNextLoc)
            UpdateShowNextLoc();
        else UpdateNoState();

        session.State.Totals.GameTic++;
    }

    /// <summary>Consumes any one-shot sound effect cue emitted during the latest tic.</summary>
    public DoomSfxId ConsumeSound()
    {
        var sfx = flow.LastSound;
        flow.LastSound = DoomSfxId.sfx_None;
        return sfx;
    }

    private void PopulateSummary(int levelTimeTics)
    {
        var mode = wadContent.Identity.Mode;
        var nextMap = catalog.GetNextMap(mode, session.State.Episode, session.State.Map, session.State.Totals.SecretExit);
        ref var summary = ref session.Intermission.Summary;
        var epsd = Math.Max(0, session.State.Episode - 1);

        if (mode != DoomGameMode.Retail && epsd > 2)
            epsd -= 3;

        summary.EpisodeIndex = epsd;
        summary.DidSecret = session.Players[session.State.Totals.ConsolePlayer].Data.Meta.DidSecret;
        summary.LastMapIndex = Math.Max(0, session.State.Map - 1);
        summary.NextMapIndex = nextMap > 0 ? nextMap - 1 : -1;
        summary.MaxKills = Math.Max(1, session.State.Totals.TotalKills);
        summary.MaxItems = Math.Max(1, session.State.Totals.TotalItems);
        summary.MaxSecrets = Math.Max(1, session.State.Totals.TotalSecrets);
        summary.ParTimeTics = catalog.GetParSeconds(mode, session.State.Episode, session.State.Map) * WorldSession.TicRate;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            var p = session.Players[i];
            session.Intermission.Players[i] = new()
            {
                InGame = session.PlayersInGame[i],
                Kills = p.Data.Meta.KillCount,
                Items = p.Data.Meta.ItemCount,
                Secrets = p.Data.Meta.SecretCount,
                TimeTics = levelTimeTics,
            };
        }
    }

    private void CheckForAccelerate()
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i])
                continue;

            ref var data = ref session.Players[i].Data;
            var buttons = data.Cmd.Buttons;

            if ((buttons & DoomTicCmd.BtAttack) != 0)
            {
                if (!data.Combat.AttackDown)
                    flow.Accelerate = true;

                data.Combat.AttackDown = true;
            }
            else data.Combat.AttackDown = false;

            if ((buttons & DoomTicCmd.BtUse) != 0)
            {
                if (!data.Combat.UseDown)
                    flow.Accelerate = true;

                data.Combat.UseDown = true;
            }
            else data.Combat.UseDown = false;
        }
    }

    private void UpdateStats()
    {
        var summary = session.Intermission.Summary;
        var me = session.Intermission.Players[session.State.Totals.ConsolePlayer];
        var targetKills = (me.Kills * 100) / summary.MaxKills;
        var targetItems = (me.Items * 100) / summary.MaxItems;
        var targetSecret = (me.Secrets * 100) / summary.MaxSecrets;
        var targetTime = me.TimeTics / WorldSession.TicRate;
        var targetPar = summary.ParTimeTics / WorldSession.TicRate;

        if (flow.Accelerate && flow.SpState != 10)
        {
            flow.Accelerate = false;
            counters = new() { Kills = targetKills, Items = targetItems, Secret = targetSecret, Time = targetTime, Par = targetPar };
            flow.LastSound = DoomSfxId.sfx_barexp;
            flow.SpState = 10;
        }

        if (flow.SpState == 2)
            AdvancePercent(ref counters.Kills, targetKills);
        else if (flow.SpState == 4)
            AdvancePercent(ref counters.Items, targetItems);
        else if (flow.SpState == 6)
            AdvancePercent(ref counters.Secret, targetSecret);
        else if (flow.SpState == 8)
            AdvanceTime(targetTime, targetPar);
        else if (flow.SpState == 10)
            CheckStatsFinished();
        else if ((flow.SpState & 1) != 0 && --flow.CntPause == 0)
        {
            flow.SpState++;
            flow.CntPause = WorldSession.TicRate;
        }
    }

    private void AdvancePercent(ref int current, int target)
    {
        current += 2;

        if ((flow.Bcnt & 3) == 0)
            flow.LastSound = DoomSfxId.sfx_pistol;

        if (current >= target)
        {
            current = target;
            flow.LastSound = DoomSfxId.sfx_barexp;
            flow.SpState++;
        }
    }

    private void AdvanceTime(int targetTime, int targetPar)
    {
        if ((flow.Bcnt & 3) == 0)
            flow.LastSound = DoomSfxId.sfx_pistol;

        counters.Time += 3;

        if (counters.Time >= targetTime)
            counters.Time = targetTime;

        counters.Par += 3;

        if (counters.Par >= targetPar)
        {
            counters.Par = targetPar;

            if (counters.Time >= targetTime)
            {
                flow.LastSound = DoomSfxId.sfx_barexp;
                flow.SpState++;
            }
        }
    }

    private void CheckStatsFinished()
    {
        if (!flow.Accelerate)
            return;

        flow.LastSound = DoomSfxId.sfx_sgcock;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
            InitNoState();
        else InitShowNextLoc();
    }

    private void InitShowNextLoc()
    {
        flow.Stage = WorldIntermissionStage.ShowNextLoc;
        flow.Accelerate = false;
        flow.Cnt = ShowNextLocDelay * WorldSession.TicRate;
        flow.ShowNextPointer = false;
    }

    private void UpdateShowNextLoc()
    {
        if (--flow.Cnt == 0 || flow.Accelerate)
            InitNoState();
        else flow.ShowNextPointer = (flow.Cnt & 31) < 20;
    }

    private void InitNoState()
    {
        flow.Stage = WorldIntermissionStage.NoState;
        flow.Accelerate = false;
        flow.Cnt = 10;
    }

    private void UpdateNoState()
    {
        if (--flow.Cnt == 0)
            CompleteWorldDone();
    }

    private void CompleteWorldDone()
    {
        session.State.PendingAction = DoomGameAction.WorldDone;

        if (session.State.Totals.SecretExit)
            session.Players[session.State.Totals.ConsolePlayer].Data.Meta.DidSecret = true;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            var map = session.State.Map;

            if (map is 6 or 11 or 20 or 30 || (session.State.Totals.SecretExit && map is 15 or 31))
                finale.Start();
        }
    }

    private struct IntermissionFlow
    {
        public WorldIntermissionStage Stage;
        public int SpState;
        public int Bcnt;
        public int Cnt;
        public int CntPause;
        public bool Accelerate;
        public bool ShowNextPointer;
        public DoomSfxId LastSound;
    }

    private struct IntermissionCounters
    {
        public int Kills;
        public int Items;
        public int Secret;
        public int Time;
        public int Par;
    }
}
