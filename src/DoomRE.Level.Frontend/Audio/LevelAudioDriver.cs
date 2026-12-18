namespace DoomRE;

/// <summary>Drains <see cref="LevelEvents"/> sound/music queues into <see cref="AppAudio"/> with spatial tracking.</summary>
[Level]
public class LevelAudioDriver(
    AppWadContent wadContent,
    AppGameCatalog catalog,
    AppUserSettings settings,
    AppAudio audio,
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelEvents events)
{
    private const int SectorOriginBias = 0x100000;

    private int lastSecretCount = -1;

    /// <summary>Starts the active map's default MUS/MIDI background music track.</summary>
    public void StartLevelMusic()
    {
        var track = catalog.GetMapMusicName(wadContent.Identity.Mode, session.State.Episode, session.State.Map);
        audio.PlayMusic($"D_{track}", true);
    }

    /// <summary>Drains queued simulation sounds/music and updates moving channel attenuation and pan.</summary>
    public void PumpEvents()
    {
        var (listenerPos, listenerAngle) = GetListenerPose();
        var openClip = IsOpenClippingMap();
        var curSecrets = session.Players[session.State.Totals.DisplayPlayer].Data.Meta.SecretCount;

        if (lastSecretCount >= 0 && curSecrets > lastSecretCount && settings.RenderMode == DoomRenderMode.Modern)
            audio.PlayGlobalSfx("DSSECRET", 64);

        lastSecretCount = curSecrets;

        if (events.PendingMusic != DoomMusicId.mus_None)
        {
            var name = DoomInfoCatalog.GetMusicName(events.PendingMusic);

            if (!string.IsNullOrEmpty(name))
                audio.PlayMusic($"D_{name}", events.MusicLooping);

            events.ClearMusicRequest();
        }

        for (var i = 0; i < events.Sounds.Count; i++)
        {
            var ev = events.Sounds[i];
            var info = DoomInfoCatalog.GetSfx(ev.SoundId);

            if (string.IsNullOrEmpty(info.Name))
                continue;

            var lump = $"DS{info.Name.ToUpperInvariant()}";
            var originKey = ev.OriginSlot >= 0 ? ev.OriginSlot : ev.SectorIndex >= 0 ? SectorOriginBias + ev.SectorIndex : -1;
            var pitch = ComputePitch(ev.SoundId);
            var isSelf = ev.OriginSlot >= 0 && ev.OriginSlot == session.Players[session.State.Totals.DisplayPlayer].Data.MobjSlot;
            var spatial = !ev.IsGlobal && !isSelf;

            audio.PlaySpatialSfx(lump, originKey, ev.Position, listenerPos, listenerAngle, info.Priority, openClip, spatial, pitch);
        }

        events.Sounds.Clear();
        audio.UpdateSpatialChannels(listenerPos, listenerAngle, ResolveOriginPosition);
    }

    private (Vec2i Pos, uint Angle) GetListenerPose()
    {
        var player = session.Players[session.State.Totals.DisplayPlayer];

        if (thinkers.TryGet(player.Data.MobjSlot, out var mo))
            return ((mo.Position.X, mo.Position.Y), mo.Angle);

        return (Vec2i.Zero, 0u);
    }

    private Vec2i? ResolveOriginPosition(int originKey)
    {
        if (originKey >= SectorOriginBias)
        {
            var secIdx = originKey - SectorOriginBias;

            if ((uint)secIdx >= (uint)map.Sectors.Length)
                return null;

            var org = map.Sectors[secIdx].Audio.SoundOrigin;
            return new Vec2i(org.X, org.Y);
        }

        return thinkers.TryGet(originKey, out var mo) ? new Vec2i(mo.Position.X, mo.Position.Y) : null;
    }

    private float ComputePitch(DoomSfxId sfx)
    {
        if (sfx is DoomSfxId.sfx_sawup or DoomSfxId.sfx_sawidl or DoomSfxId.sfx_sawful or DoomSfxId.sfx_sawhit
            or DoomSfxId.sfx_itemup or DoomSfxId.sfx_tink)
            return 1f;

        var jitter = (random.MRandom() % 33) - 16;
        return MathF.Pow(2f, jitter / 192f);
    }

    private bool IsOpenClippingMap() =>
        (wadContent.Identity.Mode != DoomGameMode.Commercial && session.State.Episode == 1 && session.State.Map == 8)
        || (wadContent.Identity.Mode == DoomGameMode.Commercial && session.State.Map == 8);
}
