using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Elsa.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Workflows.Elsa.Activities;

/// <summary>A scope that acts as a user of the app, in the user's organisation; disposing ends both.</summary>
internal sealed partial class ElsaActor(AsyncServiceScope scope, IDisposable user) : IAsyncDisposable
{
    public IServiceProvider Services => scope.ServiceProvider;

    /// <summary>
    /// Who an activity acts as, from the identity the instance carries (<see cref="ElsaIdentity"/>), never from the workflow input:
    /// <list type="bullet">
    /// <item><paramref name="runAs"/>: an active user of the instance's organisation (any active user when the instance has none, e.g. started by a timer:
    /// only the system organisation's administrators design workflows).</item>
    /// <item>else the user who moved the instance last; when he is no longer active, <paramref name="needsUser"/> refuses, otherwise the system acts in the
    /// instance's organisation (enough to notify).</item>
    /// <item>else nobody in the instance's organisation.</item>
    /// </list>
    /// Pass the result to <see cref="Begin"/>.
    /// </summary>
    public static async Task<ImpersonatedUser> UserAsync(ActivityExecutionContext context, Guid? runAs, bool needsUser)
    {
        var scopes = context.GetRequiredService<IServiceScopeFactory>();
        var tenantId = ElsaValues.Identity(context, ElsaInputs.TenantId);
        if (runAs is { } chosen)
        {
            var tenantOfChosen = await TenantOfAsync(scopes, chosen, context.CancellationToken) ?? throw new InvalidOperationException($"There is no active user {chosen}.");
            return tenantId is null || tenantOfChosen == tenantId
                ? new ImpersonatedUser(chosen, tenantOfChosen)
                : throw new InvalidOperationException("Run as must be a user of the tenant the workflow runs in.");
        }

        if (ElsaValues.Identity(context, ElsaInputs.UserId) is { } mover)
        {
            if (await TenantOfAsync(scopes, mover, context.CancellationToken) is { } tenantOfMover)
            {
                // acting as the user who moved the workflow keeps who was signed in as him
                return new ImpersonatedUser(mover, tenantOfMover, ElsaValues.Identity(context, ElsaInputs.ImpersonatorId));
            }

            if (needsUser)
            {
                throw new InvalidOperationException($"The user {mover} who started the workflow is no longer active; set Run as.");
            }

            LogInactive(context.GetRequiredService<ILogger<ElsaActor>>(), mover, context.WorkflowExecutionContext.Id);
        }

        return new ImpersonatedUser(null, tenantId ?? throw new InvalidOperationException("Set Run as: the workflow was not started in a tenant."));
    }

    /// <summary>
    /// Acts as <paramref name="user"/> until disposed. Not async on purpose: the ambient user is an AsyncLocal, which an async method would set for itself
    /// only, so the caller and the scope's services kept whoever ran the workflow before (nobody when a timer resumed it).
    /// </summary>
    public static ElsaActor Begin(ActivityExecutionContext context, ImpersonatedUser user)
    {
        var actor = CurrentUserScope.Begin(user);
        return new ElsaActor(context.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope(), actor);
    }

    private static async Task<Guid?> TenantOfAsync(IServiceScopeFactory scopes, Guid userId, CancellationToken cancellationToken)
    {
        using var nobody = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var lookup = scopes.CreateAsyncScope();
        return await lookup.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<User>().IgnoreQueryFilters()
            .Where(u => u.Id == userId && u.IsActive).Select(u => (Guid?)u.TenantId).SingleOrDefaultAsync(cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken) => Services.GetRequiredService<CoworkeeDbContext>().SaveChangesAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        user.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The user {UserId} who started the workflow instance {InstanceId} is no longer active; it notifies as the system")]
    private static partial void LogInactive(ILogger logger, Guid userId, string instanceId);
}
