namespace DoomRE;

/// <summary>Mutable cursor and inline-edit state shared by classic menu navigation and rendering.</summary>
public struct ClassicMenuState
{
    public bool Open;
    public ClassicMenuKind Page;
    public int Cursor;
    public int SkullTics;
    public ClassicMenuInputMode InputMode;
    public ClassicMenuSelection Selection;
}
