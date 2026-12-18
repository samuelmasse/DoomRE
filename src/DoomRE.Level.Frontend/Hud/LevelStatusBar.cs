namespace DoomRE;

/// <summary>Authentic 32px DOOM status bar (<c>STBAR</c>) and 42-patch Doomguy face state machine (<c>st_stuff.c</c>).</summary>
[Level]
public class LevelStatusBar(
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    WorldSession session,
    WorldRandom random,
    LevelThinkerOrder thinkers)
{
    public const int BarHeight = 32;
    public const int BarY = AppFrameBuffer.DefaultHeight - BarHeight;
    private const int PainGrades = 5;
    private const int Stride = 8;
    private const int StraightOffset = 0;
    private const int TurnOffset = 3;
    private const int OuchOffset = 5;
    private const int EvilGrinOffset = 6;
    private const int RampageOffset = 7;
    private const int GodFaceIndex = PainGrades * Stride;
    private const int DeadFaceIndex = GodFaceIndex + 1;

    private readonly bool[] prevWeapons = new bool[DoomInfoCatalog.WeaponCount];
    private readonly WadPatch?[] faces = new WadPatch?[DeadFaceIndex + 1];
    private FaceState face;
    private bool initialized;

    /// <summary>Gets the active Doomguy face slot index (0..41) for shared status bar rendering.</summary>
    public int ActiveFaceIndex => face.FaceIndex;

    /// <summary>Updates Doomguy face expressions and weapon-pickup grin state at 35 Hz (<c>ST_Ticker</c>).</summary>
    public void Tick(WorldPlayerSession player)
    {
        if (!initialized)
            InitState(player);

        UpdateFace(player);
    }

    /// <summary>Draws the status bar, numbers, arms grid, key icons, ammo counts, and face at <c>y = 168..199</c>.</summary>
    public void Draw(WorldPlayerSession player)
    {
        DrawPatchAt("STBAR", 0, BarY);

        if (session.State.Rules.Deathmatch != 0)
            DrawTallNumber(138, 171, SumFrags(player), 2, false);
        else DrawArmsGrid(player);

        if (session.State.Rules.IsNetGame)
            DrawPatchAt($"STFB{session.State.Totals.DisplayPlayer}", 143, 169);

        var ammoType = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).Ammo;

        if (ammoType != DoomAmmoType.NoAmmo)
            DrawTallNumber(44, 171, player.Ammo[(int)ammoType], 3, false);

        DrawTallNumber(90, 171, player.Data.Combat.Health, 3, true);
        DrawTallNumber(221, 171, player.Data.Combat.ArmorPoints, 3, true);
        DrawKeys(player);
        DrawAmmoTallies(player);

        var facePatch = faces[Math.Clamp(face.FaceIndex, 0, DeadFaceIndex)];

        if (facePatch != null)
            frameBuffer.DrawPatch(facePatch, (143, 168));
    }

    private void InitState(WorldPlayerSession player)
    {
        initialized = true;
        face.OldHealth = player.Data.Combat.Health;
        face.FaceIndex = 1;
        face.FaceCount = 1;
        player.WeaponsOwned.CopyTo(prevWeapons);
        LoadFaces();
    }

    private void LoadFaces()
    {
        for (var g = 0; g < PainGrades; g++)
        {
            var b = g * Stride;
            faces[b + StraightOffset] = patches.TryGet($"STFST{g}0");
            faces[b + StraightOffset + 1] = patches.TryGet($"STFST{g}1");
            faces[b + StraightOffset + 2] = patches.TryGet($"STFST{g}2");
            faces[b + TurnOffset] = patches.TryGet($"STFTR{g}0");
            faces[b + TurnOffset + 1] = patches.TryGet($"STFTL{g}0");
            faces[b + OuchOffset] = patches.TryGet($"STFOUCH{g}");
            faces[b + EvilGrinOffset] = patches.TryGet($"STFEVL{g}");
            faces[b + RampageOffset] = patches.TryGet($"STFKILL{g}");
        }

        faces[GodFaceIndex] = patches.TryGet("STFGOD0");
        faces[DeadFaceIndex] = patches.TryGet("STFDEAD0");
    }

    private void UpdateFace(WorldPlayerSession player)
    {
        var hp = player.Data.Combat.Health;
        var grade = CalcPainGrade(hp);

        if (face.Priority < 10 && hp <= 0)
        {
            face.Priority = 9;
            face.FaceIndex = DeadFaceIndex;
            face.FaceCount = 1;
        }

        if (face.Priority < 9 && player.Data.View.BonusCount > 0 && CheckNewWeapon(player))
        {
            face.Priority = 8;
            face.FaceCount = 2 * WorldSession.TicRate;
            face.FaceIndex = grade * Stride + EvilGrinOffset;
        }

        if (face.Priority < 8 && player.Data.View.DamageCount > 0 && player.Data.AttackerSlot != player.Data.MobjSlot)
            ApplyDamageFace(player, hp, grade);

        if (face.Priority < 7 && player.Data.View.DamageCount > 0)
        {
            face.Priority = 7;
            face.FaceCount = WorldSession.TicRate;
            face.FaceIndex = grade * Stride + (face.OldHealth - hp > 20 ? OuchOffset : RampageOffset);
        }

        UpdateRampageAndGodFace(player, grade);

        if (face.FaceCount <= 0)
        {
            face.FaceIndex = grade * Stride + (random.MRandom() % 3);
            face.FaceCount = WorldSession.TicRate / 2;
            face.Priority = 0;
        }

        face.FaceCount--;
        face.OldHealth = hp;
    }

    private void UpdateRampageAndGodFace(WorldPlayerSession player, int grade)
    {
        if (face.Priority < 6)
        {
            if (player.Data.Combat.AttackDown)
            {
                if (face.AttackTimer < 0)
                    face.AttackTimer = 2 * WorldSession.TicRate;
                else if (--face.AttackTimer == 0)
                {
                    face.Priority = 5;
                    face.FaceIndex = grade * Stride + RampageOffset;
                    face.FaceCount = 1;
                    face.AttackTimer = 1;
                }
            }
            else face.AttackTimer = -1;
        }

        var god = (player.Data.Meta.Cheats & DoomCheatFlags.GodMode) != 0
            || player.Powers[(int)DoomPowerType.Invulnerability] > 0;

        if (face.Priority < 5 && god)
        {
            face.Priority = 4;
            face.FaceIndex = GodFaceIndex;
            face.FaceCount = 1;
        }
    }

    private void ApplyDamageFace(WorldPlayerSession player, int hp, int grade)
    {
        face.Priority = 7;
        face.FaceCount = WorldSession.TicRate;

        // Fixed vanilla Ouch Face bug: oldHealth - newHealth > 20 (vanilla mistakenly reversed the operands).
        if (face.OldHealth - hp > 20)
        {
            face.Priority = 8;
            face.FaceIndex = grade * Stride + OuchOffset;
            return;
        }

        if (thinkers.TryGet(player.Data.MobjSlot, out var mo)
            && thinkers.TryGet(player.Data.AttackerSlot, out var attacker))
        {
            var badAng = DoomTables.PointToAngle((attacker.Position.X - mo.Position.X, attacker.Position.Y - mo.Position.Y));
            var diff = badAng - mo.Angle;
            var right = diff > BamAngle.Ang180;
            var absDiff = right ? BamAngle.Negate(diff) : diff;

            if (absDiff < BamAngle.Ang45)
                face.FaceIndex = grade * Stride + RampageOffset;
            else face.FaceIndex = grade * Stride + TurnOffset + (right ? 0 : 1);

            return;
        }

        face.FaceIndex = grade * Stride + RampageOffset;
    }

    private bool CheckNewWeapon(WorldPlayerSession player)
    {
        var gained = false;

        for (var i = 0; i < player.WeaponsOwned.Length; i++)
        {
            if (player.WeaponsOwned[i] != prevWeapons[i])
            {
                if (player.WeaponsOwned[i])
                    gained = true;

                prevWeapons[i] = player.WeaponsOwned[i];
            }
        }

        return gained;
    }

    private void DrawArmsGrid(WorldPlayerSession player)
    {
        DrawPatchAt("STARMS", 104, BarY);

        for (var i = 0; i < 6; i++)
        {
            var owned = player.WeaponsOwned[i + 1];
            var prefix = owned ? "STYSNUM" : "STGNUM";
            var x = 111 + (i % 3) * 12;
            var y = 172 + (i / 3) * 10;
            DrawPatchAt($"{prefix}{i + 2}", x, y);
        }
    }

    private void DrawKeys(WorldPlayerSession player)
    {
        DrawKeySlot(player, DoomCard.BlueCard, DoomCard.BlueSkull, 171);
        DrawKeySlot(player, DoomCard.YellowCard, DoomCard.YellowSkull, 181);
        DrawKeySlot(player, DoomCard.RedCard, DoomCard.RedSkull, 191);
    }

    private void DrawKeySlot(WorldPlayerSession player, DoomCard card, DoomCard skull, int y)
    {
        if (player.Cards[(int)skull])
            DrawPatchAt($"STKEYS{(int)skull}", 239, y);
        else if (player.Cards[(int)card])
            DrawPatchAt($"STKEYS{(int)card}", 239, y);
    }

    private void DrawAmmoTallies(WorldPlayerSession player)
    {
        ReadOnlySpan<int> rows = [173, 179, 191, 185];

        for (var i = 0; i < 4; i++)
        {
            DrawSmallNumber(288, rows[i], player.Ammo[i], 3);
            DrawSmallNumber(314, rows[i], player.MaxAmmo[i], 3);
        }
    }

    private void DrawTallNumber(int rightX, int y, int value, int maxDigits, bool percent)
    {
        var zero = patches.TryGet("STTNUM0");

        if (zero == null)
            return;

        if (percent)
            DrawPatchAt("STTPRCNT", rightX, y);

        var neg = value < 0;
        var num = Math.Abs(value);
        var x = rightX;
        var w = zero.Width;
        var digits = maxDigits;

        if (num == 0)
        {
            frameBuffer.DrawPatch(zero, (x - w, y));
            return;
        }

        while (num > 0 && digits-- > 0)
        {
            x -= w;
            DrawPatchAt($"STTNUM{num % 10}", x, y);
            num /= 10;
        }

        if (neg)
            DrawPatchAt("STTMINUS", x - 8, y);
    }

    private void DrawSmallNumber(int rightX, int y, int value, int maxDigits)
    {
        var zero = patches.TryGet("STYSNUM0");

        if (zero == null)
            return;

        var num = Math.Max(0, value);
        var x = rightX;
        var w = zero.Width;

        if (num == 0)
        {
            frameBuffer.DrawPatch(zero, (x - w, y));
            return;
        }

        while (num > 0 && maxDigits-- > 0)
        {
            x -= w;
            DrawPatchAt($"STYSNUM{num % 10}", x, y);
            num /= 10;
        }
    }

    private void DrawPatchAt(string name, int x, int y)
    {
        var patch = patches.TryGet(name);

        if (patch != null)
            frameBuffer.DrawPatch(patch, (x, y));
    }

    private static int CalcPainGrade(int health) =>
        Math.Clamp((PainGrades * (100 - Math.Clamp(health, 0, 100))) / 101, 0, PainGrades - 1);

    private static int SumFrags(WorldPlayerSession player)
    {
        var sum = 0;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            sum += player.Frags[i];

        return sum;
    }

    private struct FaceState
    {
        public int FaceIndex;
        public int FaceCount;
        public int Priority;
        public int OldHealth;
        public int AttackTimer;
    }
}
