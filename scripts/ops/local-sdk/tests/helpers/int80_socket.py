"""Executes the 32-bit i386 system call socket(AF_VSOCK, SOCK_STREAM, 0) through `int 0x80` from 64-bit code (no 32-bit libraries needed). x86_64 only.
Prints the raw return value (a negative errno or a descriptor). Under the seccomp filter the architecture check must KILL this process (SIGSYS) before it prints."""
import ctypes, mmap, sys
code = bytes([0x53, 0xB8, 0x67, 0x01, 0, 0, 0xBB, 0x28, 0, 0, 0, 0xB9, 0x01, 0, 0, 0, 0x31, 0xD2, 0xCD, 0x80, 0x5B, 0xC3])   # push rbx; eax=359 (socketcall-free i386 socket); ebx=40; ecx=1; edx=0; int 0x80; pop rbx; ret
m = mmap.mmap(-1, 4096, prot=mmap.PROT_READ | mmap.PROT_WRITE | mmap.PROT_EXEC)
m.write(code)
f = ctypes.CFUNCTYPE(ctypes.c_int)(ctypes.addressof(ctypes.c_char.from_buffer(m)))
print(f(), flush=True)
