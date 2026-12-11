output "api_hostname" {
  value = module.compute.api_hostname
}

output "portal_hostname" {
  value = module.compute.portal_hostname
}

output "signing_key_versionless_id" {
  description = "Map the HASM keyId to an exact version of this key in service configuration (no auto-rotation)."
  value       = module.keyvault.signing_key_versionless_id
}

output "db_fqdn" {
  value = module.database.fqdn
}
