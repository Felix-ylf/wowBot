namespace cn.felix.wowBot.Client.Services.Audio;

public interface IAudioBiteDetector : IDisposable
{
    string SamplePath { get; }
    bool IsRunning { get; }
    bool HasFingerprint { get; }
    double LevelDb { get; }
    double Similarity { get; }
    double FrameDb { get; }
    double FloorDb { get; }
    double PeakSimilarity { get; }
    long PeakAtMs { get; }
    double MatchThreshold { get; set; }
    bool EnsureStarted(out string? error);
    void Stop();
    bool LoadSample();
    bool InitializeSample(out string message);
    bool SaveRecentAsSample(double seconds, out string message);
    void Arm();
    bool WaitBite(int timeoutMs, CancellationToken token);
}
