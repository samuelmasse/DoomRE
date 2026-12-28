namespace DoomRE;

/// <summary>Loads and persists <see cref="AppUserSettings"/> in <c>Settings.toml</c>.</summary>
[App]
public class AppSettingsStore(GameUserPaths userPaths, AppUserSettings settings)
{
    /// <summary>Gets the resolved path to the active <c>Settings.toml</c> file.</summary>
    public string SettingsPath => userPaths.SettingsPath;

    /// <summary>Reads <see cref="SettingsPath"/> if present and applies all recognized settings.</summary>
    public void Load()
    {
        var path = SettingsPath;

        if (!File.Exists(path))
            return;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = StripComment(raw).Trim();

            if (line.Length == 0 || line[0] == '[')
                continue;

            var sep = line.IndexOf('=');

            if (sep <= 0)
                continue;

            var key = line[..sep].Trim();
            var value = Unquote(line[(sep + 1)..].Trim());
            ApplyEntry(key, value);
        }
    }

    /// <summary>Writes all current settings to <see cref="SettingsPath"/> atomically.</summary>
    public void Save()
    {
        var path = SettingsPath;
        var dir = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var sb = new StringBuilder(512);
        sb.AppendLine("# DoomRE Gameplay, Audio, and Renderer Settings");
        sb.AppendLine("# Edit freely or delete this file to restore defaults.");
        sb.AppendLine("# Display placement, VSync, and FPS limits live in Window.toml.");
        sb.AppendLine("# Key, mouse, and controller bindings live in Controls.toml.");
        sb.AppendLine();
        sb.Append("ScreenBlocks = ").AppendLine(settings.ScreenBlocks.ToString(CultureInfo.InvariantCulture));
        sb.Append("GammaLevel = ").AppendLine(settings.GammaLevel.ToString(CultureInfo.InvariantCulture));
        sb.Append("SfxVolume = ").AppendLine(settings.SfxVolume.ToString(CultureInfo.InvariantCulture));
        sb.Append("MusicVolume = ").AppendLine(settings.MusicVolume.ToString(CultureInfo.InvariantCulture));
        sb.Append("MouseSensitivity = ").AppendLine(settings.MouseSensitivity.ToString(CultureInfo.InvariantCulture));
        sb.Append("AlwaysRun = ").AppendLine(settings.AlwaysRun ? "true" : "false");
        sb.Append("ShowMessages = ").AppendLine(settings.ShowMessages ? "true" : "false");
        sb.Append("RenderMode = \"").Append(settings.RenderMode).AppendLine("\"");
        sb.Append("RenderScale = ").AppendLine(settings.RenderScale.ToString(CultureInfo.InvariantCulture));
        sb.Append("MusicMode = \"").Append(settings.MusicMode).AppendLine("\"");

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, sb.ToString());
        File.Move(tmp, path, true);
    }

    private void ApplyEntry(string key, string value)
    {
        switch (key)
        {
            case "ScreenBlocks" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.ScreenBlocks = n; return;
            case "GammaLevel" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.GammaLevel = n; return;
            case "SfxVolume" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.SfxVolume = n; return;
            case "MusicVolume" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.MusicVolume = n; return;
            case "MouseSensitivity" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.MouseSensitivity = n; return;
            case "AlwaysRun" when bool.TryParse(value, out var b): settings.AlwaysRun = b; return;
            case "ShowMessages" when bool.TryParse(value, out var b): settings.ShowMessages = b; return;
            case "RenderMode" when Enum.TryParse<DoomRenderMode>(value, true, out var mode) && Enum.IsDefined(mode):
                settings.RenderMode = mode;
                return;
            case "RenderScale" when int.TryParse(value, CultureInfo.InvariantCulture, out var n): settings.RenderScale = n; return;
            case "MusicMode" when Enum.TryParse<DoomMusicMode>(value, true, out var music) && Enum.IsDefined(music):
                settings.MusicMode = music;
                return;
        }
    }

    private static string StripComment(string line)
    {
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
                inQuotes = !inQuotes;
            else if (line[i] == '#' && !inQuotes)
                return line[..i];
        }

        return line;
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"'
            ? value[1..^1]
            : value;
}
