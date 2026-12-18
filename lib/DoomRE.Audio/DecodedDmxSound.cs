namespace DoomRE;

/// <summary>Decoded DMX sound effect stored as a self-contained mono 16-bit RIFF/WAVE buffer.</summary>
public readonly record struct DecodedDmxSound(byte[] WavBytes, int SampleRate, int FrameCount);
