namespace DoomRE;

/// <summary>Persistent runtime preferences for video, audio, and input shared across menus and levels.</summary>
[App]
public class AppUserSettings
{
    public const int MinScreenBlocks = 3;
    public const int MaxScreenBlocks = 11;
    public const int MaxGammaLevel = 4;
    public const int MaxVolume = 15;
    public const int MaxMouseSensitivity = 15;
    public const int MinRenderScale = 25;
    public const int MaxRenderScale = 200;

    private SettingsState state = new()
    {
        ScreenBlocks = 10,
        SfxVolume = 10,
        MusicVolume = 8,
        MouseSensitivity = 5,
        RenderScale = 100,
        AlwaysRun = true,
        ShowMessages = true,
        RenderMode = DoomRenderMode.Modern,
        MusicMode = DoomMusicMode.Auto,
    };

    /// <summary>Gets or sets the active viewport size block count (3..11; 10 = full viewport + status bar, 11 = full screen).</summary>
    public int ScreenBlocks
    {
        get => state.ScreenBlocks;
        set => state.ScreenBlocks = Math.Clamp(value, MinScreenBlocks, MaxScreenBlocks);
    }

    /// <summary>Gets or sets the active PLAYPAL gamma correction level (0..4).</summary>
    public int GammaLevel
    {
        get => state.GammaLevel;
        set => state.GammaLevel = Math.Clamp(value, 0, MaxGammaLevel);
    }

    /// <summary>Gets or sets the SFX volume step (0..15).</summary>
    public int SfxVolume
    {
        get => state.SfxVolume;
        set => state.SfxVolume = Math.Clamp(value, 0, MaxVolume);
    }

    /// <summary>Gets or sets the music volume step (0..15).</summary>
    public int MusicVolume
    {
        get => state.MusicVolume;
        set => state.MusicVolume = Math.Clamp(value, 0, MaxVolume);
    }

    /// <summary>Gets or sets the horizontal mouse turn sensitivity step (0..15).</summary>
    public int MouseSensitivity
    {
        get => state.MouseSensitivity;
        set => state.MouseSensitivity = Math.Clamp(value, 0, MaxMouseSensitivity);
    }

    /// <summary>Gets or sets the internal 3D rendering resolution scale percentage for Modern Vulkan mode (25..200).</summary>
    public int RenderScale
    {
        get => state.RenderScale;
        set => state.RenderScale = Math.Clamp(value, MinRenderScale, MaxRenderScale);
    }

    /// <summary>Gets a mutable reference to whether always-run is enabled by default.</summary>
    public ref bool AlwaysRun => ref state.AlwaysRun;
    /// <summary>Gets a mutable reference to whether top-left HUD messages are displayed.</summary>
    public ref bool ShowMessages => ref state.ShowMessages;
    /// <summary>Gets a mutable reference to the active video renderer mode (Classic 320x200 or Modern full-resolution Vulkan).</summary>
    public ref DoomRenderMode RenderMode => ref state.RenderMode;
    /// <summary>Gets a mutable reference to the active soundtrack source preference (Auto, IDKFA Remix, SC-55, or OPL2).</summary>
    public ref DoomMusicMode MusicMode => ref state.MusicMode;

    private struct SettingsState
    {
        public int ScreenBlocks;
        public int GammaLevel;
        public int SfxVolume;
        public int MusicVolume;
        public int MouseSensitivity;
        public int RenderScale;
        public bool AlwaysRun;
        public bool ShowMessages;
        public DoomRenderMode RenderMode;
        public DoomMusicMode MusicMode;
    }
}
