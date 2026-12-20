namespace FlowEngine.Domain.Execution;

public enum FailureRecoverability
{
    Unknown = 0,
    Transient,
    Permanent,
    RequiresIntervention
}
