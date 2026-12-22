using System.IO;
using NAudio.Wave;

namespace cn.felix.wowBot.Client.Services.Audio;

public sealed class AssistantRecorder : IDisposable
{
    private readonly WaveInEvent capture = new() { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
    private readonly MemoryStream pcm = new();
    private readonly object gate = new();
    private readonly TaskCompletionSource<byte[]> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool stopping, cancelled;
    public Task<byte[]> Completion => completion.Task;

    public AssistantRecorder()
    {
        capture.DataAvailable += (_, e) =>
        {
            lock (gate)
            {
                if (stopping || cancelled) return;
                var count = Math.Min(e.BytesRecorded, 32000 * 60 - (int)pcm.Length);
                pcm.Write(e.Buffer, 0, count);
                if (pcm.Length >= 32000 * 60) { stopping = true; capture.StopRecording(); }
            }
        };
        capture.RecordingStopped += (_, e) =>
        {
            lock (gate)
            {
                if (cancelled) { completion.TrySetCanceled(); return; }
                if (e.Exception is not null) { completion.TrySetException(e.Exception); return; }
                using var wav = new MemoryStream();
                using var writer = new BinaryWriter(wav);
                writer.Write("RIFF"u8); writer.Write((int)pcm.Length + 36); writer.Write("WAVEfmt "u8);
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
                writer.Write("data"u8); writer.Write((int)pcm.Length); writer.Write(pcm.ToArray());
                completion.TrySetResult(wav.ToArray());
            }
        };
    }
    public void Start() => capture.StartRecording();
    public void Finish()
    {
        lock (gate) { if (stopping || cancelled) return; stopping = true; }
        capture.StopRecording();
    }
    public void Dispose()
    {
        lock (gate) { if (cancelled) return; cancelled = true; completion.TrySetCanceled(); }
        capture.Dispose();
        pcm.Dispose();
    }
}
