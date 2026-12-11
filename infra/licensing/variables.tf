# No secrets here. Owner-reserved values have no default.
variable "subscription_id" {
  type        = string
  description = "OWNER-RESERVED: Azure subscription id."
}

variable "tenant_id" {
  type        = string
  description = "OWNER-RESERVED: Microsoft Entra tenant id."
}

variable "location" {
  type        = string
  description = "OWNER-RESERVED: Azure region."
}

variable "name_prefix" {
  type        = string
  description = "Short lowercase prefix for resource names (3-10 chars)."
  validation {
    condition     = can(regex("^[a-z][a-z0-9]{2,9}$", var.name_prefix))
    error_message = "name_prefix must be 3-10 lowercase letters or digits."
  }
}

variable "app_service_sku" {
  type        = string
  description = "App Service plan SKU (B1, B2, P0v3)."
  default     = "B1"
}

variable "dotnet_version" {
  type        = string
  description = "Runtime stack version; confirm availability on App Service Linux before deployment."
  default     = "10.0"
}

variable "db_sku" {
  type        = string
  description = "PostgreSQL Flexible Server SKU."
  default     = "B_Standard_B1ms"
}

variable "db_storage_mb" {
  type    = number
  default = 32768
}

variable "db_backup_retention_days" {
  type    = number
  default = 35
}

variable "db_geo_redundant_backup" {
  type        = bool
  description = "Geo-redundant backups (extra cost; enables restore in the paired region)."
  default     = true
}

variable "db_admin_group_object_id" {
  type        = string
  description = "OWNER-RESERVED: Entra group object id that administers the database."
}

variable "db_admin_group_name" {
  type        = string
  description = "Display name of that Entra group."
}

variable "key_vault_sku" {
  type        = string
  description = "premium (EC-HSM keys) or standard (software EC keys)."
  default     = "premium"
}

variable "signing_key_name" {
  type    = string
  default = "license-signing-p256"
}

variable "log_retention_days" {
  type    = number
  default = 30
}

variable "log_daily_quota_gb" {
  type    = number
  default = 1
}

variable "alert_email" {
  type        = string
  description = "OWNER-RESERVED: alert recipient address (not stored in the repository)."
}

variable "portal_hostname" {
  type        = string
  description = "OWNER-RESERVED: portal host name for the Entra redirect URI (empty = default azurewebsites host)."
  default     = ""
}

variable "tags" {
  type    = map(string)
  default = { workload = "licensing", data = "licensing-only" }
}
