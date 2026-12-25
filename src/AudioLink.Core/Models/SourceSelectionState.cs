namespace AudioLink.Core.Models;

/// <summary>
/// Seleção por identidade estável, separada do snapshot atual do catálogo.
/// Assim, um refresh não desmarca uma fonte apenas porque ela ficou
/// temporariamente indisponível; a UI pode apresentá-la como desconectada e
/// pedir confirmação antes de iniciar uma nova captura.
/// </summary>
public sealed class SourceSelectionState
{
    private readonly HashSet<string> _selectedIds = new(StringComparer.Ordinal);

    public IReadOnlySet<string> SelectedIds => _selectedIds;

    public bool IsSelected(string sourceId) => _selectedIds.Contains(sourceId);

    public void SetSelected(string sourceId, bool selected)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);

        if (selected)
        {
            _selectedIds.Add(sourceId);
        }
        else
        {
            _selectedIds.Remove(sourceId);
        }
    }

    public IReadOnlyList<SourceDescriptor> GetSelected(IEnumerable<SourceDescriptor> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return snapshot
            .Where(source => _selectedIds.Contains(source.Id))
            .ToArray();
    }
}
