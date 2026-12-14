"""Minimal fake of claude_agent_sdk for the real-pty end-to-end tests (no network, no model). Each query takes FAKE_TURN_S seconds,
records the prompt in FAKE_LOG, emits text, a tool request, three identical failing tool results and a ResultMessage."""
import asyncio, os, time

class HookMatcher:
    def __init__(self, hooks, timeout=10): self.hooks = hooks
class ClaudeAgentOptions:
    def __init__(self, **kw): self.kw = kw
class TextBlock:
    def __init__(self, text): self.text = text
class ToolUseBlock:
    def __init__(self, name='Bash', input=None): self.name = name; self.input = input or {'command': 'git push'}
class ToolResultBlock:
    def __init__(self, content, is_error=True): self.content = content; self.is_error = is_error
class AssistantMessage:
    def __init__(self, content): self.content = content
class UserMessage:
    def __init__(self, content): self.content = content
class ResultMessage:
    def __init__(self, subtype, is_error, session_id, cost, usage=None):
        self.subtype = subtype; self.is_error = is_error; self.session_id = session_id; self.total_cost_usd = cost; self.usage = usage or {}
class ClaudeSDKClient:
    def __init__(self, options):
        self.options = options; self.last = ''
        with open(os.environ['FAKE_LOG'], 'a') as f: f.write('OPTIONS resume=%s\n' % options.kw.get('resume'))
    async def __aenter__(self): return self
    async def __aexit__(self, *a): return False
    async def query(self, prompt):
        self.last = prompt
        with open(os.environ['FAKE_LOG'], 'a') as f: f.write('PROMPT ' + prompt.replace('\n', '\\n') + '\n')
    async def receive_response(self):
        await asyncio.sleep(float(os.environ.get('FAKE_TURN_S', '1.5')))
        yield AssistantMessage([TextBlock('answered: ' + self.last[:30]), ToolUseBlock()])
        yield UserMessage([ToolResultBlock('refused: git push is not allowed') for _ in range(3)])
        yield ResultMessage('success', False, '123e4567-e89b-12d3-a456-426614174000', 0.1, {'input_tokens': 1, 'output_tokens': 1})
    async def interrupt(self): pass
