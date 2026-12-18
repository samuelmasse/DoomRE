namespace DoomRE;

/// <summary>Samples <see cref="AppControls"/> keyboard, mouse, and gamepad state into 35 Hz <see cref="DoomTicCmd"/> structs (<c>G_BuildTiccmd</c>).</summary>
[Level]
public class LevelInput(
    RootInput input,
    AppUserSettings settings,
    AppControls controls)
{
    private const int SlowTurnTics = 6;
    private static readonly int[] ForwardSpeeds = [0x19, 0x32];
    private static readonly int[] SideSpeeds = [0x18, 0x28];
    private static readonly int[] AngleTurnSpeeds = [640, 1280, 320];

    private int turnHeld;
    private int lastMouseTurnBam;
    private InputEdges edges = new() { WeaponChange = -1 };

    /// <summary>Returns the pending sub-tic visual look yaw delta (in BAM units) since the last 35 Hz simulation tick.</summary>
    public int PeekSubTicYawOffset()
    {
        if (controls.StrafeOn.IsDown || edges.LookX == 0f)
            return 0;

        var turn = -(int)(edges.LookX * (settings.MouseSensitivity + 5) * 4.0f);
        return Math.Clamp(turn, short.MinValue, short.MaxValue) << 16;
    }

    /// <summary>Returns and clears the look yaw BAM delta committed during the most recent <see cref="SampleTicCmd"/> call.</summary>
    public int ConsumeLastMouseTurnBam()
    {
        var bam = lastMouseTurnBam;
        lastMouseTurnBam = 0;
        return bam;
    }

    /// <summary>Captures or releases mouse look cursor lock for first-person gameplay.</summary>
    public void SetMouseCapture(bool captured)
    {
        input.CursorMode = captured ? CursorMode.Disabled : CursorMode.Normal;
        input.Track = captured;
        edges.LookX = 0f;
        edges.WeaponWheel = 0f;
        edges.WeaponStep = 0;
    }

    /// <summary>Accumulates per-render-frame look deltas, weapon cycle steps, and one-shot button edges between 35 Hz ticks.</summary>
    public void PollFrameEdges()
    {
        var lookX = controls.Look.Value.X;

        if (lookX != 0f)
            edges.LookX += lookX;

        var cycleStep = controls.WeaponCycle.DigitalStep;

        if (cycleStep != 0)
        {
            edges.WeaponStep += cycleStep;
            edges.WeaponWheel = 0f;
        }
        else if (controls.WeaponCycle.Value != 0f)
            edges.WeaponWheel += controls.WeaponCycle.Value;

        if (controls.Use.WasPressed)
            edges.UsePress = true;

        if (controls.Fire.WasPressed)
            edges.FirePress = true;

        for (var i = 0; i < 7; i++)
        {
            if (controls.WeaponSlot(i).WasPressed)
                edges.WeaponChange = i;
        }
    }

    /// <summary>Builds one deterministic <see cref="DoomTicCmd"/> for the local console player.</summary>
    public DoomTicCmd SampleTicCmd(short consistancy, WorldPlayerSession player)
    {
        var (forward, side, turn) = SampleMovement();
        byte buttons = 0;

        if (edges.FirePress || controls.Fire.IsDown)
            buttons |= DoomTicCmd.BtAttack;

        if (edges.UsePress || controls.Use.IsDown)
            buttons |= DoomTicCmd.BtUse;

        edges.FirePress = false;
        edges.UsePress = false;

        var weaponSlot = ResolveWeaponChange(player);

        if (weaponSlot >= 0)
            buttons |= (byte)(DoomTicCmd.BtChange | ((weaponSlot & 7) << DoomTicCmd.BtWeaponShift));

        return new()
        {
            ForwardMove = (sbyte)Math.Clamp(forward, -50, 50),
            SideMove = (sbyte)Math.Clamp(side, -50, 50),
            AngleTurn = (short)Math.Clamp(turn, short.MinValue, short.MaxValue),
            Consistancy = consistancy,
            Buttons = buttons,
        };
    }

    private (int Forward, int Side, int Turn) SampleMovement()
    {
        var speed = (settings.AlwaysRun ^ controls.Run.IsDown) ? 1 : 0;
        var forward = (int)MathF.Round(controls.MoveForward.Value * ForwardSpeeds[speed]);
        var side = (int)MathF.Round(controls.Strafe.Value * SideSpeeds[speed]);
        var turn = 0;
        SampleTurnAndLook(speed, ref side, ref turn);
        return (forward, side, turn);
    }

    private void SampleTurnAndLook(int speed, ref int side, ref int turn)
    {
        var turnAxis = controls.Turn.Value;
        var strafeOn = controls.StrafeOn.IsDown;

        if (strafeOn)
        {
            turnHeld = 0;

            if (turnAxis != 0f)
                side += (int)MathF.Round(turnAxis * SideSpeeds[speed]);
        }
        else
        {
            turnHeld = turnAxis != 0f ? turnHeld + 1 : 0;
            var turnSpeed = turnHeld < SlowTurnTics ? 2 : speed;

            if (turnAxis != 0f)
                turn -= (int)MathF.Round(turnAxis * AngleTurnSpeeds[turnSpeed]);
        }

        lastMouseTurnBam = 0;

        if (edges.LookX != 0f)
        {
            if (strafeOn)
                side += (int)(edges.LookX * 2.0f);
            else
            {
                var lookTurn = -(int)(edges.LookX * (settings.MouseSensitivity + 5) * 4.0f);
                turn += lookTurn;
                lastMouseTurnBam = Math.Clamp(lookTurn, short.MinValue, short.MaxValue) << 16;
            }

            edges.LookX = 0f;
        }
    }

    private int ResolveWeaponChange(WorldPlayerSession player)
    {
        if (edges.WeaponChange >= 0)
        {
            var requested = edges.WeaponChange;
            edges.WeaponChange = -1;
            edges.WeaponStep = 0;
            edges.WeaponWheel = 0f;
            return requested;
        }

        if (edges.WeaponStep != 0)
        {
            var dir = edges.WeaponStep > 0 ? 1 : -1;
            edges.WeaponStep = 0;
            edges.WeaponWheel = 0f;
            return PickWheelWeaponSlot(player, dir);
        }

        if (MathF.Abs(edges.WeaponWheel) < 0.5f)
            return -1;

        var wheelDir = edges.WeaponWheel > 0f ? 1 : -1;
        edges.WeaponWheel = 0f;
        return PickWheelWeaponSlot(player, wheelDir);
    }

    private static int PickWheelWeaponSlot(WorldPlayerSession player, int dir)
    {
        var ready = player.Data.Combat.ReadyWeapon;

        if (dir > 0 && ready == DoomWeaponType.Shotgun && player.WeaponsOwned[(int)DoomWeaponType.SuperShotgun])
            return 2;

        if (dir < 0 && ready == DoomWeaponType.SuperShotgun && player.WeaponsOwned[(int)DoomWeaponType.Shotgun])
            return 2;

        var curSlot = ready switch
        {
            DoomWeaponType.Chainsaw => 0,
            DoomWeaponType.SuperShotgun => 2,
            _ => Math.Clamp((int)ready, 0, 6),
        };

        for (var step = 1; step <= 6; step++)
        {
            var cand = (curSlot + dir * step + 7) % 7;

            if (OwnsWeaponSlot(player, cand))
                return cand;
        }

        return -1;
    }

    private static bool OwnsWeaponSlot(WorldPlayerSession player, int slot) => slot switch
    {
        0 => player.WeaponsOwned[(int)DoomWeaponType.Fist] || player.WeaponsOwned[(int)DoomWeaponType.Chainsaw],
        2 => player.WeaponsOwned[(int)DoomWeaponType.Shotgun] || player.WeaponsOwned[(int)DoomWeaponType.SuperShotgun],
        _ => player.WeaponsOwned[slot],
    };

    private struct InputEdges
    {
        public float LookX;
        public float WeaponWheel;
        public int WeaponStep;
        public int WeaponChange;
        public bool UsePress;
        public bool FirePress;
    }
}
