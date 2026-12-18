namespace DoomRE;

/// <summary>Samples keyboard and mouse state into 35 Hz <see cref="DoomTicCmd"/> structs (<c>G_BuildTiccmd</c>).</summary>
[Level]
public class LevelInput(
    RootKeyboard keyboard,
    RootMouse mouse,
    RootInput input,
    AppUserSettings settings,
    AppControlBindings bindings)
{
    private const int SlowTurnTics = 6;
    private static readonly int[] ForwardSpeeds = [0x19, 0x32];
    private static readonly int[] SideSpeeds = [0x18, 0x28];
    private static readonly int[] AngleTurnSpeeds = [640, 1280, 320];

    private int turnHeld;
    private int lastMouseTurnBam;
    private InputEdges edges = new() { WeaponChange = -1 };

    /// <summary>Returns the pending sub-tic visual mouse yaw delta (in BAM units) since the last 35 Hz simulation tick.</summary>
    public int PeekSubTicYawOffset()
    {
        if (!mouse.Track || IsStrafeOnDown() || edges.MouseX == 0f)
            return 0;

        var turn = -(int)(edges.MouseX * (settings.MouseSensitivity + 5) * 4.0f);
        return Math.Clamp(turn, short.MinValue, short.MaxValue) << 16;
    }

    /// <summary>Returns and clears the mouse yaw BAM delta committed during the most recent <see cref="SampleTicCmd"/> call.</summary>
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
        edges.MouseX = 0f;
        edges.WheelY = 0f;
    }

    /// <summary>Accumulates per-render-frame mouse deltas, wheel steps, and one-shot button edges between 35 Hz ticks.</summary>
    public void PollFrameEdges()
    {
        if (mouse.Track)
            edges.MouseX += mouse.Delta.X;

        if (mouse.Wheel.Y != 0f)
            edges.WheelY += mouse.Wheel.Y;

        if (keyboard.IsKeyPressed(bindings.Get(DoomControlAction.Use)) || keyboard.IsKeyPressed(Keys.Space))
            edges.UsePress = true;

        if (keyboard.IsKeyPressed(bindings.Get(DoomControlAction.Fire))
            || keyboard.IsKeyPressed(Keys.RightControl)
            || mouse.IsMainPressed())
            edges.FirePress = true;

        for (var i = 0; i < 7; i++)
        {
            if (keyboard.IsKeyPressed(Keys.D1 + i))
                edges.WeaponChange = i;
        }
    }

    /// <summary>Builds one deterministic <see cref="DoomTicCmd"/> for the local console player.</summary>
    public DoomTicCmd SampleTicCmd(short consistancy, WorldPlayerSession player)
    {
        var (forward, side, turn) = SampleMovement();
        byte buttons = 0;

        if (edges.FirePress || IsFireDown())
            buttons |= DoomTicCmd.BtAttack;

        if (edges.UsePress || IsUseDown())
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
        var runHeld = keyboard.IsKeyDown(bindings.Get(DoomControlAction.Run)) || keyboard.IsKeyDown(Keys.RightShift);
        var speed = (settings.AlwaysRun ^ runHeld) ? 1 : 0;
        var forward = 0;
        var side = 0;
        var turn = 0;

        if (keyboard.IsKeyDown(bindings.Get(DoomControlAction.Forward)) || keyboard.IsKeyDown(Keys.Up))
            forward += ForwardSpeeds[speed];

        if (keyboard.IsKeyDown(bindings.Get(DoomControlAction.Backward)) || keyboard.IsKeyDown(Keys.Down))
            forward -= ForwardSpeeds[speed];

        if (keyboard.IsKeyDown(bindings.Get(DoomControlAction.StrafeRight)))
            side += SideSpeeds[speed];

        if (keyboard.IsKeyDown(bindings.Get(DoomControlAction.StrafeLeft)))
            side -= SideSpeeds[speed];

        SampleTurnAndMouse(speed, ref side, ref turn);
        return (forward, side, turn);
    }

    private void SampleTurnAndMouse(int speed, ref int side, ref int turn)
    {
        var turnLeft = keyboard.IsKeyDown(bindings.Get(DoomControlAction.TurnLeft));
        var turnRight = keyboard.IsKeyDown(bindings.Get(DoomControlAction.TurnRight));
        var strafeOn = IsStrafeOnDown();

        if (strafeOn)
        {
            turnHeld = 0;

            if (turnRight)
                side += SideSpeeds[speed];

            if (turnLeft)
                side -= SideSpeeds[speed];
        }
        else
        {
            turnHeld = (turnLeft || turnRight) ? turnHeld + 1 : 0;
            var turnSpeed = turnHeld < SlowTurnTics ? 2 : speed;

            if (turnRight)
                turn -= AngleTurnSpeeds[turnSpeed];

            if (turnLeft)
                turn += AngleTurnSpeeds[turnSpeed];
        }

        lastMouseTurnBam = 0;

        if (edges.MouseX != 0f)
        {
            if (strafeOn)
                side += (int)(edges.MouseX * 2.0f);
            else
            {
                var mouseTurn = -(int)(edges.MouseX * (settings.MouseSensitivity + 5) * 4.0f);
                turn += mouseTurn;
                lastMouseTurnBam = Math.Clamp(mouseTurn, short.MinValue, short.MaxValue) << 16;
            }

            edges.MouseX = 0f;
        }
    }

    private int ResolveWeaponChange(WorldPlayerSession player)
    {
        if (edges.WeaponChange >= 0)
        {
            var requested = edges.WeaponChange;
            edges.WeaponChange = -1;
            edges.WheelY = 0f;
            return requested;
        }

        if (MathF.Abs(edges.WheelY) < 0.5f)
            return -1;

        var dir = edges.WheelY > 0f ? 1 : -1;
        edges.WheelY = 0f;
        return PickWheelWeaponSlot(player, dir);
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

    private bool IsFireDown() =>
        keyboard.IsKeyDown(bindings.Get(DoomControlAction.Fire))
        || keyboard.IsKeyDown(Keys.RightControl)
        || mouse.IsMainDown();

    private bool IsUseDown() =>
        keyboard.IsKeyDown(bindings.Get(DoomControlAction.Use))
        || keyboard.IsKeyDown(Keys.Space);

    private bool IsStrafeOnDown() =>
        keyboard.IsKeyDown(bindings.Get(DoomControlAction.StrafeOn))
        || keyboard.IsKeyDown(Keys.RightAlt)
        || mouse.IsSecondaryDown();

    private struct InputEdges
    {
        public float MouseX;
        public float WheelY;
        public int WeaponChange;
        public bool UsePress;
        public bool FirePress;
    }
}
