# One Linux App Service plan, two web apps: public activation API and Entra-protected admin portal.
variable "name_prefix" { type = string }
variable "resource_group_name" { type = string }
variable "location" { type = string }
variable "sku_name" { type = string }
variable "dotnet_version" { type = string }
variable "app_insights_conn" {
  type      = string
  sensitive = true
}
variable "portal_client_id" { type = string }
variable "tenant_id" { type = string }
variable "key_vault_uri" { type = string }
variable "signing_key_name" { type = string }
variable "db_host" { type = string }
variable "tags" { type = map(string) }

resource "azurerm_service_plan" "plan" {
  name                = "asp-${var.name_prefix}-lic"
  resource_group_name = var.resource_group_name
  location            = var.location
  os_type             = "Linux"
  sku_name            = var.sku_name
  tags                = var.tags
}

locals {
  # Non-secret settings only. The DB connection uses the Managed Identity token, no password.
  common_settings = {
    APPLICATIONINSIGHTS_CONNECTION_STRING = var.app_insights_conn
    Licensing__Db__Host                   = var.db_host
    Licensing__Db__Database               = "licensing"
    Licensing__Db__SslMode                = "VerifyFull"
  }
}

resource "azurerm_linux_web_app" "api" {
  name                    = "app-${var.name_prefix}-lic-api"
  resource_group_name     = var.resource_group_name
  location                = var.location
  service_plan_id         = azurerm_service_plan.plan.id
  https_only              = true
  client_affinity_enabled = false
  ftp_publish_basic_authentication_enabled       = false
  webdeploy_publish_basic_authentication_enabled = false
  identity { type = "SystemAssigned" }
  site_config {
    always_on           = true
    minimum_tls_version = "1.2"
    ftps_state          = "Disabled"
    http2_enabled       = true
    health_check_path   = "/health"
    application_stack { dotnet_version = var.dotnet_version }
  }
  app_settings = merge(local.common_settings, {
    Licensing__Signing__VaultUri = var.key_vault_uri
    Licensing__Signing__KeyName  = var.signing_key_name
    # Licensing__Signing__KeyVersion and the HASM keyId mapping are set by the rotation runbook.
  })
  tags = var.tags
}

resource "azurerm_linux_web_app" "portal" {
  name                    = "app-${var.name_prefix}-lic-portal"
  resource_group_name     = var.resource_group_name
  location                = var.location
  service_plan_id         = azurerm_service_plan.plan.id
  https_only              = true
  ftp_publish_basic_authentication_enabled       = false
  webdeploy_publish_basic_authentication_enabled = false
  identity { type = "SystemAssigned" }
  site_config {
    always_on           = true
    minimum_tls_version = "1.2"
    ftps_state          = "Disabled"
    health_check_path   = "/health"
    application_stack { dotnet_version = var.dotnet_version }
  }
  app_settings = local.common_settings
  # Easy Auth is defence in depth; the portal re-checks app roles on every endpoint.
  auth_settings_v2 {
    auth_enabled           = true
    require_authentication = true
    unauthenticated_action = "RedirectToLoginPage"
    default_provider       = "azureactivedirectory"
    active_directory_v2 {
      client_id            = var.portal_client_id
      tenant_auth_endpoint = "https://login.microsoftonline.com/${var.tenant_id}/v2.0"
      # No client secret: token validation only (implicit/id_token flow disabled on the app registration
      # side is a deployment-time decision; see README runbook).
    }
    login { token_store_enabled = false }
  }
  tags = var.tags
}

output "api_principal_id" { value = azurerm_linux_web_app.api.identity[0].principal_id }
output "portal_principal_id" { value = azurerm_linux_web_app.portal.identity[0].principal_id }
output "api_hostname" { value = azurerm_linux_web_app.api.default_hostname }
output "portal_hostname" { value = azurerm_linux_web_app.portal.default_hostname }
