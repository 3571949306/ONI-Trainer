#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <vector>
struct Snap { SIZE_T base, size; unsigned char* data; };
static std::vector<Snap> snaps;
static HANDLE h;
static SIZE_T maxSize;
static void capture(){
    for(auto&s:snaps) delete[] s.data;
    snaps.clear();
    SIZE_T a=0; const SIZE_T MAX=(SIZE_T)0x7FFFFFFFFFFFULL; MEMORY_BASIC_INFORMATION m;
    while(a<MAX&&VirtualQueryEx(h,(LPCVOID)a,&m,sizeof(m))==sizeof(m)){
        if(m.State==MEM_COMMIT&&(m.Protect==PAGE_READWRITE||m.Protect==PAGE_EXECUTE_READWRITE)&&m.RegionSize<=maxSize&&m.RegionSize>=16){
            unsigned char* d=new unsigned char[m.RegionSize]; SIZE_T got=0;
            if(ReadProcessMemory(h,(LPCVOID)m.BaseAddress,d,m.RegionSize,&got)&&got==m.RegionSize){
                snaps.push_back({(SIZE_T)m.BaseAddress,m.RegionSize,d});
            } else delete[] d;
        }
        SIZE_T n=(SIZE_T)m.BaseAddress+m.RegionSize; if(n<=a)break; a=n;
    }
    fprintf(stderr,"captured %zu regions\n// diffscan.exe <pid> <maxRegionSize> <triggerFile>
// Snapshot small RW regions, wait for trigger, snapshot again, print changed bytes.
