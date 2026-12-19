# ADR 0003 — Effective dependencies and scheduling

Accepted for the planning API.

An explicit dependency can express ordering without data transfer. A task-output binding implies ordering even if dependsOn omits the producer. One directed edge per pair preserves both origins without inflating in-degree. Repeated explicit entries are invalid.

Ordinal priority queue ordering and sorted adjacency add work but make plans and cycle diagnostics reproducible. A plan contains graph information only. A future execution must pair it with the exact immutable revision used to plan it.

Stages show longest prerequisite depth. A future event-driven scheduler should release each task as soon as its own prerequisites permit, allowing independent branches to continue after a failure. The default allSucceeded rule requires successful prerequisites. allCompleted permits any terminal outcome. Both require available inputs. Trigger satisfaction cannot supply a missing output. Runtime failure policy and execution state remain deferred.
