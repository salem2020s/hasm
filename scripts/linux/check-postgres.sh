#!/usr/bin/env bash
# LW-M20 M-F (T-LNX-002): external PostgreSQL connectivity check. READ ONLY: it runs the existing Hasm.Admin command postgres-preflight (configuration, reachability, version, TLS,
# admin privileges, system database state) and changes nothing. NOT VERIFIED on a real Linux server.
# Usage: bash check-postgres.sh [--env-file /etc/hasm/admin.env] [--admin-dll /opt/hasm/admin/Hasm.Admin.dll] [--lang en|ar]
# The env file is read as KEY=VALUE lines by this script itself (no source/eval, so a value is never executed); values are never printed.
set -euo pipefail

env_file="/etc/hasm/admin.env"; dll="/opt/hasm/admin/Hasm.Admin.dll"; lang="en"
while [ "$#" -gt 0 ]; do
  case "$1" in
    --env-file) env_file="$2"; shift 2 ;;
    --admin-dll) dll="$2"; shift 2 ;;
    --lang) lang="$2"; shift 2 ;;
    *) echo "usage: bash check-postgres.sh [--env-file F] [--admin-dll F] [--lang en|ar]" >&2; exit 2 ;;
  esac
done
case "$lang" in en|ar) ;; *) echo "lang must be en or ar" >&2; exit 2 ;; esac
[ -r "$env_file" ] || { echo "cannot read env file: $env_file" >&2; exit 1; }
[ -f "$dll" ] || { echo "admin assembly not found: $dll" >&2; exit 1; }

while IFS= read -r line || [ -n "$line" ]; do
  case "$line" in ''|'#'*) continue ;; esac
  key="${line%%=*}"; val="${line#*=}"
  case "$key" in Hasm__*) export "$key=$val" ;; *) ;; esac
done < "$env_file"

# defence in depth: refuse a non-validating TLS mode before touching the network
mode="${Hasm__Database__SslMode:-VerifyFull}"
case "$mode" in VerifyFull|VerifyCA) ;; *) echo "refusing: Hasm__Database__SslMode is '$mode' (VerifyFull or VerifyCA required)" >&2; exit 3 ;; esac
if [ "${Hasm__Database__AllowInsecureTransport:-false}" = "true" ]; then echo "refusing: AllowInsecureTransport is enabled" >&2; exit 3; fi

exec dotnet "$dll" postgres-preflight --lang "$lang"
