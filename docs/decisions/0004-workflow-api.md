# ADR 0004 — Stateless planning and strict JSON

Accepted for Phase 1.

Keep HTTP route version, document schemaVersion and user workflow version independent so contract changes need no revision renumbering. V1 accepts schema version 1. A flat binding DTO tracks presence to reject irrelevant fields even when null. Explicit discriminator mapping prevents CLR type activation. Case sensitivity and duplicate rejection make typos visible at the cost of rejecting permissive clients.

Validation and planning both run the complete graph analysis. Validation pays the planning cost to avoid divergent answers. Each call supplies a full definition. No plan ID, database or cache is needed. Client disconnects cancel synchronous CPU work cooperatively. Hosting errors and programmer faults remain separate from expected domain failures.

Use JSON Schema for editor guidance and OpenAPI for HTTP discovery. Server factories and graph checks remain authoritative. Schema migrations, runtime scheduling and public deployment security are deferred.
