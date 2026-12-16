#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int main(int argc, char** argv) {
    if (argc < 3) {
        fprintf(stderr, "usage: inject.exe <pid> <dllPath>\n// inject.exe <pid> <dllPath>
// Injects a DLL into a 64-bit process via CreateRemoteThread(LoadLibraryA).
