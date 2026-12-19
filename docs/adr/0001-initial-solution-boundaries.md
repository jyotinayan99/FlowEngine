# ADR 0001: Initial modular-monolith boundaries

Status: Accepted

## Context
FlowEngine should be able to evolve into a general workflow orchestration platform without starting with distributed-system overhead. The repository needs explicit boundaries before workflow execution semantics are designed.

## Decision
Start as a modular monolith with separate Contracts, Domain, Application, Engine, Infrastructure, and API projects. Keep the domain independent of infrastructure and hosting. The API is the only host for now; add worker processes only when an execution and dispatch model exists. Engine owns the in-memory DAG planner. The API exposes validation and planning through the Application interface.

## Consequences
The solution is inspectable and testable without external services. Public HTTP contracts do not expose domain types, and dependencies flow inward toward the domain. Workflow execution semantics, persistence, retries, scheduling, worker protocols, security, and deployment require later design decisions. No message contract or database schema is committed yet.
