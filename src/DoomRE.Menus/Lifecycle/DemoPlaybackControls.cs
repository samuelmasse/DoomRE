namespace DoomRE;

/// <summary>Shared keyboard shortcuts for adjusting demo playback speed or stopping playback early.</summary>
public static class DemoPlaybackControls
{
    public static readonly float[] SpeedSteps = [1f, 2f, 4f, 8f, 16f, 32f, 64f];

    /// <summary>Handles <c>Backspace</c> (abort) and <c>[</c>/<c>]</c> (speed) during active demo playback.</summary>
    public static bool HandleKeys(
        RootKeyboard keyboard,
        WorldSimulationClock simClock,
        AppWorldLifecycle lifecycle,
        out float? newSpeed)
    {
        newSpeed = null;

        if (keyboard.IsKeyPressed(Keys.Backspace))
        {
            lifecycle.AbortDemoPlayback();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.LeftBracket))
        {
            newSpeed = StepSpeed(simClock.Speed, -1);
            simClock.SetSpeed(newSpeed.Value);
        }
        else if (keyboard.IsKeyPressed(Keys.RightBracket))
        {
            newSpeed = StepSpeed(simClock.Speed, 1);
            simClock.SetSpeed(newSpeed.Value);
        }

        return false;
    }

    /// <summary>Steps <paramref name="current"/> to the next discrete playback speed multiplier.</summary>
    public static float StepSpeed(float current, int direction)
    {
        var idx = 0;

        for (var i = 0; i < SpeedSteps.Length; i++)
        {
            if (MathF.Abs(SpeedSteps[i] - current) <= MathF.Abs(SpeedSteps[idx] - current))
                idx = i;
        }

        return SpeedSteps[Math.Clamp(idx + direction, 0, SpeedSteps.Length - 1)];
    }
}
