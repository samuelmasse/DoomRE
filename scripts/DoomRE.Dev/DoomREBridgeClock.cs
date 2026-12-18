namespace DoomRE;

/// <summary>Dev-only AlvorBridge clock controller driving <see cref="WorldSimulationClock"/> and 35 Hz single-tic stepping.</summary>
public class DoomREBridgeClock(DoomREBridgeLookup lookup) : IBridgeClockControl
{
    private float savedSpeed = 1f;

    /// <inheritdoc />
    public BridgeClockState ReadState()
    {
        var world = lookup.FindActiveScope<WorldScope>();

        if (world == null)
            return BridgeClockState.Unavailable;

        var session = lookup.FindService<WorldSession>(world);
        var simClock = lookup.FindService<WorldSimulationClock>(world);

        if (session == null || simClock == null)
            return BridgeClockState.Unavailable;

        var paused = simClock.IsPaused || simClock.Speed <= 0.0001f || session.State.IsPaused;
        var scale = simClock.Speed <= 0.0001f ? savedSpeed : simClock.Speed;
        var tics = session.State.Totals.GameTic;
        var seconds = Math.Round(tics / (double)WorldSession.TicRate, 3);
        return new(true, paused, scale, tics, seconds);
    }

    /// <inheritdoc />
    public BridgeClockState Apply(BridgeClockCommand command)
    {
        var world = lookup.FindActiveScope<WorldScope>();

        if (world == null)
            return BridgeClockState.Unavailable;

        var session = lookup.FindService<WorldSession>(world);
        var simClock = lookup.FindService<WorldSimulationClock>(world);

        if (session == null || simClock == null)
            return BridgeClockState.Unavailable;

        if (command.TimeScale is > 0f)
        {
            savedSpeed = Math.Clamp(command.TimeScale.Value, 0.05f, 10f);
            simClock.SetSpeed(savedSpeed);
        }

        if (command.Paused.HasValue)
        {
            if (command.Paused.Value)
            {
                if (simClock.Speed > 0.0001f)
                    savedSpeed = simClock.Speed;

                simClock.SetPaused(true);
            }
            else
            {
                simClock.SetPaused(false);
                simClock.SetSpeed(savedSpeed > 0.0001f ? savedSpeed : 1f);
                session.State.IsPaused = false;
            }
        }

        if (command.StepTicks is > 0)
        {
            for (var i = 0; i < command.StepTicks.Value; i++)
            {
                if (!simClock.StepImmediate())
                    break;
            }
        }

        return ReadState();
    }
}
