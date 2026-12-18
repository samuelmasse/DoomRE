namespace DoomRE;

/// <summary>Catalog of all sprite definitions and decoded sprite patches from S_START..S_END.</summary>
public class WadSpriteCatalog
{
    public const int MaxSpriteFrames = 29;

    private readonly WadPatch[] patches;
    private readonly Dictionary<string, WadSpriteDef> defsByPrefix;

    /// <summary>Gets the number of decoded sprite patches.</summary>
    public int PatchCount => patches.Length;
    /// <summary>Gets the number of distinct 4-character sprite prefixes.</summary>
    public int SpriteCount => defsByPrefix.Count;

    private WadSpriteCatalog(WadPatch[] patches, Dictionary<string, WadSpriteDef> defsByPrefix)
    {
        this.patches = patches;
        this.defsByPrefix = defsByPrefix;
    }

    /// <summary>Loads and indexes all sprites between S_START/SS_START and S_END/SS_END.</summary>
    public static WadSpriteCatalog Load(WadArchive archive)
    {
        var spriteLumps = archive.CollectNamespace("S_START", "SS_START", "S_END", "SS_END");
        var decoded = new WadPatch[spriteLumps.Count];
        var builders = new Dictionary<string, WadSpriteFrame?[]>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < spriteLumps.Count; i++)
        {
            var lumpIdx = spriteLumps[i];
            var name = archive.GetEntry(lumpIdx).Name;
            decoded[i] = WadPatch.Parse(archive.GetBytes(lumpIdx));

            if (name.Length < 6)
                continue;

            var prefix = name[..4];

            if (!builders.TryGetValue(prefix, out var frames))
            {
                frames = new WadSpriteFrame?[MaxSpriteFrames];
                builders[prefix] = frames;
            }

            InstallPair(frames, name[4], name[5], i, false);

            if (name.Length >= 8)
                InstallPair(frames, name[6], name[7], i, true);
        }

        return new(decoded, BuildSpriteDefs(builders));
    }

    private static Dictionary<string, WadSpriteDef> BuildSpriteDefs(Dictionary<string, WadSpriteFrame?[]> builders)
    {
        var defs = new Dictionary<string, WadSpriteDef>(builders.Count, StringComparer.OrdinalIgnoreCase);

        foreach (var (prefix, frames) in builders)
        {
            var maxFrame = -1;

            for (var f = 0; f < frames.Length; f++)
            {
                if (frames[f] != null)
                    maxFrame = f;
            }

            var trimmed = new WadSpriteFrame[maxFrame + 1];

            for (var f = 0; f <= maxFrame; f++)
                trimmed[f] = frames[f] ?? new();

            defs[prefix] = new(prefix, trimmed);
        }

        return defs;
    }

    /// <summary>Gets decoded sprite patch <paramref name="patchIndex"/>.</summary>
    public WadPatch GetPatch(int patchIndex) => patches[patchIndex];

    /// <summary>Looks up the sprite definition for 4-character <paramref name="prefix"/>.</summary>
    public WadSpriteDef? FindSprite(string prefix) =>
        defsByPrefix.TryGetValue(prefix, out var def) ? def : null;

    private static void InstallPair(WadSpriteFrame?[] frames, char frameChar, char rotChar, int patchIdx, bool flip)
    {
        var frameIdx = frameChar - 'A';
        var rotation = rotChar - '0';

        if (frameIdx < 0 || frameIdx >= MaxSpriteFrames || rotation < 0 || rotation > 8)
            return;

        frames[frameIdx] ??= new();
        frames[frameIdx]!.Install(rotation, patchIdx, flip);
    }
}
