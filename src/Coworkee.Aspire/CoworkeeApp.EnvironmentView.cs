using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Coworkee.Aspire.Settings;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>
    /// The custom role as plain Bicep: Azure.Provisioning's <c>AuthorizationRoleDefinition</c> (1.6) throws as soon as a property is set (it assigns a
    /// default to its output-only name). Custom role names are unique per Entra tenant, so the name carries the subscription and the resource group.
    /// One definition per deployment; each api gets an assignment of its own (<see cref="EnvironmentAccessBicep"/>).
    /// </summary>
    private const string EnvironmentReaderBicep = """
        @description('Passed to every module by main.bicep; the role has no location.')
        #disable-next-line no-unused-params
        param location string = resourceGroup().location

        resource environmentReader 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
          name: guid(resourceGroup().id, 'coworkee-environment-reader')
          properties: {
            roleName: 'Coworkee environment reader (${subscription().subscriptionId}/${resourceGroup().name})'
            description: 'Reads the container apps and jobs of this resource group and their secrets for the Coworkee environment view.'
            type: 'CustomRole'
            assignableScopes: [
              resourceGroup().id
            ]
            permissions: [
              {
                actions: [
                  'Microsoft.App/containerApps/read'
                  'Microsoft.App/containerApps/listSecrets/action'
                  'Microsoft.App/jobs/read'
                  'Microsoft.App/jobs/listSecrets/action'
                ]
              }
            ]
          }
        }

        output roleDefinitionId string = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', environmentReader.name)

        output resourceGroupId string = resourceGroup().id
        """;

    /// <summary>The assignment of the reader role to one api's identity, on the resource group.</summary>
    private const string EnvironmentAccessBicep = """
        @description('Passed to every module by main.bicep; the assignment has no location.')
        #disable-next-line no-unused-params
        param location string = resourceGroup().location

        @description('The principal id of the user-assigned identity of the api.')
        param principalId string

        @description('The id of the Coworkee environment reader role.')
        param roleDefinitionId string

        resource environmentReaderAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
          name: guid(resourceGroup().id, principalId, 'coworkee-environment-reader')
          properties: {
            roleDefinitionId: roleDefinitionId
            principalId: principalId
            principalType: 'ServicePrincipal'
          }
        }
        """;

    private IResourceBuilder<AzureBicepResource>? _environmentReader;

    // the clients whose user tokens open the environment view (Coworkee:EnvironmentView:Clients): the app's web clients
    private readonly List<string> _environmentClients = [];

    /// <summary>The web client <paramref name="clientId"/> (<see cref="AddWeb{TProject}"/>) may open the environment view of every api.</summary>
    private void AllowEnvironmentClient(string clientId)
    {
        _environmentClients.Add(clientId);
        foreach (var api in _apis)
        {
            api.WithSettings(s => s.Coworkee.EnvironmentView.Clients, [.. _environmentClients]);
        }
    }

    /// <summary>
    /// Every api learns the web clients that may open the environment view. <see cref="CoworkeeEnvironmentViewOptions.Azure"/>: the api gets a
    /// user-assigned identity and the custom role that reads the container apps and jobs of the resource group and their secrets, nothing else,
    /// assignable in that resource group only. Azure keeps the definition under the subscription, but a definition whose only assignable scope is the
    /// resource group cannot be used outside of it. The api learns the resource group from the setting.
    /// </summary>
    private void AddEnvironmentReader(IResourceBuilder<ProjectResource> api)
    {
        if (_environmentClients.Count > 0)
        {
            api.WithSettings(s => s.Coworkee.EnvironmentView.Clients, [.. _environmentClients]);
        }

        if (!Publishing || _target != "azure" || !Options.EnvironmentView.Azure)
        {
            return;
        }

        var identity = Builder.AddAzureUserAssignedIdentity($"{api.Resource.Name}-identity");
        api.WithAzureUserAssignedIdentity(identity);
        _environmentReader ??= Builder.AddBicepTemplateString($"{Name}-environment-reader", EnvironmentReaderBicep);
        Builder.AddBicepTemplateString($"{api.Resource.Name}-environment-access", EnvironmentAccessBicep)
            .WithParameter("principalId", identity.GetOutput("principalId"))
            .WithParameter("roleDefinitionId", _environmentReader.GetOutput("roleDefinitionId"));
        api.WithEnvironment(SettingPath.Of(s => s.Coworkee.EnvironmentView.ResourceGroupId), _environmentReader.GetOutput("resourceGroupId"));
    }
}
