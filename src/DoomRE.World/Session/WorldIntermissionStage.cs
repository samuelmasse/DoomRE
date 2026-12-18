namespace DoomRE;

/// <summary>Sub-states of DOOM's end-of-level intermission screen (<c>stateenum_t</c> in <c>wi_stuff.c</c>).</summary>
public enum WorldIntermissionStage
{
    StatCount = 0,
    ShowNextLoc = 1,
    NoState = 2,
}
