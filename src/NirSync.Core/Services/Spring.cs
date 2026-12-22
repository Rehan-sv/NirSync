namespace NirSync.Core.Services;

/// <summary>Spring motion from 0 to 1, starting at rest, described by how long it takes and how much it bounces.</summary>
public static class Spring
{
    /// <param name="seconds">Time since the movement started.</param>
    /// <param name="response">Roughly how long the movement takes, in seconds.</param>
    /// <param name="damping">1 settles without a bounce; lower values overshoot a little.</param>
    public static double Progress(double seconds, double response, double damping = 1)
    {
        if (seconds <= 0) return 0;
        var speed = 2 * Math.PI / response;
        if (damping >= 1) return 1 - (1 + speed * seconds) * Math.Exp(-speed * seconds);

        var swing = speed * Math.Sqrt(1 - damping * damping);
        var decay = damping * speed;
        return 1 - Math.Exp(-decay * seconds) * (Math.Cos(swing * seconds) + decay / swing * Math.Sin(swing * seconds));
    }
}
