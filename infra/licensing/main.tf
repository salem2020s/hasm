# HASM central licensing service: NOT DEPLOYED, requires owner authorization.
# Licensing data only; never customer accounting data.

resource "azurerm_resource_group" "lic" {
  name     = "rg-${var.name_prefix}-licensing"
  location = var.location
  tags     = var.tags
}

module "monitoring" {
  source              = "./modules/monitoring"
  name_prefix         = var.name_prefix
  resource_group_name = azurerm_resource_group.lic.name
  location            = var.location
  retention_days      = var.log_retention_days
  daily_quota_gb      = var.log_daily_quota_gb
  alert_email         = var.alert_email
  tags                = var.tags
}

module "entra" {
  source          = "./modules/entra"
  name_prefix     = var.name_prefix
  portal_hostname = var.portal_hostname
}

module "compute" {
  source               = "./modules/compute"
  name_prefix          = var.name_prefix
  resource_group_name  = azurerm_resource_group.lic.name
  location             = var.location
  sku_name             = var.app_service_sku
  dotnet_version       = var.dotnet_version
  app_insights_conn    = module.monitoring.app_insights_connection_string
  portal_client_id     = module.entra.portal_client_id
  tenant_id            = var.tenant_id
  key_vault_uri        = module.keyvault.vault_uri
  signing_key_name     = var.signing_key_name
  db_host              = module.database.fqdn
  tags                 = var.tags
}

module "keyvault" {
  source              = "./modules/keyvault"
  name_prefix         = var.name_prefix
  resource_group_name = azurerm_resource_group.lic.name
  location            = var.location
  tenant_id           = var.tenant_id
  sku_name            = var.key_vault_sku
  signing_key_name    = var.signing_key_name
  signer_principal_id = module.compute.api_principal_id
  tags                = var.tags
}

module "database" {
  source                = "./modules/database"
  name_prefix           = var.name_prefix
  resource_group_name   = azurerm_resource_group.lic.name
  location              = var.location
  tenant_id             = var.tenant_id
  sku_name              = var.db_sku
  storage_mb            = var.db_storage_mb
  backup_retention_days = var.db_backup_retention_days
  geo_redundant_backup  = var.db_geo_redundant_backup
  admin_group_object_id = var.db_admin_group_object_id
  admin_group_name      = var.db_admin_group_name
  tags                  = var.tags
}
