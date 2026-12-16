#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <vector>
#include <unordered_set>
struct Region{SIZE_T base,size;};
static std::vector<Region> regions(HANDLE h,bool rw){
 std::vector<Region> o; SIZE_T a=0; const SIZE_T MAX=(SIZE_T)0x7FFFFFFFFFFFULL; MEMORY_BASIC_INFORMATION m;
 while(a<MAX&&VirtualQueryEx(h,(LPCVOID)a,&m,sizeof(m))==sizeof(m)){
  if(m.State==MEM_COMMIT&&(!rw||m.Protect==PAGE_READWRITE||m.Protect==PAGE_EXECUTE_READWRITE))
   o.push_back({(SIZE_T)m.BaseAddress,m.RegionSize});
  SIZE_T n=(SIZE_T)m.BaseAddress+m.RegionSize; if(n<=a)break; a=n;
 } return o;
}
static unsigned char* BUF;
static std::vector<SIZE_T> find_str(HANDLE h,const char* s){
 std::vector<SIZE_T> r; int n=(int)strlen(s)+1;
 for(auto&g:regions(h,false)){
  SIZE_T off=0; while(off<g.size){
   SIZE_T ch=g.size-off; if(ch>0x400000)ch=0x400000; SIZE_T got=0;
   if(ReadProcessMemory(h,(LPCVOID)(g.base+off),BUF,ch,&got)&&got)
    for(SIZE_T i=0;i+n<=got;i++) if(!memcmp(BUF+i,s,n)) r.push_back(g.base+off+i);
   off+=ch;
  }
 } return r;
}
static std::vector<std::pair<SIZE_T,SIZE_T>> find_ptr(HANDLE h,const std::unordered_set<SIZE_T>& T){
 std::vector<std::pair<SIZE_T,SIZE_T>> r;
 for(auto&g:regions(h,true)){
  SIZE_T off=0; while(off<g.size){
   SIZE_T ch=g.size-off; if(ch>0x400000)ch=0x400000; ch&=~7; SIZE_T got=0;
   if(ReadProcessMemory(h,(LPCVOID)(g.base+off),BUF,ch,&got)&&got){
    SIZE_T* w=(SIZE_T*)BUF;
    for(SIZE_T i=0;i<got/8;i++){auto it=T.find(w[i]); if(it!=T.end()) r.push_back({g.base+off+i*8,w[i]});}
   }
   off+=ch;
  }
 } return r;
}
int main(int ac,char**av){
 if(ac<3){printf("usage: findobj2 <pid> <ClassName>\n// findobj2.exe <pid> <ClassName>
// Uses exact MonoClass layout: name ptr at +0x58; MonoVTable.klass at +0; MonoObject.vtable at +0.
