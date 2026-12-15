@description('SalesBasic App Service footprint: one S1 plan, Prod site + Dev/QA slots.')
param location string = resourceGroup().location
param appName string = 'salesbasic-api'
param skuName string = 'S1'

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: '${appName}-plan'
  location: location
  sku: {
    name: skuName
    tier: 'Standard'
    capacity: 1
  }
  kind: 'linux'
  properties: {
    reserved: true
  }
}

resource web 'Microsoft.Web/sites@2023-12-01' = {
  name: appName
  location: location
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      appSettings: [
        { name: 'SalesBasic__ProductName', value: 'SalesBasic' }
        { name: 'SalesBasic__UseFoundryModels', value: 'false' }
      ]
    }
  }
  identity: {
    type: 'SystemAssigned'
  }
}

resource slotDev 'Microsoft.Web/sites/slots@2023-12-01' = {
  parent: web
  name: 'dev'
  location: location
  properties: {
    serverFarmId: plan.id
  }
}

resource slotQa 'Microsoft.Web/sites/slots@2023-12-01' = {
  parent: web
  name: 'qa'
  location: location
  properties: {
    serverFarmId: plan.id
  }
}

output defaultHostName string = web.properties.defaultHostName
output principalId string = web.identity.principalId
