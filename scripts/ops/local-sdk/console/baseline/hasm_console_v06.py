"""HASM Console v0.6-preflight: no fixed application budget, no lead-lock access.

This is a preparation build, not an activated delegated worker. It supports a
local dependency check and the tool-free streaming pilot inherited from v0.5.1.
Worker mode fails closed until an approved, verifiable delegation contract is
implemented. No GitHub writes, repository tools, root commands or session resume.
The SDK tool restrictions are application guards, not an OS security sandbox.
"""
import argparse
import asyncio
import importlib.metadata
import json
import math
import os
import sys
import time
from collections import deque
from pathlib import Path

VERSION = '0.6-preflight'
ROOT = Path(r'C:\HASM\AgentSDK')
PROFILE = ROOT / 'HASM-LOCAL-DEVELOPMENT-PROFILE.md'


def parse_args(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    modes = p.add_mutually_exclusive_group(required=True)
    modes.add_argument('--check', action='store_true', help='Offline dependency/profile check; no API call')
    modes.add_argument('--pilot', action='store_true', help='Explicit isolated, tool-free streaming pilot')
    modes.add_argument('--worker', action='store_true', help='Not activated; always refuses in this build')
    p.add_argument('--budget', type=float, default=None, help='Optional explicit SDK cap in USD; omitted by default')
    a = p.parse_args(argv)
    if a.budget is not None and (not math.isfinite(a.budget) or a.budget <= 0):
        p.error('--budget must be finite and positive')
    if a.budget is not None and not a.pilot:
        p.error('--budget applies only to --pilot in this build')
    return a


def preflight():
    versions = {}
    for name in ('claude-agent-sdk', 'prompt-toolkit'):
        try: versions[name] = importlib.metadata.version(name)
        except importlib.metadata.PackageNotFoundError: versions[name] = None
    profile_exists = PROFILE.is_file()
    revision_ok = False
    if profile_exists:
        revision_ok = PROFILE.read_text(encoding='utf-8-sig').startswith('# HASM local execution profile — revision 2,')
    result = {
        'version': VERSION,
        'python': sys.version.split()[0],
        'packages': versions,
        'profile': str(PROFILE),
        'profile_exists': profile_exists,
        'profile_revision_2': revision_ok,
        'api_key_present': bool(os.environ.get('ANTHROPIC_API_KEY')),
        'fixed_budget_usd': None,
        'delegated_worker_enabled': False,
        'lead_lock_access': False,
        'api_request_sent': False,
    }
    print(json.dumps(result, indent=2))
    # The key is not needed for this offline check.
    return 0 if all(versions.values()) and revision_ok else 1


def budget_kwargs(budget):
    # Omit the SDK option altogether unless the owner explicitly requests it.
    return {} if budget is None else {'max_budget_usd': budget}


def deny_tool(data, tool_use_id=None, context=None):
    return {'hookSpecificOutput': {'hookEventName': 'PreToolUse',
            'permissionDecision': 'deny', 'permissionDecisionReason': 'All tools denied in v0.6 preparation pilot'}}


async def pilot(args):
    from prompt_toolkit import PromptSession
    from prompt_toolkit.patch_stdout import patch_stdout
    from claude_agent_sdk import (ClaudeSDKClient, ClaudeAgentOptions, HookMatcher,
                                  AssistantMessage, TextBlock, ToolUseBlock, ResultMessage)
    if not os.environ.get('ANTHROPIC_API_KEY'):
        raise RuntimeError('ANTHROPIC_API_KEY missing')
    cwd = ROOT / 'streaming-pilot-v06'
    cwd.mkdir(parents=True, exist_ok=True)
    async def guard(data, tool_use_id, context):
        return deny_tool(data, tool_use_id, context)
    options = ClaudeAgentOptions(
        model='sonnet', cwd=str(cwd), tools=[], allowed_tools=[], setting_sources=[],
        permission_mode='default', max_turns=4,
        hooks={'PreToolUse': [HookMatcher(hooks=[guard], timeout=10)]},
        system_prompt='Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.',
        **budget_kwargs(args.budget))
    pending = deque()
    wake, closing, fault = asyncio.Event(), asyncio.Event(), asyncio.Event()
    terminal = PromptSession()
    busy = interrupting = False
    sent = results = 0
    session = cost = started = None
    last = 'READY'
    budget_label = 'none' if args.budget is None else f'${args.budget:.2f} requested'

    def status():
        if fault.is_set(): return 'ERROR / STOPPED'
        if interrupting: return 'INTERRUPTING'
        if busy: return 'WORKING'
        if closing.is_set(): return 'CLOSING'
        if last.startswith('INTERRUPTED'): return 'IDLE / INTERRUPTED'
        return 'IDLE'

    def toolbar():
        elapsed = int(time.monotonic() - started) if busy and started is not None else 0
        amount = 'unknown' if cost is None else f'${cost:.4f}'
        return f' {status()} | {elapsed}s | Queue: {len(pending)} | Results: {results}/{sent} | Last reported: {amount} | Cap: {budget_label} '

    def prompt_label():
        color = 'ansired' if fault.is_set() else 'ansiyellow' if busy else 'ansigreen'
        return [(color, 'HASM > ')]

    async with ClaudeSDKClient(options=options) as client:
        async def worker():
            nonlocal busy, interrupting, started, sent, results, session, cost, last
            while not closing.is_set() and not fault.is_set():
                await wake.wait(); wake.clear()
                while pending and not closing.is_set() and not fault.is_set():
                    if args.budget is not None and cost is not None and cost >= args.budget:
                        pending.clear(); fault.set(); print('[Requested cap reached; no further prompts]'); return
                    prompt = pending.popleft()
                    busy = True; started = time.monotonic(); got_result = False
                    try:
                        await client.query(prompt)
                        sent += 1
                        print(f'[Message {sent} submitted]')
                        async for msg in client.receive_response():
                            if isinstance(msg, AssistantMessage):
                                for b in msg.content:
                                    if isinstance(b, TextBlock): print(b.text)
                                    elif isinstance(b, ToolUseBlock): print(f'[Unexpected tool request denied: {b.name}]')
                            elif isinstance(msg, ResultMessage):
                                if session is not None and msg.session_id != session:
                                    raise RuntimeError('Unexpected SDK session ID')
                                session, cost = msg.session_id, msg.total_cost_usd
                                results += 1; got_result = True; last = msg.subtype
                                print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')
                                if msg.is_error:
                                    if interrupting and msg.subtype == 'error_during_execution':
                                        last = 'INTERRUPTED (owner request)'
                                        print('[Requested interruption ended; session available for recovery test]')
                                    else:
                                        fault.set(); pending.clear()
                                if args.budget is not None and cost is not None and cost >= args.budget:
                                    fault.set(); pending.clear(); print('[Requested cap reached; no further prompts]')
                        if not got_result:
                            raise RuntimeError('Response ended without result; stop and inspect session')
                    except Exception as exc:
                        fault.set(); pending.clear(); print(f'[Worker error: {exc}]')
                    finally:
                        busy = False; interrupting = False
                    if fault.is_set(): return

        task = asyncio.create_task(worker())
        print(f'HASM {VERSION} | ISOLATED PILOT | no lead-lock access | delegated worker disabled')
        print('/status /cost /queue /clear /interrupt /exit')
        try:
            with patch_stdout():
                while True:
                    try:
                        line = (await terminal.prompt_async(prompt_label, bottom_toolbar=toolbar, refresh_interval=0.5)).strip()
                    except KeyboardInterrupt:
                        print('[Input cancelled; use /interrupt or /exit explicitly]'); continue
                    except EOFError:
                        if busy or pending:
                            print('[Work still pending; use /clear and wait for result]'); continue
                        break
                    if not line: continue
                    if line == '/exit':
                        if busy or pending:
                            print('[Exit refused while busy or queued; /clear removes queued prompts]'); continue
                        break
                    if line == '/status':
                        print(f'{status()} | session={session} | sent={sent} | results={results} | last={last} | delegated worker disabled'); continue
                    if line == '/cost': print(f'Last SDK reported cost: {cost}; cap: {budget_label}; not a guaranteed spend limit'); continue
                    if line == '/queue': print(f'Locally queued: {len(pending)}; active: {busy}'); continue
                    if line == '/clear': pending.clear(); print('[Local queue cleared]'); continue
                    if line == '/interrupt':
                        if not busy: print('[No active response]'); continue
                        if interrupting: print('[Interrupt already requested]'); continue
                        pending.clear(); interrupting = True
                        try: await client.interrupt(); print('[Interrupt requested; waiting for result]')
                        except Exception as exc: fault.set(); print(f'[Interrupt error: {exc}]')
                        continue
                    if line.startswith('/'): print('[Unknown command]'); continue
                    if fault.is_set() or task.done(): print('[Worker stopped; no new prompts]'); continue
                    if len(pending) >= 10: print('[Local queue full]'); continue
                    pending.append(line); wake.set(); print(f'[Accepted locally; queued: {len(pending)}]')
        finally:
            closing.set(); wake.set()
            if busy:
                try: await client.interrupt()
                except Exception as exc: print(f'[Shutdown interrupt error: {exc}]')
            task.cancel()
            await asyncio.gather(task, return_exceptions=True)
    print('Closed. No lead lock acquired, modified or released.')
    return 1 if fault.is_set() else 0


def main(argv=None):
    a = parse_args(argv)
    if a.worker:
        print('BLOCKED: delegated worker authorization not implemented/activated. Do not use the legacy --live mode concurrently.', file=sys.stderr)
        return 2
    if a.check: return preflight()
    try: return asyncio.run(pilot(a))
    except (KeyboardInterrupt, EOFError):
        print('Stopped. No lead lock access.'); return 130
    except Exception as exc:
        print(f'ERROR: {exc}', file=sys.stderr); return 1


if __name__ == '__main__': sys.exit(main())
