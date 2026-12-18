namespace DoomRE;

/// <summary>Multiplayer HUD chat line broadcast from <paramref name="SenderSlot"/>.</summary>
public readonly record struct NetChatMessage(byte SenderSlot, string Text);
