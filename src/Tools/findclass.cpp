#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <vector>
#include <unordered_set>
#include <unordered_map>

struct Region { SIZE_T base, size; DWORD protect; };
static std::vector<Region> regions(HANDLE h, bool writableOnly) {
    std::vector<Region> out;
    SYSTEM_INFO si; GetSystemInfo(&si);
    SIZE_T addr = 0; const SIZE_T MAX = (SIZE_T)0x7FFFFFFFFFFFULL;
    MEMORY_BASIC_INFORMATION mbi;
    while (addr < MAX && VirtualQueryEx(h, (LPCVOID)addr, &mbi, sizeof(mbi)) == sizeof(mbi)) {
        if (mbi.State == MEM_COMMIT) {
            bool rw = (mbi.Protect == PAGE_READWRITE || mbi.Protect == (PAGE_READWRITE|PAGE_GUARD) || mbi.Protect == PAGE_EXECUTE_READWRITE);
            if (!writableOnly || rw) out.push_back({(SIZE_T)mbi.BaseAddress, mbi.RegionSize, mbi.Protect});
        }
        SIZE_T nxt = (SIZE_T)mbi.BaseAddress + mbi.RegionSize;
        if (nxt <= addr) break; addr = nxt;
    }
    return out;
}

static unsigned char* g_buf = 0;
static void ensure_buf(){ if(!g_buf) g_buf=(unsigned char*)VirtualAlloc(0,0x200000,MEM_COMMIT,PAGE_READWRITE); }

static std::vector<SIZE_T> find_string(HANDLE h, const char* needle) {
    ensure_buf();
    int n = (int)strlen(needle)+1;
    std::vector<SIZE_T> res;
    auto rs = regions(h, false);
    for (auto& r : rs) {
        SIZE_T off=0;
        while(off<r.size){
            SIZE_T chunk=r.size-off; if(chunk>0x200000) chunk=0x200000;
            SIZE_T got=0;
            if(ReadProcessMemory(h,(LPCVOID)(r.base+off),g_buf,chunk,&got)&&got){
                for(SIZE_T i=0;i+n<=got;i++) if(g_buf[i]==needle[0]&&memcmp(g_buf+i,needle,n)==0) res.push_back(r.base+off+i);
            }
            off+=chunk;
        }
    }
    return res;
}

static std::vector<SIZE_T> find_ptrs(HANDLE h, const std::unordered_set<SIZE_T>& targets, bool window=false) {
    ensure_buf();
    std::vector<SIZE_T> res;
    auto rs = regions(h, true);
    for (auto& r : rs) {
        SIZE_T off=0;
        while(off<r.size){
            SIZE_T chunk=r.size-off; if(chunk>0x200000) chunk=0x200000;
            chunk &= ~((SIZE_T)7);
            SIZE_T got=0;
            if(ReadProcessMemory(h,(LPCVOID)(r.base+off),g_buf,chunk,&got)&&got){
                for(SIZE_T i=0;i+8<=got;i+=8){
                    SIZE_T v=*(SIZE_T*)(g_buf+i);
                    if(targets.count(v)) res.push_back(v);
                }
            }
            off+=chunk;
            if(chunk==0) break;
        }
    }
    return res;
}

int main(int argc, char** argv){
    if(argc<3){ printf("usage: findclass <pid> <ClassName>\n// findclass.exe <pid> <ClassName>
// Locates Mono class -> vtable -> live object instances by scanning process memory.
