@description('The location used for all deployed resources')
param location string = resourceGroup().location

@description('Tags that will be applied to all resources')
param tags object = {}

@description('Resource ID of the existing, shared Container Apps environment. Referenced only, never modified.')
param containerAppsEnvironmentId string

@description('Name of the new Container App')
param containerAppName string

@description('True once azd has deployed the service, so re-provisioning keeps the current image')
param quotesApiTejasExists bool

@secure()
@description('Base64 32-byte key, exposed to the app as Jwt__SigningKey')
param jwtSigningKey string

// Must match the service name in azure.yaml.
var azdServiceName = 'quotes-api-tejas'

var abbrs = loadJsonContent('./abbreviations.json')
// Unique per subscription + resource group + region, so names do not collide with a colleague's deployment.
var resourceToken = uniqueString(subscription().id, resourceGroup().id, location)

// No monitoring module: no Log Analytics workspace, Application Insights or dashboard is created.
// Console logs flow to the shared environment's existing log destination.

// User-assigned identity the Container App uses to pull from the registry
module quotesApiTejasIdentity 'br/public:avm/res/managed-identity/user-assigned-identity:0.2.1' = {
  name: 'quotes-api-tejas-identity'
  params: {
    name: '${abbrs.managedIdentityUserAssignedIdentities}quotes-api-tejas-${resourceToken}'
    location: location
    tags: tags
  }
}

// Container registry dedicated to this app, in our resource group. Basic SKU, admin user off.
module containerRegistry 'br/public:avm/res/container-registry/registry:0.1.1' = {
  name: 'quotes-api-tejas-registry'
  params: {
    name: '${abbrs.containerRegistryRegistries}quotestejas${resourceToken}'
    location: location
    tags: tags
    acrSku: 'Basic'
    acrAdminUserEnabled: false
    publicNetworkAccess: 'Enabled'
    roleAssignments: [
      {
        principalId: quotesApiTejasIdentity.outputs.principalId
        principalType: 'ServicePrincipal'
        // AcrPull
        roleDefinitionIdOrName: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
      }
    ]
  }
}

// Reads the image of the already deployed app (no change to it) so provisioning does not reset it.
module quotesApiTejasFetchLatestImage './modules/fetch-container-image.bicep' = {
  name: 'quotes-api-tejas-fetch-image'
  params: {
    exists: quotesApiTejasExists
    name: containerAppName
  }
}

module quotesApiTejas 'br/public:avm/res/app/container-app:0.8.0' = {
  name: 'quotes-api-tejas-app'
  params: {
    name: containerAppName
    location: location
    tags: union(tags, { 'azd-service-name': azdServiceName })
    // Shared environment, referenced by ID only.
    environmentResourceId: containerAppsEnvironmentId
    // The shared environment uses workload profiles; run on its Consumption profile.
    workloadProfileName: 'Consumption'
    // External HTTPS ingress; plain HTTP is redirected, not served.
    disableIngress: false
    ingressExternal: true
    ingressTargetPort: 8080
    ingressTransport: 'auto'
    ingressAllowInsecure: false
    // Scale to zero when idle, never more than one replica.
    scaleMinReplicas: 0
    scaleMaxReplicas: 1
    secrets: {
      secureList: [
        {
          name: 'jwt-signing-key'
          value: jwtSigningKey
        }
      ]
    }
    containers: [
      {
        // Placeholder until `azd deploy` pushes the real image to the registry.
        image: quotesApiTejasFetchLatestImage.outputs.?containers[?0].?image ?? 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
        name: 'main'
        // Smallest Consumption size.
        resources: {
          cpu: json('0.25')
          memory: '0.5Gi'
        }
        env: [
          {
            name: 'ASPNETCORE_HTTP_PORTS'
            value: '8080'
          }
          {
            // SQLite instead of an Azure SQL database. The schema is created at startup (EnsureCreated).
            name: 'QUOTES_DB_PROVIDER'
            value: 'Sqlite'
          }
          {
            // /tmp is writable by the image's non-root user. The file is lost when the replica stops.
            name: 'QUOTES_DB_CONNECTION'
            value: 'Data Source=/tmp/quotes.db'
          }
          {
            name: 'Jwt__SigningKey'
            secretRef: 'jwt-signing-key'
          }
          {
            // No OTLP collector exists in Azure for this app; skip trace export instead of failing against localhost:4317.
            name: 'OTEL_SDK_DISABLED'
            value: 'true'
          }
        ]
      }
    ]
    managedIdentities: {
      systemAssigned: false
      userAssignedResourceIds: [quotesApiTejasIdentity.outputs.resourceId]
    }
    registries: [
      {
        server: containerRegistry.outputs.loginServer
        identity: quotesApiTejasIdentity.outputs.resourceId
      }
    ]
  }
}

output AZURE_CONTAINER_REGISTRY_ENDPOINT string = containerRegistry.outputs.loginServer
output AZURE_RESOURCE_QUOTES_API_TEJAS_ID string = quotesApiTejas.outputs.resourceId
output SERVICE_QUOTES_API_TEJAS_NAME string = quotesApiTejas.outputs.name
output SERVICE_QUOTES_API_TEJAS_URI string = 'https://${quotesApiTejas.outputs.fqdn}'
