using FlowEngine.Application.Execution;
using FlowEngine.Domain.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace FlowEngine.Infrastructure;

public sealed class TaskRegistrations
{
    private readonly IServiceCollection _services;
    internal TaskRegistrations(IServiceCollection services) => _services = services;
    public void Register<T>(string type) where T : class, ITaskHandler
    {
        if (!IdentifierValidator.IsValidTaskType(type)) throw new ArgumentException("Invalid task type.", nameof(type));
        if (_services.Any(d => d.ServiceType == typeof(ITaskHandler) && Equals(d.ServiceKey, type)))
            throw new InvalidOperationException("Duplicate task type.");
        _services.AddKeyedScoped<ITaskHandler, T>(type);
    }
}
