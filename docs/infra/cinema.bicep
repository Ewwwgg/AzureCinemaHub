targetScope = 'resourceGroup'

// This template uses explicitly billable-capable SKUs. Run only
// what-if until Azure pricing and the chosen region have been approved.
@minLength(5)
@maxLength(16)
param prefix string
param location string = resourceGroup().location
param tenantId string = tenant().tenantId
param sqlAdminObjectId string
param sqlAdminLogin string
param sqlAdminType 'User' | 'Group' = 'User'

var unique = '${prefix}-${uniqueString(resourceGroup().id)}'
var database = 'AzureCinemaHub'

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: 'cin${uniqueString(resourceGroup().id, prefix)}'
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    supportsHttpsTrafficOnly: true
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    publicNetworkAccess: 'Enabled'
  }
}
resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  name: 'default'
  parent: storage
}
resource movies 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  name: 'movies'
  parent: blobService
  properties: { publicAccess: 'None' }
}

resource sql 'Microsoft.Sql/servers@2023-08-01' = {
  name: unique
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: sqlAdminType
      login: sqlAdminLogin
      sid: sqlAdminObjectId
      tenantId: tenantId
      azureADOnlyAuthentication: true
    }
  }
}
resource cinemaSql 'Microsoft.Sql/servers/databases@2023-08-01' = {
  name: database
  parent: sql
  location: location
  sku: { name: 'GP_S_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 1 }
  properties: {
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
  }
}

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: unique
  location: location
  properties: { retentionInDays: 30, sku: { name: 'PerGB2018' } }
}
resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: unique
  location: location
  kind: 'web'
  properties: { Application_Type: 'web', WorkspaceResourceId: logs.id }
}
resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: unique
  location: location
  kind: 'linux'
  sku: { name: 'B1', tier: 'Basic', capacity: 1 }
  properties: { reserved: true }
}
resource app 'Microsoft.Web/sites@2023-12-01' = {
  name: unique
  location: location
  kind: 'app,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|8.0'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      alwaysOn: false
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'Blob__ServiceUri', value: storage.properties.primaryEndpoints.blob }
        { name: 'ConnectionStrings__Cinema', value: 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=${cinemaSql.name};Authentication=Active Directory Managed Identity;Encrypt=True;TrustServerCertificate=False;' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
      ]
    }
  }
}

module blobRoles 'blob-rbac.bicep' = {
  name: 'cinema-blob-rbac'
  params: {
    storageAccountName: storage.name
    webAppPrincipalId: app.identity.principalId
  }
  dependsOn: [movies]
}

output siteHost string = app.properties.defaultHostName
output sqlHost string = sql.properties.fullyQualifiedDomainName
output managedIdentityPrincipal string = app.identity.principalId
