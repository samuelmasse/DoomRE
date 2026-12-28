namespace DoomRE;

/// <summary>Resolves savegame slot paths under <c>Documents/My Games/DoomRE/Saves/</c> and reads slot headers.</summary>
[App]
public class AppSavePaths(GameUserPaths userPaths)
{
    public const uint SaveMagic = 0x45524D44u;
    public const int SaveVersion = 2;
    public const int SlotCount = 6;

    /// <summary>Returns the directory path used for DoomRE savegame files.</summary>
    public string SaveDirectory => userPaths.SavesDirectory;

    /// <summary>Returns the full path for save slot <paramref name="slotIndex"/> (0..5).</summary>
    public string GetSlotPath(int slotIndex) => Path.Combine(SaveDirectory, $"doomsav{slotIndex}.dsg");

    /// <summary>Reads the display label for save slot <paramref name="slotIndex"/>, or <c>EMPTY SLOT</c>.</summary>
    public string ReadSlotLabel(int slotIndex)
    {
        var path = GetSlotPath(slotIndex);

        if (!File.Exists(path))
            return "EMPTY SLOT";

        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);

        if (fs.Length < 12 || br.ReadUInt32() != SaveMagic || br.ReadInt32() != SaveVersion)
            return "EMPTY SLOT";

        var desc = br.ReadString();
        return string.IsNullOrWhiteSpace(desc) ? $"SLOT {slotIndex + 1}" : desc;
    }

    /// <summary>Peeks the header metadata (episode, map, skill) of a save file before constructing its level scope.</summary>
    public bool TryPeekHeader(string path, out int skill, out int episode, out int map)
    {
        skill = 0;
        episode = 1;
        map = 1;

        if (!File.Exists(path))
            return false;

        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);

        if (fs.Length < 24 || br.ReadUInt32() != SaveMagic || br.ReadInt32() != SaveVersion)
            return false;

        br.ReadString();
        skill = br.ReadInt32();
        episode = br.ReadInt32();
        map = br.ReadInt32();
        return true;
    }
}
