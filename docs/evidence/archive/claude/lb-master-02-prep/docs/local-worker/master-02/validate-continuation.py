#!/usr/bin/env python3
"""Read-only pre-flight for a continuation admission. Imports the EXISTING console module unmodified and repeats the checks of Prepare-HasmLBNext.sh.
Usage: validate-continuation.py <console-module-dir> <admission.json> <base-commit> [assignment.md]
Prints the exact manifest_error() result (None = accepted) and the base-existence checks. Changes nothing."""
import hashlib, json, subprocess, sys
mod_dir, adm, base = sys.argv[1:4]
sys.path.insert(0, mod_dir)
import hasm_console_lb_next as r  # existing tool, not modified
m = json.load(open(adm))
if m.get('status') != 'APPROVED_FOR_LAUNCH':
    print('NOTE: status is', m.get('status'), '- evaluating as APPROVED_FOR_LAUNCH (pre-flight only)')
    m['status'] = 'APPROVED_FOR_LAUNCH'
why = r.manifest_error(m)
print('manifest_error ->', why)
existing = set(subprocess.run(['git', 'ls-tree', '-r', '--name-only', base], capture_output=True, text=True, check=True).stdout.split())
edits = set(m['edit_existing'])
print('edit_existing absent on base:', sorted(edits - existing))
print('new-only paths that already exist on base:', sorted((set(m['scope']) & existing) - edits))
if len(sys.argv) > 4:
    h = hashlib.sha256(open(sys.argv[4], 'rb').read()).hexdigest()
    print('assignment hash matches:', h == m['assignment_sha256'], h)
for p in m['phases']:
    print(p['id'], len(p['paths']), 'paths')
ok = why is None and not (edits - existing) and not ((set(m['scope']) & existing) - edits)
print('PREFLIGHT', 'OK' if ok else 'FAILED')
sys.exit(0 if ok else 1)
