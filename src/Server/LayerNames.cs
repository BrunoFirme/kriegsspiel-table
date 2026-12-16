using KTable.Core.Model;

namespace KTable.Server;

sealed class LayerNames(GameState state)
{
    const int ListedAfter = 16;

    readonly Dictionary<string, HashSet<string>> _listed = new(StringComparer.Ordinal);
    int _asked;

    public bool Has(string layer, string id)
    {
        if (++_asked <= ListedAfter) return state.Find(layer, id) != null;
        if (!_listed.TryGetValue(layer, out var names)) _listed[layer] = names = Listed(layer);
        return names.Contains(id);
    }

    HashSet<string> Listed(string layer) =>
        state.Layers.TryGetValue(layer, out var pieces) ? pieces.Select(p => p.Id).ToHashSet(StringComparer.Ordinal) : new();
}
