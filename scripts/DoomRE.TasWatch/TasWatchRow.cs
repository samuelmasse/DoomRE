namespace DoomRE;

/// <summary>Prepared view-model row for one TAS item shown in <see cref="TasWatchMenu"/>.</summary>
public record TasWatchRow(int Index, TasEntry Entry, bool IsCached, bool HasIwad);
