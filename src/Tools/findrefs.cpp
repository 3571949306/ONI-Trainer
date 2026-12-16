#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <unordered_map>
#include <vector>
struct Region{SIZE_T base,size;};
static std::vector<Region> regions(HANDLE h){
 std::vector<Region> o; SIZE_T a=0; const SIZE_T MAX=(SIZE_T)0x7FFFFFFFFFFFULL; MEMORY_BASIC_INFORMATION m;
 while(a<MAX&&VirtualQueryEx(h,(LPCVOID)a,&m,sizeof(m))==sizeof(m)){
  if(m.State==MEM_COMMIT&&(m.Protect==PAGE_READWRITE||m.Protect==PAGE_EXECUTE_READWRITE)) o.push_back({(SIZE_T)m.BaseAddress,m.RegionSize});
  SIZE_T n=(SIZE_T)m.BaseAddress+m.RegionSize; if(n<=a)break; a=n;
 } return o;
}
int main(int ac,char**av){
 if(ac<3){printf("usage: findrefs <pid> <targetFile>\n// findrefs.exe <pid> <targetFile> — find 8-byte pointers whose value equals any target address
// targetFile: one hex address per line
