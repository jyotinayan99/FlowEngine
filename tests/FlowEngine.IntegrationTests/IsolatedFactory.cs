using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FlowEngine.IntegrationTests;

public sealed class IsolatedFactory : WebApplicationFactory<Program>
{
    private readonly List<DirectoryInfo> _roots = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var root = Directory.CreateTempSubdirectory();
        _roots.Add(root);
        builder.UseSetting("Execution:Artifacts:Root", root.FullName);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        foreach (var root in _roots) if (Directory.Exists(root.FullName)) root.Delete(true);
    }
}
