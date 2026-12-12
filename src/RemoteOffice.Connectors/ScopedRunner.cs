using Microsoft.Extensions.DependencyInjection;
using RemoteOffice.Connectors.Webhooks;

namespace RemoteOffice.Connectors;

public sealed class ScopedRunner(IServiceScopeFactory scopes) : IServiceProviderAccessor
{
    public async Task<TResult> RunScopedAsync<TService, TResult>(Func<TService, Task<TResult>> work) where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
