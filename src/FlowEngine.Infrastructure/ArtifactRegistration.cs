using FlowEngine.Application.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace FlowEngine.Infrastructure;

public static class ArtifactRegistration
{
    public static IServiceCollection AddArtifactStorage(this IServiceCollection services) =>
        services.AddSingleton<IArtifactStore, FileSystemArtifactStore>();
}
