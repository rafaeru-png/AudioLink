namespace AudioLink.Core.Models;

/// <summary>
/// Identidade observada de uma instância de processo.
/// O PID sozinho não é suficiente: o Windows pode reutilizá-lo depois que o
/// aplicativo é encerrado.
/// </summary>
public sealed record ProcessInstanceIdentity(
    int ProcessId,
    DateTime? StartTimeUtc,
    string? ExecutablePath)
{
    public bool Matches(int processId, DateTime? startTimeUtc, string? executablePath)
    {
        if (ProcessId != processId)
        {
            return false;
        }

        if (!StartTimeUtc.HasValue && string.IsNullOrWhiteSpace(ExecutablePath))
        {
            return false;
        }

        if (StartTimeUtc.HasValue &&
            (!startTimeUtc.HasValue || StartTimeUtc.Value != startTimeUtc.Value))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ExecutablePath) &&
            !string.Equals(ExecutablePath, executablePath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}
