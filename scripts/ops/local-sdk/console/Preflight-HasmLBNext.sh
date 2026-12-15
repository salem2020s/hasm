#!/usr/bin/env bash
# Owner-side preflight. No model, network, schema or worker modifications.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
py=/home/salem/hasm-local/.venv/bin/python
[ "$(id -un)" = salem ] && [ "$(id -u)" != 0 ] || { echo "Run as salem"; exit 1; }
[ -x "$py" ] && [ -x /usr/lib/postgresql/16/bin/pg_dump ]
command -v git >/dev/null
command -v unzip >/dev/null
dotnet --list-sdks | grep -E '^10\.'
node --version | grep -E '^v24\.'
"$py" --version
"$py" -c 'import importlib.metadata as m; print("Claude SDK:",m.version("claude-agent-sdk")); print("Prompt toolkit:",m.version("prompt_toolkit"))'
bash -n "$here/Prepare-HasmLBNext.sh"
env -u ANTHROPIC_API_KEY -u ANTHROPIC_AUTH_TOKEN "$py" -m py_compile "$here/hasm_console_lb_next.py" "$here/test_has_m_console_lb_next.py"
env -u ANTHROPIC_API_KEY -u ANTHROPIC_AUTH_TOKEN "$py" "$here/test_has_m_console_lb_next.py"
df -h /home/salem
free -h
echo LB_NEXT_TOOL_PREFLIGHT_OK
echo 'No worker created; launch admission and schema approvals remain required.'
