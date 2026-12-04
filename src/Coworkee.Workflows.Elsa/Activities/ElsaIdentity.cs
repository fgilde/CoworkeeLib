using Coworkee.Core.Security;
using Elsa.Workflows;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Activities;

/// <summary>
/// Every start and resume stamps the instance with the user the app authenticated for it (the outbox actor of a trigger, the signed-in user of Elsa's
/// API): user, organisation and impersonator, all three, so nothing of an earlier mover stays mixed in. A run without anyone (a timer, the system
/// without an organisation) keeps the last stamp, so an activity after a delay still knows its user and organisation.
/// </summary>
internal static class ElsaIdentity
{
    private static readonly string[] Keys = [ElsaInputs.UserId, ElsaInputs.TenantId, ElsaInputs.ImpersonatorId];

    /// <summary>
    /// Puts the stamp first into Elsa's workflow pipeline, after Elsa built it (its runtime resets the builder, so a pipeline contributor would be dropped).
    /// </summary>
    public static IWorkflowExecutionPipeline Use(IWorkflowExecutionPipeline pipeline)
    {
        var configure = pipeline.ConfigurePipelineBuilder;
        pipeline.Setup(builder =>
        {
            configure(builder);
            Use(builder);
        });
        return pipeline;
    }

    private static void Use(IWorkflowExecutionPipelineBuilder builder) => builder.Insert(0, next => async context =>
    {
        Stamp(context.Properties, context.ServiceProvider.GetService<ICurrentUser>());
        await next(context);
    });

    internal static void Stamp(IDictionary<string, object> properties, ICurrentUser? user)
    {
        if (user is null || (user.UserId is null && user.TenantId is null))
        {
            return;
        }

        foreach (var (key, value) in Keys.Zip([user.UserId, user.TenantId, user.ImpersonatorId]))
        {
            if (value is { } id)
            {
                properties[ElsaValues.PropertyPrefix + key] = id.ToString();
            }
            else
            {
                properties.Remove(ElsaValues.PropertyPrefix + key);
            }
        }
    }
}
