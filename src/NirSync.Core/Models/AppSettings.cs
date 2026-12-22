namespace NirSync.Core.Models;

/// <summary>
/// Persistent application preferences.
/// </summary>
public sealed class AppSettings
{
    public string? LastCaptureDeviceId { get; set; }
    public string? LastDeviceAId { get; set; }
    public string? LastDeviceBId { get; set; }
    public string? LastMicDeviceId { get; set; }
    public double LastDelayAMs { get; set; }
    public double LastDelayBMs { get; set; }
    public float LastVolumeA { get; set; } = 1.0f;
    public float LastVolumeB { get; set; } = 1.0f;
    public int BufferLatencyMs { get; set; } = 60;
    public int ChirpTrials { get; set; } = 4;
    public bool MinimizeToTray { get; set; } = true;
    public bool PlayOpeningAnimation { get; set; } = true;
}

/// <summary>
/// Real-time telemetry emitted by the audio engine for UI meters and diagnostics.
/// </summary>
public readonly record struct AudioTelemetry(
    float PeakA,
    float PeakB,
    float RmsA,
    float RmsB,
    double TotalAddedLatencyMs,
    double BufferFillPercentA,
    double BufferFillPercentB,
    long UnderrunsA,
    long UnderrunsB);

/// <summary>
/// Stages reported by the guided auto-sync wizard.
/// </summary>
public enum CalibrationStage
{
    Idle,
    MeasuringNoise,
    MeasuringDeviceA,
    MeasuringDeviceB,
    Computing,
    Completed,
    Failed,
    Cancelled
}

public sealed record CalibrationProgress(
    CalibrationStage Stage,
    string Message,
    double ProgressFraction,
    double AmbientNoiseDb = -90,
    double LastSnrDb = 0);
