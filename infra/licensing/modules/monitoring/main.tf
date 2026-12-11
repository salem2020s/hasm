# Minimal, privacy-conscious monitoring: short retention, daily cap, no client IP collection.
variable "name_prefix" { type = string }
variable "resource_group_name" { type = string }
variable "location" { type = string }
variable "retention_days" { type = number }
variable "daily_quota_gb" { type = number }
variable "alert_email" { type = string }
variable "tags" { type = map(string) }

resource "azurerm_log_analytics_workspace" "law" {
  name                = "log-${var.name_prefix}-lic"
  resource_group_name = var.resource_group_name
  location            = var.location
  sku                 = "PerGB2018"
  retention_in_days   = var.retention_days
  daily_quota_gb      = var.daily_quota_gb
  tags                = var.tags
}

resource "azurerm_application_insights" "ai" {
  name                       = "appi-${var.name_prefix}-lic"
  resource_group_name        = var.resource_group_name
  location                   = var.location
  workspace_id               = azurerm_log_analytics_workspace.law.id
  application_type           = "web"
  sampling_percentage        = 50
  disable_ip_masking         = false # keep IP masking ON
  internet_ingestion_enabled = true
  tags                       = var.tags
}

resource "azurerm_monitor_action_group" "owner" {
  name                = "ag-${var.name_prefix}-lic"
  resource_group_name = var.resource_group_name
  short_name          = "hasmlic"
  email_receiver {
    name          = "owner"
    email_address = var.alert_email
  }
}

resource "azurerm_monitor_metric_alert" "failed_requests" {
  name                = "alert-${var.name_prefix}-lic-5xx"
  resource_group_name = var.resource_group_name
  scopes              = [azurerm_application_insights.ai.id]
  severity            = 2
  frequency           = "PT5M"
  window_size         = "PT15M"
  criteria {
    metric_namespace = "microsoft.insights/components"
    metric_name      = "requests/failed"
    aggregation      = "Count"
    operator         = "GreaterThan"
    threshold        = 10
  }
  action { action_group_id = azurerm_monitor_action_group.owner.id }
}

output "app_insights_connection_string" {
  value     = azurerm_application_insights.ai.connection_string
  sensitive = true
}
