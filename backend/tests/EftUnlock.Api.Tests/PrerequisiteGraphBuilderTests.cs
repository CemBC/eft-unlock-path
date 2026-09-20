using System.Text.Json;
using EftUnlock.Infrastructure.Graph;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class PrerequisiteGraphBuilderTests
{
    private static PrerequisiteLink Edge(long dependent, long prerequisite, params string[] statuses) => new(dependent, prerequisite, statuses.Length == 0 ? ["complete"] : statuses);

    [Fact]
    public void RootWithoutPrerequisitesContainsOnlyTarget()
    {
        var graph = PrerequisiteGraphBuilder.Build(4, [Edge(2, 1)]);
        Assert.Equal(0, Assert.Single(graph.Depths).Value);
        Assert.Equal(4, Assert.Single(graph.Depths).Key);
        Assert.Empty(graph.Edges); Assert.Empty(graph.Cycles);
    }

    [Fact]
    public void LinearChainPreservesStatusesAndDepths()
    {
        var graph = PrerequisiteGraphBuilder.Build(3, [Edge(3, 2, "complete", "active"), Edge(2, 1, "failed")]);
        Assert.Equal(new[] { 2, 1, 0 }, new long[] { 1, 2, 3 }.Select(x => graph.Depths[x]));
        Assert.Equal(new[] { "failed" }, graph.Edges[0].RequiredStatuses);
        Assert.Equal(new[] { "complete", "active" }, graph.Edges[1].RequiredStatuses);
    }

    [Fact]
    public void DiamondDeduplicatesSharedAncestorWithoutCallingItACycle()
    {
        var graph = PrerequisiteGraphBuilder.Build(4, [Edge(4, 2), Edge(4, 3), Edge(2, 1), Edge(3, 1)]);
        Assert.Equal(new long[] { 1, 2, 3, 4 }, graph.Depths.Keys);
        Assert.Equal(4, graph.Edges.Count);
        Assert.Equal(2, graph.Depths[1]); Assert.Empty(graph.Cycles);
        Assert.Equal(new[] { (1L, 2L), (1L, 3L), (2L, 4L), (3L, 4L) }, graph.Edges.Select(x => (x.RequiredTaskId, x.TaskId)));
    }

    [Fact]
    public void LongestDepthPropagatesToAncestorsAlreadyVisitedOnAShorterPath()
    {
        var graph = PrerequisiteGraphBuilder.Build(5, [Edge(5, 2), Edge(5, 4), Edge(4, 3), Edge(3, 2), Edge(2, 1)]);
        Assert.Equal(3, graph.Depths[2]); Assert.Equal(4, graph.Depths[1]);
        var specified = PrerequisiteGraphBuilder.Build(4, [Edge(4, 1), Edge(4, 2), Edge(2, 1)]);
        Assert.Equal(2, specified.Depths[1]);
    }

    [Fact]
    public void CycleBackEdgeIsDiagnosedAndSkippedWhileOtherBranchesSurvive()
    {
        var graph = PrerequisiteGraphBuilder.Build(3, [Edge(3, 2), Edge(2, 1), Edge(1, 3), Edge(3, 4)]);
        Assert.Equal(new CycleDiagnostic(1, 3), Assert.Single(graph.Cycles));
        Assert.DoesNotContain(graph.Edges, x => x.TaskId == 1 && x.RequiredTaskId == 3);
        Assert.Equal(3, graph.Edges.Count); Assert.Equal(4, graph.Depths.Count);
        Assert.All(graph.Edges, x => Assert.True(graph.Depths[x.RequiredTaskId] > graph.Depths[x.TaskId]));
    }

    [Fact]
    public void SelfCycleTerminatesWithTargetRetained()
    {
        var graph = PrerequisiteGraphBuilder.Build(1, [Edge(1, 1)]);
        Assert.Single(graph.Cycles); Assert.Empty(graph.Edges); Assert.Equal(0, graph.Depths[1]);
    }

    [Fact]
    public void ShuffledInputProducesIdenticalNodesEdgesDepthsAndCycleSelection()
    {
        PrerequisiteLink[] edges = [Edge(4, 3), Edge(4, 2), Edge(3, 1), Edge(2, 1), Edge(1, 4)];
        var expected = JsonSerializer.Serialize(PrerequisiteGraphBuilder.Build(4, edges));
        for (var i = 0; i < edges.Length; i++)
            Assert.Equal(expected, JsonSerializer.Serialize(PrerequisiteGraphBuilder.Build(4, edges.Skip(i).Concat(edges.Take(i)).Reverse())));
    }

    [Fact]
    public void DeepMalformedChainUsesExplicitStackAndTerminates()
    {
        const int length = 20000;
        var edges = Enumerable.Range(2, length - 1).Select(x => Edge(x, x - 1)).Append(Edge(1, length));
        var graph = PrerequisiteGraphBuilder.Build(length, edges);
        Assert.Equal(length, graph.Depths.Count); Assert.Equal(length - 1, graph.Depths[1]); Assert.Single(graph.Cycles);
    }

    [Fact]
    public void CancellationIsObserved()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => PrerequisiteGraphBuilder.Build(1, [], cancellation.Token));
    }
}
