using System.Buffers.Binary;
using cn.felix.wowBot.Model.Assistant;

namespace cn.felix.wowBot.Service.Assistant;

public sealed class AssistantAudioOptions
{
    public bool Enabled { get; init; }
    public string Protocol { get; init; } = "OpenAIChatCompletions";
    public const int MaxBytes = 32000 * 60 + 44;
    public const int MaxHistoryBytes = MaxBytes * 3;

    public bool IsValid(AssistantAudio audio)
    {
        // Accept only the bounded PCM WAV format produced by our recorder.
        var b = audio.Data;
        if (b is null || b.Length < 3244 || b.Length > MaxBytes || audio.MediaType != "audio/wav") return false;
        return b.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && b.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8)
            && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)) == b.Length - 8
            && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(16)) == 16
            && BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(20)) == 1
            && BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(22)) == 1
            && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(24)) == 16000
            && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(28)) == 32000
            && BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(32)) == 2
            && BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(34)) == 16
            && b.AsSpan(36, 4).SequenceEqual("data"u8)
            && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(40)) == b.Length - 44
            && (b.Length - 44) % 2 == 0;
    }
}
