namespace DoomRE;

/// <summary>DOOM's 256-entry deterministic PRNG table with simulation (<c>P_Random</c>) and local (<c>M_Random</c>) streams.</summary>
[World]
public class WorldRandom
{
    private static readonly byte[] Table =
    [
        0,   8, 109, 220, 222, 241, 149, 107,  75, 248, 254, 140,  16,  66,
        74,  21, 211,  47,  80, 242, 154,  27, 205, 128, 161,  89,  77,  36,
        95, 110,  85,  48, 212, 140, 211, 249,  22,  79, 200,  50,  28, 188,
        52, 140, 202, 120,  68, 145,  62,  70, 184, 190,  91, 197, 152, 224,
        149, 104,  25, 178, 252, 182, 202, 182, 141, 197,   4,  81, 181, 242,
        145,  42,  39, 227, 156, 198, 225, 193, 219,  93, 122, 175, 249,   0,
        175, 143,  70, 239,  46, 246, 163,  53, 163, 109, 168, 135,   2, 235,
        25,  92,  20, 145, 138,  77,  69, 166,  78, 176, 173, 212, 166, 113,
        94, 161,  41,  50, 239,  49, 111, 164,  70,  60,   2,  37, 171,  75,
        136, 156,  11,  56,  42, 146, 138, 229,  73, 146,  77,  61,  98, 196,
        135, 106,  63, 197, 195,  86,  96, 203, 113, 101, 170, 247, 181, 113,
        80, 250, 108,   7, 255, 237, 129, 226,  79, 107, 112, 166, 103, 241,
        24, 223, 239, 120, 198,  58,  60,  82, 128,   3, 184,  66, 143, 224,
        145, 224,  81, 206, 163,  45,  63,  90, 168, 114,  59,  33, 159,  95,
        28, 139, 123,  98, 125, 196,  15,  70, 194, 253,  54,  14, 109, 226,
        71,  17, 161,  93, 186,  87, 244, 138,  20,  52, 123, 251,  26,  36,
        17,  46,  52, 231, 232,  76,  31, 221,  84,  37, 216, 165, 212, 106,
        197, 242,  98,  43,  39, 175, 254, 145, 190,  84, 118, 222, 187, 136,
        120, 163, 236, 249,
    ];

    private int pIndex;
    private int mIndex;

    /// <summary>Gets the current simulation PRNG index for savegames and diagnostics.</summary>
    public int SimulationIndex => pIndex;
    /// <summary>Gets the current local/UI PRNG index.</summary>
    public int LocalIndex => mIndex;

    /// <summary>Returns the next deterministic gameplay random byte (<c>P_Random</c>).</summary>
    public int PRandom()
    {
        pIndex = (pIndex + 1) & 0xFF;
        return Table[pIndex];
    }

    /// <summary>Returns the next non-simulation random byte (<c>M_Random</c>) for audio pitch and wipes.</summary>
    public int MRandom()
    {
        mIndex = (mIndex + 1) & 0xFF;
        return Table[mIndex];
    }

    /// <summary>Computes <c>P_Random() - P_Random()</c> with explicit left-to-right evaluation matching GCC x86 DOOM.</summary>
    public int PSubRandom()
    {
        var a = PRandom();
        var b = PRandom();
        return a - b;
    }

    /// <summary>Resets both PRNG indices to zero (called at new game / demo start).</summary>
    public void Clear()
    {
        pIndex = 0;
        mIndex = 0;
    }

    /// <summary>Restores saved PRNG indices cleanly on game load.</summary>
    public void Restore(int simulationIndex, int localIndex)
    {
        pIndex = simulationIndex & 0xFF;
        mIndex = localIndex & 0xFF;
    }
}
