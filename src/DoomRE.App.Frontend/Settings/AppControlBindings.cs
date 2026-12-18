namespace DoomRE;

/// <summary>Rebindable keyboard map for classic DOOM gameplay actions, Controls UI, and config persistence.</summary>
[App]
public class AppControlBindings
{
    public const int ActionCount = 10;

    /// <summary>All keyboard keys eligible for binding in the Controls menu.</summary>
    public static readonly Keys[] BindableKeys = BuildBindableKeys();

    private static readonly Keys[] DefaultKeys =
    [
        Keys.W,
        Keys.S,
        Keys.A,
        Keys.D,
        Keys.Left,
        Keys.Right,
        Keys.LeftControl,
        Keys.E,
        Keys.LeftShift,
        Keys.LeftAlt,
    ];

    private static readonly string[] ActionLabels =
    [
        "MOVE FORWARD",
        "MOVE BACKWARD",
        "STRAFE LEFT",
        "STRAFE RIGHT",
        "TURN LEFT",
        "TURN RIGHT",
        "FIRE",
        "USE / OPEN",
        "RUN",
        "STRAFE ON",
    ];

    private static readonly string[] ConfigKeys =
    [
        "key_forward",
        "key_backward",
        "key_strafeleft",
        "key_straferight",
        "key_turnleft",
        "key_turnright",
        "key_fire",
        "key_use",
        "key_run",
        "key_strafe",
    ];

    private readonly Keys[] keys = new Keys[ActionCount];

    public AppControlBindings()
    {
        ResetDefaults();
    }

    /// <summary>Gets the key currently bound to <paramref name="action"/>.</summary>
    public Keys Get(DoomControlAction action) => keys[(int)action];

    /// <summary>Binds <paramref name="key"/> to <paramref name="action"/> if <paramref name="key"/> is valid.</summary>
    public void Set(DoomControlAction action, Keys key)
    {
        if (key != Keys.Unknown)
            keys[(int)action] = key;
    }

    /// <summary>Restores all gameplay key bindings to their default WASD + arrows layout.</summary>
    public void ResetDefaults()
    {
        for (var i = 0; i < ActionCount; i++)
            keys[i] = DefaultKeys[i];
    }

    /// <summary>Returns the uppercase menu label for <paramref name="action"/>.</summary>
    public static string GetLabel(DoomControlAction action) => ActionLabels[(int)action];

    /// <summary>Returns the <c>doomre.cfg</c> key name for <paramref name="action"/>.</summary>
    public static string GetConfigKey(DoomControlAction action) => ConfigKeys[(int)action];

    /// <summary>Formats <paramref name="key"/> into a compact uppercase string compatible with the classic DOOM HUD font.</summary>
    public static string FormatKeyName(Keys key) => key switch
    {
        Keys.LeftControl => "LCTRL",
        Keys.RightControl => "RCTRL",
        Keys.LeftShift => "LSHIFT",
        Keys.RightShift => "RSHIFT",
        Keys.LeftAlt => "LALT",
        Keys.RightAlt => "RALT",
        Keys.Space => "SPACE",
        Keys.Backspace => "BKSP",
        Keys.GraveAccent => "TILDE",
        Keys.LeftBracket => "[",
        Keys.RightBracket => "]",
        Keys.Backslash => "\\",
        Keys.Semicolon => ";",
        Keys.Apostrophe => "'",
        Keys.Comma => ",",
        Keys.Period => ".",
        Keys.Slash => "/",
        Keys.Minus => "-",
        Keys.Equal => "=",
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        _ => key.ToString().ToUpperInvariant(),
    };

    private static Keys[] BuildBindableKeys()
    {
        var list = new List<Keys>();

        foreach (var key in Enum.GetValues<Keys>())
        {
            if (key is Keys.Unknown or Keys.Escape or Keys.PrintScreen or Keys.Pause or Keys.Menu
                or Keys.CapsLock or Keys.NumLock or Keys.ScrollLock or Keys.LeftSuper or Keys.RightSuper)
                continue;

            list.Add(key);
        }

        return [.. list];
    }
}
