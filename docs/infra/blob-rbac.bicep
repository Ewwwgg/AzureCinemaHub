// Optional RBAC for an EXISTING Storage account and private movies container.
// No new billable resources. Applying this changes data access; review what-if first.
targetScope = 'resourceGroup'

@description('Existing Storage account in the deployment resource group.')
param storageAccountName string

@description('Object (principal) ID of the existing Web App system-assigned Managed Identity.')
param webAppPrincipalId string

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: storageAccountName
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' existing = {
  parent: storage
  name: 'default'
}

resource movies 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' existing = {
  parent: blobService
  name: 'movies'
}

var dataContributorRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'ba92f5b4-2d11-453d-a403-e96b0029c9fe')
var delegatorRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'db58b8e5-c6ad-4a2a-8342-4190687cbf4a')

resource movieDataRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(movies.id, webAppPrincipalId, dataContributorRoleId)
  scope: movies
  properties: {
    roleDefinitionId: dataContributorRoleId
    principalId: webAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

resource requestDelegationRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, webAppPrincipalId, delegatorRoleId)
  scope: storage
  properties: {
    roleDefinitionId: delegatorRoleId
    principalId: webAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}
