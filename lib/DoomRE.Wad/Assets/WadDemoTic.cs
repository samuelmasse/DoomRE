namespace DoomRE;

/// <summary>Single quantized player command stored in a DOOM <c>.lmp</c> demo stream.</summary>
public readonly record struct WadDemoTic(sbyte ForwardMove, sbyte SideMove, sbyte AngleTurnHigh, byte Buttons);
