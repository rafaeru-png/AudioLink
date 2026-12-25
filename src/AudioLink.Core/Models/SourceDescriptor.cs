namespace AudioLink.Core.Models;

/// <summary>
/// Identidade de uma fonte que pode aparecer no seletor.
/// A presença de uma fonte não implica que ela esteja produzindo áudio neste momento.
/// </summary>
public sealed record SourceDescriptor(
    string Id,
    string DisplayName,
    SourceKind Kind,
    IReadOnlyList<int> ProcessIds,
    bool HasVisibleWindow,
    bool? HasActiveAudioSession,
    string? DeviceId = null,
    IReadOnlyList<ProcessInstanceIdentity>? ProcessInstances = null)
{
    /// <summary>
    /// Valida a instância atual antes de qualquer tentativa futura de reconexão.
    /// Sem uma identidade observada, a fonte não deve ser reconectada
    /// automaticamente.
    /// </summary>
    public bool MatchesProcess(int processId, DateTime? startTimeUtc, string? executablePath) =>
        ProcessInstances?.Any(instance => instance.Matches(processId, startTimeUtc, executablePath)) == true;
}
