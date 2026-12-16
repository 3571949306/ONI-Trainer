#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <vector>
struct Region { SIZE_T base, size; };
static std::vector<Region> regions(HANDLE h){
    std::vector<Region> out; SIZE_T addr=0; const SIZE_T MAX=(SIZE_T)0x7FFFFFFFFFFFULL;
    MEMORY_BASIC_INFORMATION mbi;
    while(addr<MAX && VirtualQueryEx(h,(LPCVOID)addr,&mbi,sizeof(mbi))==sizeof(mbi)){
        if(mbi.State==MEM_COMMIT && (mbi.Protect==PAGE_READWRITE||mbi.Protect==PAGE_EXECUTE_READWRITE))
            out.push_back({(SIZE_T)mbi.BaseAddress,mbi.RegionSize});
        SIZE_T nxt=(SIZE_T)mbi.BaseAddress+mbi.RegionSize;
        if(nxt<=addr) break; addr=nxt;
    }
    return out;
}
int main(int argc,char**argv){
    if(argc<2){printf("usage: findgrid2 <pid>\n// findgrid2.exe <pid> — locate ONI Grid arrays (ushort elementIdx, float mass)
