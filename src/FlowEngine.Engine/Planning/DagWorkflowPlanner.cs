using System.Collections.Immutable;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Engine.Planning;

public sealed class DagWorkflowPlanner(WorkflowLimits limits) : IWorkflowPlanner
{
    public DagWorkflowPlanner() : this(new WorkflowLimits()) { }

    private sealed class Node(string id)
    {
        public string Id { get; } = id;
        public Dictionary<string, DependencyOrigin> Incoming { get; } = new(StringComparer.Ordinal);
        public List<Node> Outgoing { get; } = [];
        public int Remaining { get; set; }
        public int Stage { get; set; }
    }

    public Result<ExecutionPlan> Plan(WorkflowDefinition workflow, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        cancellationToken.ThrowIfCancellationRequested();
        var errors = new ValidationErrors(limits.MaxValidationErrors);
        if (workflow.Tasks.Length > limits.MaxTasks)
            errors.Add(WorkflowLimitExceeded, "Too many tasks.", "/tasks");
        if (workflow.Parameters.Count > limits.MaxParameters)
            errors.Add(WorkflowLimitExceeded, "Too many parameters.", "/parameters");
        if (errors.Any) return errors.Failure<ExecutionPlan>();

        var nodes = workflow.Tasks.ToDictionary(t => t.Id, t => new Node(t.Id), StringComparer.Ordinal);
        var edgeCount = 0;
        for (int i = 0; i < workflow.Tasks.Length && !errors.Overflow; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var task = workflow.Tasks[i];
            var target = nodes[task.Id];
            if (task.Inputs.Count > limits.MaxInputsPerTask)
            {
                errors.Add(WorkflowLimitExceeded, "Too many inputs.", $"/tasks/{i}/inputs");
                continue;
            }

            for (int j = 0; j < task.DependsOn.Length && !errors.Overflow; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = task.DependsOn[j];
                if (!nodes.TryGetValue(id, out var source))
                    errors.Add(DependencyNotFound, "Unknown prerequisite.", $"/tasks/{i}/dependsOn/{j}");
                else if (!Connect(source, target, DependencyOrigin.Explicit))
                    return errors.Failure<ExecutionPlan>();
            }

            foreach (var (key, binding) in task.Inputs.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (errors.Overflow) break;
                if (binding is ParameterBinding parameter && !workflow.Parameters.ContainsKey(parameter.Name))
                    errors.Add(BindingParameterNotFound, "Unknown parameter.", $"/tasks/{i}/inputs/{EscapeJsonPointerSegment(key)}/name");
                if (binding is TaskOutputBinding output)
                {
                    if (!nodes.TryGetValue(output.TaskId, out var source))
                        errors.Add(BindingTaskNotFound, "Unknown producer.", $"/tasks/{i}/inputs/{EscapeJsonPointerSegment(key)}/taskId");
                    else if (!Connect(source, target, DependencyOrigin.DataBinding))
                        return errors.Failure<ExecutionPlan>();
                }
            }
        }

        return errors.Any ? errors.Failure<ExecutionPlan>() : Traverse(workflow, nodes.Values, cancellationToken);

        bool Connect(Node source, Node target, DependencyOrigin origin)
        {
            if (target.Incoming.TryGetValue(source.Id, out var existing))
                target.Incoming[source.Id] = existing | origin;
            else
            {
                if (edgeCount >= limits.MaxEdges)
                {
                    errors.Add(WorkflowLimitExceeded, "Too many effective edges.", "/tasks");
                    return false;
                }
                target.Incoming.Add(source.Id, origin);
                source.Outgoing.Add(target);
                target.Remaining++;
                edgeCount++;
            }
            return true;
        }
    }

    private static Result<ExecutionPlan> Traverse(WorkflowDefinition workflow, IEnumerable<Node> graph, CancellationToken token)
    {
        var nodes = graph.OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        var ready = new PriorityQueue<Node, string>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            node.Outgoing.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            if (node.Remaining == 0) ready.Enqueue(node, node.Id);
        }

        var order = ImmutableArray.CreateBuilder<string>(nodes.Length);
        while (ready.TryDequeue(out var node, out _))
        {
            token.ThrowIfCancellationRequested();
            order.Add(node.Id);
            foreach (var next in node.Outgoing)
            {
                next.Stage = Math.Max(next.Stage, node.Stage + 1);
                if (--next.Remaining == 0) ready.Enqueue(next, next.Id);
            }
        }

        if (order.Count != nodes.Length)
        {
            var cycle = FindCycle(nodes, token);
            return Result<ExecutionPlan>.Failure(new ValidationError(GraphCycleDetected, $"Dependency cycle detected: {cycle}.", "/tasks"));
        }

        var edges = ImmutableArray.CreateBuilder<DependencyEdge>();
        var dependencies = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(StringComparer.Ordinal);
        var dependents = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            dependencies.Add(node.Id, [.. node.Incoming.Keys.Order(StringComparer.Ordinal)]);
            dependents.Add(node.Id, [.. node.Outgoing.Select(n => n.Id)]);
            foreach (var child in node.Outgoing)
                edges.Add(new(node.Id, child.Id, child.Incoming[node.Id]));
        }

        return Result<ExecutionPlan>.Success(new(workflow.Id, workflow.Version,
            [.. nodes.Where(n => n.Incoming.Count == 0).Select(n => n.Id)],
            [.. nodes.Where(n => n.Outgoing.Count == 0).Select(n => n.Id)],
            order.MoveToImmutable(),
            [.. nodes.GroupBy(n => n.Stage).OrderBy(g => g.Key).Select(g => g.Select(n => n.Id).ToImmutableArray())],
            edges.ToImmutable(), dependencies.ToImmutable(), dependents.ToImmutable()));
    }

    private static string FindCycle(Node[] nodes, CancellationToken token)
    {
        var visited = new HashSet<Node>();
        var active = new Dictionary<Node, int>();
        var stack = new List<(Node Node, int Child)>();
        foreach (var root in nodes)
        {
            if (root.Remaining == 0 || !visited.Add(root)) continue;
            active.Add(root, 0);
            stack.Add((root, 0));
            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var (node, index) = stack[^1];
                if (index == node.Outgoing.Count)
                {
                    active.Remove(node);
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }
                stack[^1] = (node, index + 1);
                var next = node.Outgoing[index];
                if (active.TryGetValue(next, out int start))
                    return string.Join(" -> ", stack.Skip(start).Select(f => f.Node.Id).Append(next.Id));
                if (next.Remaining > 0 && visited.Add(next))
                {
                    active.Add(next, stack.Count);
                    stack.Add((next, 0));
                }
            }
        }
        throw new InvalidOperationException("Expected a cycle in the residual graph.");
    }
}
