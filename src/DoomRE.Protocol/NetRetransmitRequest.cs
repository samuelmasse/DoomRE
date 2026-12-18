namespace DoomRE;

/// <summary>Request to re-send missed tic commands starting at <paramref name="FromTic"/>.</summary>
public readonly record struct NetRetransmitRequest(byte RequesterSlot, int FromTic);
