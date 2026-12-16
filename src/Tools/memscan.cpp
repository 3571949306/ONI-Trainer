#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <vector>

struct Match { SIZE_T addr; };

static bool open_process(DWORD pid, HANDLE& h) {
    h = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION, FALSE, pid);
    if (!h) h = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, FALSE, pid);
    return h != 0;
}

static void scan_bytes(HANDLE h, const unsigned char* pat, int n, bool align4) {
    SYSTEM_INFO si; GetSystemInfo(&si);
    SIZE_T addr = 0;
    const SIZE_T MAX = (SIZE_T)0x7FFFFFFFFFFFULL;
    MEMORY_BASIC_INFORMATION mbi;
    unsigned char* buf = (unsigned char*)VirtualAlloc(0, 0x100000, MEM_COMMIT, PAGE_READWRITE);
    int scanned = 0;
    while (addr < MAX && VirtualQueryEx(h, (LPCVOID)addr, &mbi, sizeof(mbi)) == sizeof(mbi)) {
        SIZE_T size = mbi.RegionSize;
        if (mbi.State == MEM_COMMIT && (mbi.Protect == PAGE_READWRITE || mbi.Protect == PAGE_READWRITE | PAGE_GUARD ||
            mbi.Protect == PAGE_EXECUTE_READWRITE || mbi.Protect == PAGE_WRITECOPY)) {
            SIZE_T off = 0;
            while (off < size) {
                SIZE_T chunk = size - off; if (chunk > 0x100000) chunk = 0x100000;
                SIZE_T got = 0;
                if (ReadProcessMemory(h, (LPCVOID)((SIZE_T)mbi.BaseAddress + off), buf, chunk, &got) && got) {
                    if (n == 4) {
                        unsigned int want; memcpy(&want, pat, 4);
                        const unsigned int* w = (const unsigned int*)buf;
                        SIZE_T words = got / 4;
                        for (SIZE_T i = 0; i < words; ++i) {
                            if (w[i] == want) printf("%016llx\n// memscan.exe — fast process memory scanner for ONI reverse engineering
// Usage:
//   memscan.exe <pid> find4 <hex_bytes>            scan 4-byte pattern (little endian bytes)
//   memscan.exe <pid> findf <float>                scan float value
//   memscan.exe <pid> findi <int>                  scan int value
//   memscan.exe <pid> read <addr> <len>            hexdump
//   memscan.exe <pid> write <addr> <hexbytes>      write bytes
//   memscan.exe <pid> info                         region summary
