#!/usr/bin/env python3
"""Fake `local-sdk-task` for the console tests: state in FAKE_TASK_STATE (json), calls logged to FAKE_TASK_LOG. path-check goes to the REAL verifier CLI."""
import json, os, subprocess, sys, base64
st_file, log_file = os.environ['FAKE_TASK_STATE'], os.environ['FAKE_TASK_LOG']
args = sys.argv[1:]
st = json.load(open(st_file))
with open(log_file, 'a') as f:
    f.write(json.dumps({'args': [a if not a.startswith('--reservation-b64') else a for a in args][:12], 'has_api_key': 'ANTHROPIC_API_KEY' in os.environ}) + '\n')
def out(o, code=0):
    print(json.dumps({'schema': 'hasm-local-sdk-task/1', **o})); sys.exit(code)
cmd = args[0] if args else ''
if cmd == 'path-check':
    r = subprocess.run(['node', os.environ['REAL_TASK_JS']] + args + ['--trust-supplied'], capture_output=True, text=True, env={**os.environ, 'HASM_SDK_ENV': 'test'})
    print(r.stdout.strip().splitlines()[-1]); sys.exit(r.returncode)
if cmd == 'status': out({'ok': True, 'status': st['status']})
if cmd == 'validate': out({'ok': not st.get('invalid'), 'reasons': []}, 0 if not st.get('invalid') else 16)
if cmd == 'claim':
    st['status']['reservations'][st['rid']]['status'] = 'IN_PROGRESS'; json.dump(st, open(st_file, 'w')); out({'ok': True})
if cmd == 'brief': out({'ok': True, 'text': '# brief for ' + st['rid'], 'trailer': 'Local-SDK-Fence: %s:2' % st['rid'], 'brief': args[-1]})
if cmd == 'commit': out({'ok': True, 'committed': False, 'note': 'nothing to commit'}) if not st.get('commit_refused') else out({'ok': False, 'refused': [{'code': 'FILE_NOT_ALLOWED'}]}, 16)
if cmd == 'checkpoint':
    out({'ok': not st.get('checkpoint_refused'), 'pushed': True, 'sync_text': '[LOCAL-SYNC]\nreservation: %s\n' % st['rid'], 'verdict': {}}, 0 if not st.get('checkpoint_refused') else 17)
if cmd in ('pause', 'resume'):
    st['status']['admission_paused'] = cmd == 'pause'; json.dump(st, open(st_file, 'w')); out({'ok': True, 'admission_paused': cmd == 'pause'})
if cmd == 'session':
    if st.get('admission_refused'): out({'ok': False, 'event': 'registered', 'reply': {'ok': False, 'error': 'AGENT_LIMIT'}}, 17)
    print(json.dumps({'schema': 'hasm-local-sdk-task/1', 'ok': True, 'event': 'registered', 'agent': args[2]})); sys.stdout.flush()
    sys.stdin.read()                                  # EOF (console closed the pipe) = deregister
    with open(log_file, 'a') as f: f.write(json.dumps({'args': ['DEREGISTERED', args[2]]}) + '\n')
    out({'ok': True, 'event': 'deregistered'})
out({'ok': False, 'error': 'unknown ' + cmd}, 2)
