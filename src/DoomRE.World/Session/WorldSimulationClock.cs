namespace DoomRE;

/// <summary>Simulation playback speed, pause, and synchronous single-tic step bridge owned by <see cref="WorldScope"/>.</summary>
[World]
public class WorldSimulationClock
{
    private float speed = 1f;
    private bool paused;
    private Func<bool>? stepHandler;

    /// <summary>Gets whether the simulation clock is paused via dev tooling.</summary>
    public bool IsPaused => paused;
    /// <summary>Gets the active simulation speed multiplier (1.0 = normal 35 Hz).</summary>
    public float Speed => speed;
    /// <summary>Gets whether an active game state has bound a single-tic step handler.</summary>
    public bool HasStepHandler => stepHandler != null;

    /// <summary>Sets the simulation speed multiplier.</summary>
    public void SetSpeed(float value) => speed = value;

    /// <summary>Sets whether the simulation clock is paused.</summary>
    public void SetPaused(bool value) => paused = value;

    /// <summary>Binds the active state's single-tic execution delegate.</summary>
    public void BindStepHandler(Func<bool> handler) => stepHandler = handler;

    /// <summary>Clears the step delegate if it still matches <paramref name="handler"/>.</summary>
    public void ClearStepHandler(Func<bool> handler)
    {
        if (ReferenceEquals(stepHandler, handler))
            stepHandler = null;
    }

    /// <summary>Advances the bound game state synchronously by one 35 Hz tic, returning whether stepping succeeded.</summary>
    public bool StepImmediate() => stepHandler != null && stepHandler();
}
