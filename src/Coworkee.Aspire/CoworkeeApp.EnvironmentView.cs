using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Coworkee.Aspire.Settings;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>
    /// The custom role and its assignment as plain Bicep: Azure.Provisioning's <c>AuthorizationRoleDefinition</c> (1.6) throws as soon as a property is set
    /// (it assigns a default to its output-only name). Custom role names are unique per Entra tenant, so the name carries the resource group.
    /// </summary>
    private const string EnvironmentReaderBicep = """
        @description('Passed to every module by main.bicep; the role and its assignment have no location.')
        #disable-next-line no-unused-params
        param location string = resourceGroup().location

        @description('The principal id of the user-assigned identity of the api.')
        param principalId string

        resource environmentReader 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
          name: guid(resourceGroup().id, 'coworkee-environment-reader')
          properties: {
            roleName: 'Coworkee environment reader (${resourceGroup().name})'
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

        resource environmentReaderAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
          name: guid(resourceGroup().id, principalId, 'coworkee-environment-reader')
          properties: {
            roleDefinitionId: environmentReader.id
            principalId: principalId
            principalType: 'ServicePrincipal'
          }
        }

        output resourceGroupId string = resourceGroup().id
        """;

    /// <summary>
    /// <see cref="CoworkeeEnvironmentViewOptions.Azure"/>: the api gets a user-assigned identity and a custom role that reads the container apps and jobs of the
    /// resource group and their secrets, nothing else, assignable in that resource group only. Azure keeps the definition under the subscription, but a
    /// definition whose only assignable scope is the resource group cannot be used outside of it. The api learns the resource group from the setting.
    /// </summary>
    private void AddEnvironmentReader(IResourceBuilder<ProjectResource> api)
    {
        if (!Publishing || _target != "azure" || !Options.EnvironmentView.Azure)
        {
            return;
        }

        var identity = Builder.AddAzureUserAssignedIdentity($"{api.Resource.Name}-identity");
        api.WithAzureUserAssignedIdentity(identity);
        var reader = Builder.AddBicepTemplateString($"{api.Resource.Name}-environment-reader", EnvironmentReaderBicep)
            .WithParameter("principalId", identity.GetOutput("principalId"));
        api.WithEnvironment(SettingPath.Of(s => s.Coworkee.EnvironmentView.ResourceGroupId), reader.GetOutput("resourceGroupId"));
    }
}
