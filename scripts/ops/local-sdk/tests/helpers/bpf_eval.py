"""Evaluates the classic-BPF program built by pg-boundary/seccomp-exec.py against synthetic seccomp_data records, WITHOUT installing it (R4-L2).
usage: python3 -I bpf_eval.py <path-to-seccomp-exec.py>   (cases as JSON on stdin: [[arch, nr, arg0], ...]; prints the list of actions)"""
import json, struct, sys

src = open(sys.argv[1]).read()
ns = {}
exec(compile(src[:src.index('libc = ctypes.CDLL')], 'seccomp-exec-prefix', 'exec'), ns)        # builds prog/AUDIT/NR/... and stops before any syscall
prog = [struct.unpack('HBBI', i) for i in ns['prog']]
NAMES = {0x7fff0000: 'ALLOW', 0x80000000: 'KILL'}

def run(arch, nr, arg0):
    data = struct.pack('<IIQ', nr, arch, 0) + struct.pack('<QQQQQQ', arg0, 0, 0, 0, 0, 0)     # seccomp_data: nr@0 arch@4 ip@8 args@16
    a, pc = 0, 0
    while True:
        code, jt, jf, k = prog[pc]; pc += 1
        if code == 0x20: a = struct.unpack_from('<I', data, k)[0]
        elif code == 0x54: a &= k
        elif code == 0x15: pc += jt if a == k else jf
        elif code == 0x35: pc += jt if a >= k else jf
        elif code == 0x06:
            if k in NAMES: return NAMES[k]
            return 'ERRNO%d' % (k & 0xffff) if (k & 0xffff0000) == 0x00050000 else hex(k)
        else: raise SystemExit('unexpected opcode %#x' % code)

print(json.dumps({'audit': ns['AUDIT'], 'nr': {k: ns[k] for k in ('NR_SOCKET', 'NR_SOCKETPAIR')}, 'names': ns['NR'],
                  'out': [run(*c) for c in json.load(sys.stdin)]}))
