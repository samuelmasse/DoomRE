namespace DoomRE;

/// <summary>Dense indexed bag of all active map object (<c>mobj_t</c>) Ents.</summary>
[Level]
public class LevelMobjBag : EntIdxBag<LevelComponents.IsMobj>;
