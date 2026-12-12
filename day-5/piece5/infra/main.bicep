targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the azd environment (AZURE_ENV_NAME), used for the azd-env-name tag')
param environmentName string

@minLength(1)
@description('Primary location for all new resources. Must match the shared Container Apps environment region.')
param location string

@minLength(1)
@description('Existing resource group that receives the new resources (AZURE_RESOURCE_GROUP). It is referenced, never created or modified.')
param resourceGroupName string

@minLength(1)
@description('Resource ID of the existing, shared Container Apps environment (AZURE_CONTAINER_APPS_ENVIRONMENT_ID). Referenced only, never modified.')
param containerAppsEnvironmentId string

@minLength(2)
@maxLength(32)
@description('Name of the new Container App')
param containerAppName string = 'quotes-api-tejas-azd'

@description('Set by azd: true once the service has been deployed, so re-provisioning keeps the current image')
param quotesApiTejasExists bool

@secure()
@description('Base64 value that decodes to 32 bytes, for Jwt__SigningKey. Supplied from the azd environment, stored as a Container App secret.')
param jwtSigningKey string

// Tags applied to every new resource. The azd-service-name tag is added on the Container App only.
var tags = {
  'azd-env-name': environmentName
}

// Existing resource group: referenced, not created, not re-tagged.
resource rg 'Microsoft.Resources/resourceGroups@2021-04-01' existing = {
  name: resourceGroupName
}

module resources 'resources.bicep' = {
  scope: rg
  name: 'quotes-api-tejas-resources'
  params: {
    location: location
    tags: tags
    containerAppsEnvironmentId: containerAppsEnvironmentId
    containerAppName: containerAppName
    quotesApiTejasExists: quotesApiTejasExists
    jwtSigningKey: jwtSigningKey
  }
}

output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.AZURE_CONTAINER_REGISTRY_ENDPOINT
output AZURE_RESOURCE_QUOTES_API_TEJAS_ID string = resources.outputs.AZURE_RESOURCE_QUOTES_API_TEJAS_ID
output SERVICE_QUOTES_API_TEJAS_NAME string = resources.outputs.SERVICE_QUOTES_API_TEJAS_NAME
output SERVICE_QUOTES_API_TEJAS_URI string = resources.outputs.SERVICE_QUOTES_API_TEJAS_URI
