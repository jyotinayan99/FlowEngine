# Workflow planning

DagWorkflowPlanner indexes every task, including isolated nodes. It checks parameter and task references, then combines explicit prerequisites and producer bindings into a directed graph. Each producer-consumer pair contributes one edge to the incoming count. The edge retains both origins when applicable. Repeated explicit dependencies are invalid.

Kahn’s algorithm selects the ordinally smallest ready identifier at each step. Each successor tracks the maximum predecessor depth plus one. A residual graph triggers iterative depth-first traversal to report a concrete cycle.

ExecutionPlan records the revision, topological order, edges, dependency and dependent maps, roots, terminal tasks and stages. Flattening stages can produce a different order. Stages visualize depth. The [scheduler](execution-engine.md) can dispatch an eligible successor before unrelated tasks at an earlier depth finish.

Graph storage takes O(V + E) space. Priority queue traversal takes O(E + V log V) time, excluding binding inspection, sorting and immutable result construction. See [ADR 0003](../decisions/0003-effective-graph.md).
