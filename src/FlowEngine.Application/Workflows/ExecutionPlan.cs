using System.Collections.Immutable;

namespace FlowEngine.Application.Workflows;

[Flags]
public enum DependencyOrigin { Explicit = 1, DataBinding = 2, Both = Explicit | DataBinding }

public sealed record DependencyEdge(string Source, string Target, DependencyOrigin Origins);

public sealed record ExecutionPlan(
    string WorkflowId, int WorkflowVersion,
    ImmutableArray<string> RootTasks,
    ImmutableArray<string> TerminalTasks,
    ImmutableArray<string> TopologicalOrder,
    ImmutableArray<ImmutableArray<string>> Stages,
    ImmutableArray<DependencyEdge> Edges,
    ImmutableDictionary<string, ImmutableArray<string>> Dependencies,
    ImmutableDictionary<string, ImmutableArray<string>> Dependents);
