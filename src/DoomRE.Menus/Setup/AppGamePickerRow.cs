namespace DoomRE;

/// <summary>Prepared game entry row displayed in <see cref="AppGamePickerMenu"/>.</summary>
public record AppGamePickerRow(AppDiscoveredWad Wad, string Title, int GroupIndex);
