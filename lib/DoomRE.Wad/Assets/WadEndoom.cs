namespace DoomRE;

/// <summary>Parses and renders the classic 80x25 DOS VGA text-mode <c>ENDOOM</c> exit screen lump.</summary>
public class WadEndoom
{
    public const int Columns = 80;
    public const int Rows = 25;
    public const int ExpectedBytes = Columns * Rows * 2;

    private static readonly int[] AnsiForeground =
    [
        30, 34, 32, 36, 31, 35, 33, 37,
        90, 94, 92, 96, 91, 95, 93, 97,
    ];

    private static readonly int[] AnsiBackground = [40, 44, 42, 46, 41, 45, 43, 47];

    // Full 256-entry DOS CP437 glyph map (0x00..0xFF) for authentic ENDOOM box-drawing and block art.
    private static readonly string Cp437 =
        " ☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼" +
        " !\"#$%&'()*+,-./0123456789:;<=>?" +
        "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_" +
        "`abcdefghijklmnopqrstuvwxyz{|}~⌂" +
        "ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜ¢£¥₧ƒ" +
        "áíóúñÑªº¿⌐¬½¼¡«»░▒▓│┤╡╢╖╕╣║╗╝╜╛┐" +
        "└┴┬├─┼╞╟╚╔╩╦╠═╬╧╨╤╥╙╘╒╓╫╪┘┌█▄▌▐▀" +
        "αßΓπΣσµτΦΘΩδ∞φε∩≡±≥≤⌠⌡÷≈°∙·√ⁿ²■ ";

    private readonly byte[] raw;

    private WadEndoom(byte[] raw)
    {
        this.raw = raw;
    }

    /// <summary>Loads the <c>ENDOOM</c> lump from <paramref name="archive"/> if present and valid.</summary>
    public static WadEndoom? TryLoad(WadArchive archive)
    {
        var idx = archive.FindLump("ENDOOM");

        if (idx < 0)
            return null;

        var bytes = archive.GetBytes(idx);
        return bytes.Length >= ExpectedBytes ? new(bytes.ToArray()) : null;
    }

    /// <summary>Decodes the 80x25 buffer into plain Unicode text lines without ANSI color escapes.</summary>
    public string FormatPlainText()
    {
        var sb = new StringBuilder(Rows * (Columns + 2));

        for (var row = 0; row < Rows; row++)
        {
            var line = new char[Columns];

            for (var col = 0; col < Columns; col++)
                line[col] = Cp437[raw[(row * Columns + col) * 2]];

            sb.AppendLine(new string(line).TrimEnd());
        }

        return sb.ToString().TrimEnd('\r', '\n');
    }

    /// <summary>Decodes the 80x25 buffer into a 16-color ANSI SGR string suitable for modern terminals.</summary>
    public string FormatAnsi()
    {
        var sb = new StringBuilder(Rows * (Columns * 4 + 16));

        for (var row = 0; row < Rows; row++)
        {
            var lastAttr = -1;

            for (var col = 0; col < Columns; col++)
            {
                var offset = (row * Columns + col) * 2;
                var ch = Cp437[raw[offset]];
                var attr = raw[offset + 1] & 0x7F;

                if (attr != lastAttr)
                {
                    var fg = AnsiForeground[attr & 0x0F];
                    var bg = AnsiBackground[(attr >> 4) & 0x07];
                    sb.Append("\x1b[").Append(fg).Append(';').Append(bg).Append('m');
                    lastAttr = attr;
                }

                sb.Append(ch);
            }

            sb.AppendLine("\x1b[0m");
        }

        return sb.ToString();
    }
}
