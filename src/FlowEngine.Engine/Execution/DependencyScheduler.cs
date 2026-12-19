using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Workflows;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;

namespace FlowEngine.Engine.Execution;

internal sealed class DependencyScheduler
{
    private sealed class Counter(int count)
    {
        public int Remaining = count;
        public bool Unsuccessful;
        public bool Terminal;
    }
    private readonly Dictionary<string, Counter> _counts;
    private readonly Dictionary<string, WorkflowTask> _tasks;
    private readonly Dictionary<string, System.Collections.Immutable.ImmutableArray<string>> _children;
    private readonly PriorityQueue<string, string> _ready = new(StringComparer.Ordinal);
    private readonly Action<string, T> _transition;
    private int _terminal;
    public bool Complete => _terminal == _tasks.Count;

    public DependencyScheduler(ExecutionPlan plan, Dictionary<string, WorkflowTask> tasks, Action<string, T> transition)
    {
        _tasks = tasks;
        _transition = transition;
        _children = new(plan.Dependents, StringComparer.Ordinal);
        _counts = plan.TopologicalOrder.ToDictionary(id => id, id => new Counter(plan.Dependencies[id].Length), StringComparer.Ordinal);
        if (_counts.Count != tasks.Count || _counts.Values.Sum(c => c.Remaining) != plan.Edges.Length ||
            plan.TerminalTasks.Length != _children.Values.Count(list => list.IsEmpty))
            throw new InvalidOperationException();
        var roots = new HashSet<string>(plan.RootTasks, StringComparer.Ordinal);
        var leaves = new HashSet<string>(plan.TerminalTasks, StringComparer.Ordinal);
        if (roots.Count != plan.RootTasks.Length || leaves.Count != plan.TerminalTasks.Length ||
            _children.Count != tasks.Count || plan.Dependencies.Count != tasks.Count)
            throw new InvalidOperationException();

        // Compare the three plan views once before any handler can run.
        var edges = new HashSet<(string, string)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in plan.TopologicalOrder)
        {
            if (!tasks.ContainsKey(id) || roots.Contains(id) != (_counts[id].Remaining == 0) ||
                leaves.Contains(id) != _children[id].IsEmpty) throw new InvalidOperationException();
            foreach (var parent in plan.Dependencies[id])
                if (!seen.Contains(parent) || !edges.Add((parent, id))) throw new InvalidOperationException();
            seen.Add(id);
        }
        if (!roots.IsSubsetOf(seen) || !leaves.IsSubsetOf(seen)) throw new InvalidOperationException();
        foreach (var edge in plan.Edges)
            if (!edges.Remove((edge.Source, edge.Target))) throw new InvalidOperationException();
        foreach (var (parent, children) in _children)
            foreach (var child in children)
                if (!edges.Add((parent, child))) throw new InvalidOperationException();
        foreach (var edge in plan.Edges)
            if (!edges.Remove((edge.Source, edge.Target))) throw new InvalidOperationException();
        if (edges.Count != 0) throw new InvalidOperationException();
        foreach (var root in plan.RootTasks) Ready(root);
    }
    private void Ready(string id)
    {
        _transition(id, T.Ready);
        _ready.Enqueue(id, id);
    }
    public string Next() => _ready.Dequeue();

    public void Notify(string id, T outcome)
    {
        Queue<(string, T)> events = new();
        events.Enqueue((id, outcome));
        while (events.TryDequeue(out var item))
        {
            var (source, status) = item;
            var current = _counts[source];
            if (current.Terminal) continue;
            if (current.Remaining != 0 || status is not (T.Succeeded or T.Failed or T.Blocked or T.Cancelled))
                throw new InvalidOperationException();
            current.Terminal = true;
            _terminal++;
            foreach (var child in _children[source])
            {
                var counter = _counts[child];
                if (counter.Remaining <= 0) throw new InvalidOperationException();
                counter.Unsuccessful |= status != T.Succeeded;
                if (--counter.Remaining != 0) continue;
                if (!counter.Unsuccessful || _tasks[child].TriggerRule == TriggerRule.AllCompleted) Ready(child);
                else
                {
                    _transition(child, T.Blocked);
                    events.Enqueue((child, T.Blocked));
                }
            }
        }
    }
}
