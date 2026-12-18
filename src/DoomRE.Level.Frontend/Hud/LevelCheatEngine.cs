namespace DoomRE;

/// <summary>Classic DOOM typed cheat detector (<c>IDDQD</c>, <c>IDKFA</c>, <c>IDCLIP</c>, <c>IDCLEV</c>, <c>IDDT</c>).</summary>
[Level]
public class LevelCheatEngine(
    AppWadContent wadContent,
    WorldSession session,
    LevelThinkerOrder thinkers,
    LevelEvents events,
    LevelAutomap automap)
{
    private const int BufferSize = 16;

    private readonly char[] ring = new char[BufferSize];
    private int count;
    private int pendingWarpEpisode = -1;
    private int pendingWarpMap = -1;

    /// <summary>Gets and clears any pending <c>IDCLEV</c> warp request.</summary>
    public bool TryConsumeWarp(out int episode, out int map)
    {
        if (pendingWarpMap > 0)
        {
            episode = pendingWarpEpisode;
            map = pendingWarpMap;
            pendingWarpEpisode = -1;
            pendingWarpMap = -1;
            return true;
        }

        episode = 0;
        map = 0;
        return false;
    }

    /// <summary>Consumes text runes typed since the last update and executes matching singleplayer cheats.</summary>
    public void ProcessText(IReadOnlyList<Rune> text, WorldPlayerSession player)
    {
        if (text.Count == 0 || session.State.Rules.IsNetGame || session.State.Rules.Skill == DoomSkill.Nightmare)
            return;

        for (var i = 0; i < text.Count; i++)
        {
            var value = text[i].Value;

            if (value < 32 || value > 126)
                continue;

            PushChar(char.ToLowerInvariant((char)value));
            CheckCheats(player);
        }
    }

    private void PushChar(char ch)
    {
        if (count < BufferSize)
        {
            ring[count++] = ch;
            return;
        }

        ring.AsSpan(1, BufferSize - 1).CopyTo(ring);
        ring[BufferSize - 1] = ch;
    }

    private void CheckCheats(WorldPlayerSession player)
    {
        if (EndsWith("iddqd"))
            ToggleGodMode(player);
        else if (EndsWith("idkfa"))
            GiveFullArsenal(player, true);
        else if (EndsWith("idfa"))
            GiveFullArsenal(player, false);
        else if (EndsWith("idclip") || EndsWith("idspispopd"))
            ToggleNoClip(player);
        else if (EndsWith("idchoppers"))
            ApplyChoppers(player);
        else if (EndsWith("iddt") && automap.IsActive)
            automap.CheatLevel = (automap.CheatLevel + 1) % 3;
        else if (EndsWith("idmypos"))
            ShowPosition(player);
        else if (CheckBehold(player))
            return;
        else if (CheckLevelWarp(player))
            return;
        else CheckMusicCheat(player);
    }

    /// <summary>Toggles classic <c>IDDQD</c> god mode for <paramref name="player"/>.</summary>
    public bool ToggleGodMode(WorldPlayerSession player)
    {
        player.Data.Meta.Cheats ^= DoomCheatFlags.GodMode;
        var active = (player.Data.Meta.Cheats & DoomCheatFlags.GodMode) != 0;

        if (active)
        {
            player.Data.Combat.Health = 100;

            if (thinkers.TryGet(player.Data.MobjSlot, out var mo))
                mo.Health = 100;
        }

        player.Data.Message = active ? "Degreelessness Mode On" : "Degreelessness Mode Off";
        return active;
    }

    /// <summary>Grants full armor, weapons, ammo, and optionally keys (<c>IDKFA</c>/<c>IDFA</c>).</summary>
    public void GiveFullArsenal(WorldPlayerSession player, bool withKeys)
    {
        player.Data.Combat.ArmorPoints = 200;
        player.Data.Combat.ArmorType = 2;

        for (var i = 0; i < player.WeaponsOwned.Length; i++)
        {
            if (i == (int)DoomWeaponType.SuperShotgun && wadContent.Identity.Mode != DoomGameMode.Commercial)
                continue;

            player.WeaponsOwned[i] = true;
        }

        for (var i = 0; i < player.Ammo.Length; i++)
            player.Ammo[i] = player.MaxAmmo[i];

        if (withKeys)
        {
            for (var i = 0; i < player.Cards.Length; i++)
                player.Cards[i] = true;
        }

        player.Data.Message = withKeys ? "Very Happy Ammo Added" : "Ammo (no keys) Added";
    }

    /// <summary>Toggles classic <c>IDCLIP</c> no-clipping mode for <paramref name="player"/>.</summary>
    public bool ToggleNoClip(WorldPlayerSession player)
    {
        player.Data.Meta.Cheats ^= DoomCheatFlags.NoClip;
        var active = (player.Data.Meta.Cheats & DoomCheatFlags.NoClip) != 0;
        player.Data.Message = active ? "No Clipping Mode ON" : "No Clipping Mode OFF";
        return active;
    }

    /// <summary>Toggles a classic <c>IDBEHOLD</c> powerup for <paramref name="player"/>, returning whether it is now active.</summary>
    public bool TogglePowerup(WorldPlayerSession player, DoomPowerType power)
    {
        var idx = (int)power;
        player.Powers[idx] = player.Powers[idx] > 0 ? 0 : power switch
        {
            DoomPowerType.Invulnerability => 30 * WorldSession.TicRate,
            DoomPowerType.Strength => 1,
            DoomPowerType.Invisibility => 60 * WorldSession.TicRate,
            DoomPowerType.IronFeet => 60 * WorldSession.TicRate,
            DoomPowerType.Infrared => 120 * WorldSession.TicRate,
            _ => 1,
        };

        if (power == DoomPowerType.Invisibility && thinkers.TryGet(player.Data.MobjSlot, out var mo))
            mo.Flags = player.Powers[idx] > 0 ? mo.Flags | DoomMobjFlags.Shadow : mo.Flags & ~DoomMobjFlags.Shadow;

        player.Data.Message = "Power-up Toggled";
        return player.Powers[idx] > 0;
    }

    private static void ApplyChoppers(WorldPlayerSession player)
    {
        player.WeaponsOwned[(int)DoomWeaponType.Chainsaw] = true;
        player.Data.Message = "... doesn't suck - GM";
    }

    private void ShowPosition(WorldPlayerSession player)
    {
        if (!thinkers.TryGet(player.Data.MobjSlot, out var mo))
            return;

        var ang = (mo.Angle >> 24) * 360 / 256;
        player.Data.Message = $"ang={ang};x={mo.Position.X >> Fixed16.FracBits},y={mo.Position.Y >> Fixed16.FracBits}";
    }

    private bool CheckBehold(WorldPlayerSession player)
    {
        if (count < 9)
            return false;

        var span = ring.AsSpan(count - 9, 9);

        if (!span[..8].SequenceEqual("idbehold"))
            return false;

        var power = span[8] switch
        {
            'v' => DoomPowerType.Invulnerability,
            's' => DoomPowerType.Strength,
            'i' => DoomPowerType.Invisibility,
            'r' => DoomPowerType.IronFeet,
            'a' => DoomPowerType.AllMap,
            'l' => DoomPowerType.Infrared,
            _ => (DoomPowerType)(-1),
        };

        if ((int)power < 0)
            return false;

        TogglePowerup(player, power);
        return true;
    }

    private bool CheckLevelWarp(WorldPlayerSession player)
    {
        if (count < 8)
            return false;

        var span = ring.AsSpan(count - 8, 8);

        if (!span[..6].SequenceEqual("idclev") || !char.IsAsciiDigit(span[6]) || !char.IsAsciiDigit(span[7]))
            return false;

        var d1 = span[6] - '0';
        var d2 = span[7] - '0';

        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            var m = d1 * 10 + d2;

            if (m < 1 || m > 32)
                return false;

            pendingWarpEpisode = 1;
            pendingWarpMap = m;
        }
        else
        {
            var maxEp = wadContent.Identity.Mode == DoomGameMode.Retail ? 4 : 3;

            if (d1 < 1 || d1 > maxEp || d2 < 1 || d2 > 9)
                return false;

            pendingWarpEpisode = d1;
            pendingWarpMap = d2;
        }

        player.Data.Message = "Changing Level...";
        return true;
    }

    private void CheckMusicCheat(WorldPlayerSession player)
    {
        if (count < 7)
            return;

        var span = ring.AsSpan(count - 7, 7);

        if (!span[..5].SequenceEqual("idmus") || !char.IsAsciiDigit(span[5]) || !char.IsAsciiDigit(span[6]))
            return;

        var idx = (span[5] - '0') * 10 + (span[6] - '0');
        var music = wadContent.Identity.Mode == DoomGameMode.Commercial
            ? DoomMusicId.mus_runnin + Math.Clamp(idx - 1, 0, 31)
            : DoomMusicId.mus_e1m1 + Math.Clamp(((span[5] - '1') * 9) + (span[6] - '1'), 0, 26);

        events.RequestMusic(music, true);
        player.Data.Message = "Music Change";
    }

    private bool EndsWith(ReadOnlySpan<char> token) =>
        count >= token.Length && ring.AsSpan(count - token.Length, token.Length).SequenceEqual(token);
}
