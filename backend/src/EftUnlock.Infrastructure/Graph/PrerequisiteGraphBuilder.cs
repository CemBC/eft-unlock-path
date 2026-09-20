namespace EftUnlock.Infrastructure.Graph;

public sealed record PrerequisiteLink(long TaskId, long RequiredTaskId, IReadOnlyList<string> RequiredStatuses);
public sealed record CycleDiagnostic(long TaskId, long RequiredTaskId);
public sealed record PrerequisiteGraph(IReadOnlyDictionary<long, int> Depths, IReadOnlyList<PrerequisiteLink> Edges, IReadOnlyList<CycleDiagnostic> Cycles);

// Pure graph semantics: no persistence, HTTP, metadata interpretation, or visual coordinates.
public static class PrerequisiteGraphBuilder
{
    private enum VisitState { Unvisited, Visiting, Visited }

    public static PrerequisiteGraph Build(long target, IEnumerable<PrerequisiteLink> prerequisites, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var incoming = prerequisites.GroupBy(x => x.TaskId).ToDictionary(x => x.Key, x => x.OrderBy(e => e.RequiredTaskId).ToArray());
        var states = new Dictionary<long, VisitState> { [target] = VisitState.Visiting };
        var stack = new Stack<(long TaskId, int Next)>();
        var finished = new List<long>();
        var retained = new Dictionary<(long, long), PrerequisiteLink>();
        var cycles = new List<CycleDiagnostic>();
        stack.Push((target, 0));
        while (stack.TryPop(out var frame))
        {
            ct.ThrowIfCancellationRequested();
            var edges = incoming.GetValueOrDefault(frame.TaskId) ?? [];
            if (frame.Next == edges.Length)
            {
                states[frame.TaskId] = VisitState.Visited;
                finished.Add(frame.TaskId);
                continue;
            }
            stack.Push((frame.TaskId, frame.Next + 1));
            var edge = edges[frame.Next];
            var state = states.GetValueOrDefault(edge.RequiredTaskId, VisitState.Unvisited);
            if (state == VisitState.Visiting)
            {
                cycles.Add(new(edge.TaskId, edge.RequiredTaskId));
                continue;
            }
            retained.TryAdd((edge.TaskId, edge.RequiredTaskId), edge with { RequiredStatuses = edge.RequiredStatuses.ToArray() });
            if (state == VisitState.Unvisited)
            {
                states[edge.RequiredTaskId] = VisitState.Visiting;
                stack.Push((edge.RequiredTaskId, 0));
            }
        }
        // Reverse DFS finish order puts every dependent before its retained prerequisites.
        var byDependent = retained.Values.ToLookup(x => x.TaskId);
        var depths = finished.ToDictionary(x => x, _ => 0);
        for (var i = finished.Count - 1; i >= 0; i--)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var edge in byDependent[finished[i]])
                depths[edge.RequiredTaskId] = Math.Max(depths[edge.RequiredTaskId], depths[edge.TaskId] + 1);
        }
        return new(depths.OrderByDescending(x => x.Value).ThenBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value),
            retained.Values.OrderBy(x => x.RequiredTaskId).ThenBy(x => x.TaskId).ToArray(), cycles);
    }
}
