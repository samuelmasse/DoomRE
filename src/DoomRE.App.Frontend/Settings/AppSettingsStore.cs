namespace DoomRE;

/// <summary>Loads and persists <see cref="AppUserSettings"/> and <see cref="AppControlBindings"/> in <c>doomre.cfg</c>.</summary>
[App]
public class AppSettingsStore(AppUserPaths userPaths, AppUserSettings settings, AppControlBindings bindings)
{
    /// <summary>Gets the resolved path to the active <c>doomre.cfg</c> file.</summary>
    public string ConfigPath => userPaths.ConfigPath;

    /// <summary>Reads <see cref="ConfigPath"/> if present and applies all recognized settings and key bindings.</summary>
    public void Load()
    {
        var path = ConfigPath;

        if (!File.Exists(path))
            return;

        foreach (var raw in File.ReadAllLines(path))
        {
            var sep = raw.IndexOf('=');

            if (sep <= 0)
                continue;

            var key = raw[..sep].Trim();
            var value = raw[(sep + 1)..].Trim();
            ApplyEntry(key, value);
        }
    }

    /// <summary>Writes all current settings and key bindings to <see cref="ConfigPath"/>.</summary>
    public void Save()
    {
        var path = ConfigPath;
        var dir = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var lines = new List<string>(20)
        {
            $"screen_blocks={settings.ScreenBlocks}",
            $"gamma_level={settings.GammaLevel}",
            $"sfx_volume={settings.SfxVolume}",
            $"music_volume={settings.MusicVolume}",
            $"mouse_sensitivity={settings.MouseSensitivity}",
            $"always_run={settings.AlwaysRun}",
            $"show_messages={settings.ShowMessages}",
            $"render_mode={settings.RenderMode}",
            $"render_scale={settings.RenderScale}",
            $"music_mode={settings.MusicMode}",
        };

        for (var i = 0; i < AppControlBindings.ActionCount; i++)
        {
            var action = (DoomControlAction)i;
            lines.Add($"{AppControlBindings.GetConfigKey(action)}={bindings.Get(action)}");
        }

        File.WriteAllLines(path, lines);
    }

    private void ApplyEntry(string key, string value)
    {
        switch (key)
        {
            case "screen_blocks" when int.TryParse(value, out var n): settings.ScreenBlocks = n; return;
            case "gamma_level" when int.TryParse(value, out var n): settings.GammaLevel = n; return;
            case "sfx_volume" when int.TryParse(value, out var n): settings.SfxVolume = n; return;
            case "music_volume" when int.TryParse(value, out var n): settings.MusicVolume = n; return;
            case "mouse_sensitivity" when int.TryParse(value, out var n): settings.MouseSensitivity = n; return;
            case "always_run" when bool.TryParse(value, out var b): settings.AlwaysRun = b; return;
            case "show_messages" when bool.TryParse(value, out var b): settings.ShowMessages = b; return;
            case "render_mode" when Enum.TryParse<DoomRenderMode>(value, true, out var mode) && Enum.IsDefined(mode):
                settings.RenderMode = mode;
                return;
            case "render_scale" when int.TryParse(value, out var n): settings.RenderScale = n; return;
            case "music_mode" when Enum.TryParse<DoomMusicMode>(value, true, out var music) && Enum.IsDefined(music):
                settings.MusicMode = music;
                return;
        }

        for (var i = 0; i < AppControlBindings.ActionCount; i++)
        {
            var action = (DoomControlAction)i;

            if (string.Equals(key, AppControlBindings.GetConfigKey(action), StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<Keys>(value, true, out var parsed)
                && Enum.IsDefined(parsed)
                && parsed != Keys.Unknown)
            {
                bindings.Set(action, parsed);
                return;
            }
        }
    }
}
