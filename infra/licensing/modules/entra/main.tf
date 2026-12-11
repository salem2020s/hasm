# Entra app registration for the admin portal with app roles. PLACEHOLDER: the
# Conditional Access MFA policy needs Entra ID P1 (owner-reserved) and is applied
# by the owner; see README.
variable "name_prefix" { type = string }
variable "portal_hostname" { type = string }

resource "random_uuid" "role_admin" {}
resource "random_uuid" "role_auditor" {}
resource "random_uuid" "role_support" {}

locals {
  host = var.portal_hostname != "" ? var.portal_hostname : "app-${var.name_prefix}-lic-portal.azurewebsites.net"
}

resource "azuread_application" "portal" {
  display_name     = "HASM License Administration Portal (${var.name_prefix})"
  sign_in_audience = "AzureADMyOrg"

  web {
    redirect_uris = ["https://${local.host}/.auth/login/aad/callback"]
    implicit_grant {
      id_token_issuance_enabled     = true
      access_token_issuance_enabled = false
    }
  }

  app_role {
    id                   = random_uuid.role_admin.result
    allowed_member_types = ["User"]
    value                = "License.Admin"
    display_name         = "License Admin"
    description          = "Issue, revoke and reset activation slots; change limits."
    enabled              = true
  }
  app_role {
    id                   = random_uuid.role_auditor.result
    allowed_member_types = ["User"]
    value                = "License.Auditor"
    display_name         = "License Auditor"
    description          = "Read-only access and audit export."
    enabled              = true
  }
  app_role {
    id                   = random_uuid.role_support.result
    allowed_member_types = ["User"]
    value                = "License.Support"
    display_name         = "License Support"
    description          = "Look up licences and process transfer or replacement requests."
    enabled              = true
  }
}

resource "azuread_service_principal" "portal" {
  client_id                    = azuread_application.portal.client_id
  app_role_assignment_required = true # only assigned users or groups can sign in
}

output "portal_client_id" { value = azuread_application.portal.client_id }
