namespace DevKit.Core.Configuration;

/// <summary>
/// Expandiert Compose-Commands zu einer Startreihenfolge (needs-Graph, ADR 0006):
/// Rollen und freie Kombinationen laufen durch dieselbe Maschine.
/// </summary>
public static class ComposePlanner
{
    /// <summary>
    /// Sortierte Liste der benötigten Commands (needs vor dependents, stabil alphabetisch
    /// innerhalb derselben Ebene). Wirft bei unbekanntem Command oder Zyklus.
    /// </summary>
    public static IReadOnlyList<string> Expand(DevKitConfig config, IEnumerable<string> requested)
    {
        var wanted = requested
            .Select(r => r.Trim())
            .Where(r => r.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var name in wanted)
        {
            if (!config.Compose.Commands.ContainsKey(name))
                throw new InvalidDataException(
                    $"Unbekannter Compose-Command '{name}'. Definiert: {string.Join(", ", config.Compose.Commands.Keys.Order())}");
        }

        // needs transitiv einsammeln.
        var closure = new HashSet<string>(wanted, StringComparer.OrdinalIgnoreCase);
        var frontier = new List<string>(wanted);
        while (frontier.Count > 0)
        {
            var next = new List<string>();
            foreach (var name in frontier)
            {
                foreach (var need in config.Compose.Commands[name].Needs)
                {
                    if (!config.Compose.Commands.ContainsKey(need))
                        throw new InvalidDataException(
                            $"{name}.needs verweist auf unbekannten Command '{need}'.");
                    if (closure.Add(need))
                        next.Add(need);
                }
            }

            frontier = next;
        }

        // Kahan-Tweedon Variante: wiederholtes Scannen bis Fixpunkt, Zyklen bleiben übrig.
        var order = new List<string>(closure.Count);
        var remaining = new HashSet<string>(closure, StringComparer.OrdinalIgnoreCase);

        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(n => config.Compose.Commands[n].Needs.All(x => !remaining.Contains(x) || string.Equals(x, n, StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ready.Count == 0)
            {
                throw new InvalidDataException(
                    $"needs-Zyklus unter: {string.Join(", ", remaining.Order())}.");
            }

            order.AddRange(ready);
            foreach (var r in ready)
                remaining.Remove(r);
        }

        return order;
    }

    /// <summary>Zyklus-Check für die Validierung; liefert die betroffenen Command-Namen.</summary>
    public static bool TryFindCycle(DevKitConfig config, out IReadOnlyList<string> cycle)
    {
        cycle = [];
        foreach (var name in config.Compose.Commands.Keys)
        {
            var path = new List<string>();
            if (Walk(config, name, path))
            {
                var start = path.FindIndex(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
                cycle = path.Skip(Math.Max(0, start)).ToList();
                return true;
            }
        }

        return false;
    }

    private static bool Walk(DevKitConfig config, string node, List<string> path)
    {
        if (!config.Compose.Commands.TryGetValue(node, out var command))
            return false;
        if (path.Contains(node, StringComparer.OrdinalIgnoreCase))
            return true;

        path.Add(node);
        foreach (var need in command.Needs)
        {
            if (Walk(config, need, path))
                return true;
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }
}
