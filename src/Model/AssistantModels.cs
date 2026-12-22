namespace cn.felix.wowBot.Model.Assistant;

public sealed record AssistantAudio(byte[] Data, string MediaType = "audio/wav");
public sealed record AssistantMessage(string Role, string Text, AssistantAudio? Audio = null);
public sealed record AssistantRequest(IReadOnlyList<AssistantMessage> Messages);
public sealed record AssistantCapabilities(int ProtocolVersion, bool ChatAvailable, string Status, bool AudioInputAvailable = false);
public sealed record AssistantChart(string Title, string Unit, IReadOnlyList<string> Labels, IReadOnlyList<double> Values);
public sealed record AssistantResponse(string Text, IReadOnlyList<AssistantChart> Charts, IReadOnlyList<string> Sources);
