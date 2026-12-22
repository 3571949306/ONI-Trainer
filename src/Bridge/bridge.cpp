// ONI-Trainer bridge — injected into OxygenNotIncluded.exe, uses Mono embedding API
// to drive the game by class/method/field NAME (no hardcoded memory offsets).
// Build: g++ -shared -static-libgcc -static-libstdc++ -Os bridge.cpp -o ONIBridge.dll
#include <windows.h>
#include <tlhelp32.h>
#include <stdint.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <wchar.h>
#include "ElementHashes.h"
#include "SkillIds.h"

// ---------------- minimal Mono type stubs ----------------
typedef struct _MonoObject { void* vtable; } MonoObject;
typedef struct _MonoClass MonoClass;
typedef struct _MonoMethod MonoMethod;
typedef struct _MonoField MonoField;
typedef struct _MonoString { void* vtable; } MonoString;
typedef struct _MonoDomain MonoDomain;
typedef struct _MonoImage MonoImage;
typedef struct _MonoAssembly MonoAssembly;
typedef struct _MonoVTable MonoVTable;
typedef struct _MonoType MonoType;
// MonoArray stub (layout: vtable@0, bounds@8?, length@24, data@32)
typedef struct _MonoArray { void* vtable; } MonoArray;

// ---------------- mono API function pointers ----------------
static MonoDomain* (*m_domain_get)(void);
static MonoDomain* (*m_root_domain)(void);
static void (*m_thread_attach)(MonoDomain*);
static MonoAssembly* (*m_domain_assembly_open)(MonoDomain*, const char*);
static void (*m_domain_assembly_foreach)(MonoDomain*, void(*)(MonoAssembly*, void*), void*);
static MonoImage* (*m_assembly_get_image)(MonoAssembly*);
static const char* (*m_image_get_name)(MonoImage*);
static MonoClass* (*m_class_from_name)(MonoImage*, const char*, const char*);
static MonoType* (*m_class_get_type)(MonoClass*);
static MonoMethod* (*m_class_get_method_from_name)(MonoClass*, const char*, int);
static MonoField* (*m_class_get_field_from_name)(MonoClass*, const char*);
static MonoObject* (*m_object_new)(MonoDomain*, MonoClass*);
static void* (*m_compile_method)(MonoMethod*);
static MonoObject* (*m_runtime_invoke)(MonoMethod*, void*, void**, MonoObject**);
static MonoObject* (*m_runtime_invoke_array)(MonoMethod*, void*, MonoArray*, MonoObject**);
static void (*m_field_get_value)(MonoObject*, MonoField*, void*);
static void (*m_field_set_value)(MonoObject*, MonoField*, void*);
static MonoObject* (*m_value_box)(MonoDomain*, MonoClass*, void*);
static void* (*m_object_unbox)(MonoObject*);
static char* (*m_array_addr_with_size)(void*, int, uintptr_t);
static uintptr_t (*m_array_length)(void*);
static void* (*m_array_new)(MonoDomain*, MonoClass*, uintptr_t);
static MonoString* (*m_string_new)(MonoDomain*, const char*);
static MonoImage* (*m_image_loaded)(const char*);
static void (*m_assembly_foreach)(void(*)(MonoAssembly*, void*), void*);
static MonoImage* (*m_get_corlib)(void);
static void (*m_gc_walk_heap)(int, void(*)(MonoObject*, MonoClass*, uintptr_t, uintptr_t, uintptr_t*, void*), void*);
static MonoObject* (*m_type_get_object)(MonoDomain*, MonoType*);
static MonoClass* (*m_object_get_class)(MonoObject*);
static uint32_t (*m_field_get_offset)(MonoField*);
static const char* (*m_field_get_name)(MonoField*);
static const char* (*m_class_get_name)(MonoClass*);
static const char* (*m_class_get_namespace)(MonoClass*);
static MonoClass* (*m_class_get_parent)(MonoClass*);
static MonoMethod* (*m_class_get_methods)(MonoClass*, void**);
static const char* (*m_method_get_name)(MonoMethod*);
static MonoVTable* (*m_class_vtable)(MonoDomain*, MonoClass*);
static void* (*m_vtable_static_data)(MonoVTable*);
static int32_t (*m_class_instance_size)(MonoClass*);

// ---------------- globals ----------------
static MonoDomain* g_domain;
static MonoImage* g_image_game;    // Assembly-CSharp.dll
static MonoImage* g_image_core;    // UnityEngine.CoreModule.dll
static MonoImage* g_image_corlib;  // mscorlib.dll
static int g_ready;
static int g_resolved;
static int g_attached;
static int g_runtime_mode; // 0 = unknown, 1 = Mono, 2 = CoreCLR
static wchar_t g_logpath[512];

// ---------------- logging ----------------
static void logf(const char* fmt, ...) {
    if (!g_logpath[0]) {
        HMODULE self = 0;
        GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCSTR)(uintptr_t)logf, &self);
        wchar_t mod[512];
        mod[0] = 0;
        GetModuleFileNameW(self, mod, 512);
        wchar_t* slash = wcsrchr(mod, L'\\');
        if (slash) {
            wcsncpy(g_logpath, mod, 511);
            g_logpath[511] = 0;
            wchar_t* p = wcsrchr(g_logpath, L'\\');
            if (p) wcscpy(p + 1, L"bridge.log");
        } else {
            wcscpy(g_logpath, L"bridge.log");
        }
    }
    char msg[2048];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(msg, sizeof(msg), fmt, ap);
    va_end(ap);
    char line[2300];
    snprintf(line, sizeof(line), "[%lu] %s\n", (unsigned long)GetTickCount(), msg);
    FILE* f = _wfopen(g_logpath, L"a");
    if (f) { fputs(line, f); fclose(f); }
    OutputDebugStringA(line);
}

// ---------------- mono resolution ----------------
static HMODULE g_mono_mod;

static void* get_export(HMODULE h, const char* name) {
    return (void*)GetProcAddress(h, name);
}

static void resolve_mono() {
    if (g_resolved) return;
    HMODULE m = GetModuleHandleA("mono-2.0-bdwgc.dll");
    if (!m) { logf("resolve_mono: missing exports"); return; }
    g_mono_mod = m;
#define REQ(fn, sym) fn = (typeof(fn))get_export(m, sym)
    REQ(m_domain_get, "mono_domain_get");
    REQ(m_root_domain, "mono_get_root_domain");
    REQ(m_thread_attach, "mono_thread_attach");
    REQ(m_domain_assembly_open, "mono_domain_assembly_open");
    REQ(m_domain_assembly_foreach, "mono_domain_assembly_foreach");
    REQ(m_assembly_get_image, "mono_assembly_get_image");
    REQ(m_image_get_name, "mono_image_get_name");
    REQ(m_class_from_name, "mono_class_from_name");
    REQ(m_class_get_type, "mono_class_get_type");
    REQ(m_class_get_method_from_name, "mono_class_get_method_from_name");
    REQ(m_class_get_field_from_name, "mono_class_get_field_from_name");
    REQ(m_object_new, "mono_object_new");
    REQ(m_compile_method, "mono_compile_method");
    REQ(m_runtime_invoke, "mono_runtime_invoke");
    REQ(m_runtime_invoke_array, "mono_runtime_invoke_array");
    REQ(m_field_get_value, "mono_field_get_value");
    REQ(m_field_set_value, "mono_field_set_value");
    REQ(m_value_box, "mono_value_box");
    REQ(m_object_unbox, "mono_object_unbox");
    REQ(m_array_addr_with_size, "mono_array_addr_with_size");
    REQ(m_array_length, "mono_array_length");
    REQ(m_array_new, "mono_array_new");
    REQ(m_string_new, "mono_string_new");
    REQ(m_image_loaded, "mono_image_loaded");
    REQ(m_assembly_foreach, "mono_assembly_foreach");
    REQ(m_get_corlib, "mono_get_corlib");
    REQ(m_gc_walk_heap, "mono_gc_walk_heap");
    REQ(m_type_get_object, "mono_type_get_object");
    REQ(m_object_get_class, "mono_object_get_class");
    REQ(m_field_get_offset, "mono_field_get_offset");
    REQ(m_field_get_name, "mono_field_get_name");
    REQ(m_class_get_name, "mono_class_get_name");
    REQ(m_class_get_namespace, "mono_class_get_namespace");
    REQ(m_class_get_parent, "mono_class_get_parent");
    REQ(m_class_get_methods, "mono_class_get_methods");
    REQ(m_method_get_name, "mono_method_get_name");
    REQ(m_class_vtable, "mono_class_vtable");
    REQ(m_vtable_static_data, "mono_vtable_get_static_field_data");
    REQ(m_class_instance_size, "mono_class_instance_size");
#undef REQ
    g_resolved = 1;
}

// ---------------- CoreCLR (OniMoono / .NET 10) bootstrap ----------------
typedef int32_t (__stdcall *get_clr_runtime_host_fn_t)(const GUID* riid, void** ppUnk);
typedef int32_t (__cdecl *coreclr_create_delegate_fn_t)(
    void* hostHandle,
    unsigned int domainId,
    const char* entryPointAssemblyName,
    const char* entryPointTypeName,
    const char* entryPointMethodName,
    void** delegate);

typedef int (__stdcall *load_assembly_fn_t)(
    const wchar_t* assembly_path,
    void* load_context,
    void* reserved);
typedef int (__stdcall *get_function_pointer_fn_t)(
    const wchar_t* type_name,
    const wchar_t* method_name,
    const wchar_t* delegate_type_name,
    void* load_context,
    void* reserved,
    void** delegate);
typedef int (__stdcall *load_assembly_and_get_fp_fn_t)(
    const wchar_t* assembly_path,
    const wchar_t* type_name,
    const wchar_t* method_name,
    const wchar_t* delegate_type_name,
    void* reserved,
    void** delegate);
typedef int (__stdcall *component_entry_point_fn_t)(void* arg, int32_t arg_size_in_bytes);

typedef struct _CoreClrCallArgs {
    const char* cmd_utf8;
    char* out_utf8;
    int32_t out_cap;
} CoreClrCallArgs;

// {64F6D366-D7C2-4F1F-B4B2-E8160CAC43AF}
static const GUID kIID_ICLRRuntimeHost4 = {
    0x64F6D366, 0xD7C2, 0x4F1F, { 0xB4, 0xB2, 0xE8, 0x16, 0x0C, 0xAC, 0x43, 0xAF }
};
// {712AB73F-2C22-4807-AD7E-F501D7B72C2D}
static const GUID kIID_ICLRRuntimeHost2 = {
    0x712AB73F, 0x2C22, 0x4807, { 0xAD, 0x7E, 0xF5, 0x01, 0xD7, 0xB7, 0x2C, 0x2D }
};

static int g_coreclr_ready = 0;
static void* g_clr_host = 0;
static int32_t g_coreclr_last_err = 0;
static load_assembly_fn_t g_fn_load_asm = 0;
static get_function_pointer_fn_t g_fn_get_fp = 0;
static load_assembly_and_get_fp_fn_t g_fn_load_asm_and_fp = 0;
static component_entry_point_fn_t g_coreclr_dispatch = 0;
static char g_coreclr_helper_path[1024] = {0};

static void init_coreclr() {
    if (g_coreclr_ready) return;
    HMODULE hClr = GetModuleHandleW(L"coreclr.dll");
    if (!hClr) return;

    get_clr_runtime_host_fn_t getHost = (get_clr_runtime_host_fn_t)GetProcAddress(hClr, "GetCLRRuntimeHost");
    coreclr_create_delegate_fn_t createDel = (coreclr_create_delegate_fn_t)GetProcAddress(hClr, "coreclr_create_delegate");
    if (!getHost || !createDel) {
        if (g_coreclr_last_err != -1) {
            g_coreclr_last_err = -1;
            logf("init_coreclr: missing coreclr exports getHost=%p createDel=%p", getHost, createDel);
        }
        return;
    }

    if (!g_clr_host) {
        void* host = 0;
        int32_t hrHost = getHost(&kIID_ICLRRuntimeHost4, &host);
        if (hrHost < 0 || !host) {
            host = 0;
            hrHost = getHost(&kIID_ICLRRuntimeHost2, &host);
        }
        if (hrHost < 0 || !host) {
            if (g_coreclr_last_err != hrHost) {
                g_coreclr_last_err = hrHost;
                logf("init_coreclr: GetCLRRuntimeHost failed hr=0x%08x", (unsigned)hrHost);
            }
            return;
        }
        g_clr_host = host;
        logf("init_coreclr: acquired ICLRRuntimeHost=%p", g_clr_host);
    }

    static const char* kAsm = "System.Private.CoreLib";
    static const char* kType = "Internal.Runtime.InteropServices.ComponentActivator";
    void* dLoad = 0;
    void* dGetFp = 0;
    void* dLoadAndFp = 0;
    int32_t hrLoad = createDel(g_clr_host, 1, kAsm, kType, "LoadAssembly", &dLoad);
    int32_t hrFp = createDel(g_clr_host, 1, kAsm, kType, "GetFunctionPointer", &dGetFp);
    int32_t hrComb = createDel(g_clr_host, 1, kAsm, kType, "LoadAssemblyAndGetFunctionPointer", &dLoadAndFp);

    g_fn_load_asm = (hrLoad >= 0 && dLoad) ? (load_assembly_fn_t)dLoad : 0;
    g_fn_get_fp = (hrFp >= 0 && dGetFp) ? (get_function_pointer_fn_t)dGetFp : 0;
    g_fn_load_asm_and_fp = (hrComb >= 0 && dLoadAndFp) ? (load_assembly_and_get_fp_fn_t)dLoadAndFp : 0;

    if ((g_fn_load_asm && g_fn_get_fp) || g_fn_load_asm_and_fp) {
        g_coreclr_ready = 1;
        g_coreclr_last_err = 0;
        logf("init_coreclr: delegates ready load=%p(0x%08x) fp=%p(0x%08x) load_fp=%p(0x%08x)",
             g_fn_load_asm, (unsigned)hrLoad, g_fn_get_fp, (unsigned)hrFp, g_fn_load_asm_and_fp, (unsigned)hrComb);
    } else {
        int32_t errTag = hrLoad < 0 ? hrLoad : (hrFp < 0 ? hrFp : hrComb);
        if (g_coreclr_last_err != errTag) {
            g_coreclr_last_err = errTag;
            logf("init_coreclr: create_delegate incomplete load=0x%08x fp=0x%08x load_fp=0x%08x",
                 (unsigned)hrLoad, (unsigned)hrFp, (unsigned)hrComb);
        }
    }
}

static int coreclr_call(const char* cmd, char* out, int outsz) {
    if (!out || outsz <= 0) return -1;
    if (!g_coreclr_dispatch) {
        snprintf(out, outsz, "ERR no-helper");
        return -1;
    }
    out[0] = 0;
    CoreClrCallArgs a;
    a.cmd_utf8 = cmd ? cmd : "";
    a.out_utf8 = out;
    a.out_cap = (int32_t)outsz;
    g_coreclr_dispatch(&a, (int32_t)sizeof(a));
    if (!out[0]) snprintf(out, outsz, "ERR empty-coreclr-ret");
    return 0;
}

static void coreclr_load_helper(const char* arg, char* out, int outsz) {
    if (!g_coreclr_ready) init_coreclr();
    if (!g_coreclr_ready) { snprintf(out, outsz, "ERR not-ready"); return; }

    char pathBuf[1024];
    char asmName[256];
    pathBuf[0] = 0;
    asmName[0] = 0;
    const char* bar = strchr(arg, '|');
    if (bar) {
        size_t plen = (size_t)(bar - arg);
        if (plen >= sizeof(pathBuf)) plen = sizeof(pathBuf) - 1;
        memcpy(pathBuf, arg, plen);
        pathBuf[plen] = 0;
        strncpy(asmName, bar + 1, sizeof(asmName) - 1);
        asmName[sizeof(asmName) - 1] = 0;
    } else {
        strncpy(pathBuf, arg, sizeof(pathBuf) - 1);
        pathBuf[sizeof(pathBuf) - 1] = 0;
        const char* base = strrchr(pathBuf, '\\');
        base = base ? (base + 1) : pathBuf;
        strncpy(asmName, base, sizeof(asmName) - 1);
        asmName[sizeof(asmName) - 1] = 0;
        char* dot = strrchr(asmName, '.');
        if (dot && !_stricmp(dot, ".dll")) *dot = 0;
    }

    if (!pathBuf[0] || !asmName[0]) { snprintf(out, outsz, "ERR args"); return; }
    if (g_coreclr_dispatch && !_stricmp(g_coreclr_helper_path, pathBuf)) {
        snprintf(out, outsz, "OK loaded");
        return;
    }

    wchar_t pathW[1024], fullPathW[1024], asmW[256], typeW[512];
    if (MultiByteToWideChar(CP_UTF8, 0, pathBuf, -1, pathW, 1024) <= 0) {
        snprintf(out, outsz, "ERR bad-path");
        return;
    }
    DWORD fullLen = GetFullPathNameW(pathW, 1024, fullPathW, 0);
    if (fullLen == 0 || fullLen >= 1024) {
        wcsncpy(fullPathW, pathW, 1023);
        fullPathW[1023] = 0;
    }
    if (MultiByteToWideChar(CP_UTF8, 0, asmName, -1, asmW, 256) <= 0) {
        snprintf(out, outsz, "ERR bad-asm");
        return;
    }
    _snwprintf(typeW, 512, L"ONIPreviewHelper.Entry, %ls", asmW);
    typeW[511] = 0;

    void* fn = 0;
    int hr = -1;
    if (g_fn_load_asm && g_fn_get_fp) {
        hr = g_fn_load_asm(fullPathW, 0, 0);
        logf("coreclr load_assembly(%s) -> 0x%08x", pathBuf, (unsigned)hr);
        if (hr >= 0) {
            hr = g_fn_get_fp(typeW, L"CoreClrDispatchEntry", 0, 0, 0, &fn);
            logf("coreclr get_function_pointer(%s) -> 0x%08x fn=%p", asmName, (unsigned)hr, fn);
        }
    }
    if ((!fn || hr < 0) && g_fn_load_asm_and_fp) {
        hr = g_fn_load_asm_and_fp(fullPathW, typeW, L"CoreClrDispatchEntry", 0, 0, &fn);
        logf("coreclr load_assembly_and_get_fp(%s, %s) -> 0x%08x fn=%p", pathBuf, asmName, (unsigned)hr, fn);
    }
    if (hr < 0 || !fn) {
        snprintf(out, outsz, "ERR coreclr-load:0x%08x", (unsigned)hr);
        return;
    }

    g_coreclr_dispatch = (component_entry_point_fn_t)fn;
    strncpy(g_coreclr_helper_path, pathBuf, sizeof(g_coreclr_helper_path) - 1);
    g_coreclr_helper_path[sizeof(g_coreclr_helper_path) - 1] = 0;

    char initOut[512];
    coreclr_call("__CORECLR_INIT__", initOut, sizeof(initOut));
    logf("coreclr __CORECLR_INIT__ -> %s", initOut);
    if (!strncmp(initOut, "ERR", 3)) {
        snprintf(out, outsz, "%s", initOut);
        return;
    }
    snprintf(out, outsz, "OK loaded");
}

// ---------------- image lookup ----------------
static void log_assembly_cb(MonoAssembly* a, void* ud) {
    MonoImage* img = m_assembly_get_image ? m_assembly_get_image(a) : 0;
    const char* n = img && m_image_get_name ? m_image_get_name(img) : "?";
    logf("  asm: %s", n);
}

static bool image_name_equals(const char* name, const char* target) {
    if (!name || !name[0] || !target || !target[0]) return false;
    const char* s1 = strrchr(name, '\\');
    const char* s2 = strrchr(name, '/');
    const char* base = name;
    if (s1 && s1 + 1 > base) base = s1 + 1;
    if (s2 && s2 + 1 > base) base = s2 + 1;
    size_t tlen = strlen(target);
    if (_strnicmp(base, target, tlen) != 0) return false;
    const char* tail = base + tlen;
    return tail[0] == 0 || _stricmp(tail, ".dll") == 0;
}

static bool is_valid_game_image(MonoImage* img) {
    if (!img) return false;
    if (!m_class_from_name) return true;
    return m_class_from_name(img, "", "World") != 0;
}

static MonoImage* load_image_pair(const char* bare, const char* with_dll, bool require_world) {
    if (!m_image_loaded) return 0;
    MonoImage* img = m_image_loaded(bare);
    if (img && (!require_world || is_valid_game_image(img))) return img;
    img = m_image_loaded(with_dll);
    if (img && (!require_world || is_valid_game_image(img))) return img;
    return 0;
}

static void find_assembly_cb(MonoAssembly* a, void* ud) {
    MonoImage* img = m_assembly_get_image ? m_assembly_get_image(a) : 0;
    const char* n = img && m_image_get_name ? m_image_get_name(img) : "";
    if (!n[0]) return;
    if (!g_image_game && image_name_equals(n, "Assembly-CSharp")) {
        if (is_valid_game_image(img)) g_image_game = img;
    } else if (!g_image_core && image_name_equals(n, "UnityEngine.CoreModule")) {
        g_image_core = img;
    } else if (!g_image_corlib && image_name_equals(n, "mscorlib")) {
        g_image_corlib = img;
    }
}

static void find_images() {
    if (g_image_game && !is_valid_game_image(g_image_game)) {
        const char* bad = m_image_get_name ? m_image_get_name(g_image_game) : "?";
        logf("find_images: resetting invalid g_image_game=%p(%s)", g_image_game, bad ? bad : "?");
        g_image_game = 0;
    }
    if (g_image_game && g_image_core && g_image_corlib) return;
    if (m_image_loaded) {
        if (!g_image_game) g_image_game = load_image_pair("Assembly-CSharp", "Assembly-CSharp.dll", true);
        if (!g_image_core) g_image_core = load_image_pair("UnityEngine.CoreModule", "UnityEngine.CoreModule.dll", false);
        if (!g_image_corlib) g_image_corlib = load_image_pair("mscorlib", "mscorlib.dll", false);
    }
    if (g_image_game && g_image_core && g_image_corlib) return;
    if (m_assembly_foreach) m_assembly_foreach(find_assembly_cb, 0);
    else if (m_domain_assembly_foreach && g_domain) m_domain_assembly_foreach(g_domain, find_assembly_cb, 0);
    if (!(g_image_game && g_image_core && g_image_corlib)) {
        static int s_asm_dump_count = 0;
        if (s_asm_dump_count++ < 2) {
            logf("image lookup failed, listing assemblies:");
            if (m_assembly_foreach) m_assembly_foreach(log_assembly_cb, 0);
        }
    }
}

static void init() {
    logf("init: begin");
    resolve_mono();
    if (!g_resolved) return;
    if (!m_domain_get || !m_root_domain || !m_thread_attach) return;
    g_domain = m_domain_get();
    if (!g_domain) g_domain = m_root_domain();
    if (!g_domain) { logf("no domain"); return; }
    if (!g_attached) {
        logf("init: domain=%p attaching", g_domain);
        m_thread_attach(g_domain);
        g_attached = 1;
    }
    find_images();
    const char* gn = (g_image_game && m_image_get_name) ? m_image_get_name(g_image_game) : "-";
    const char* cn = (g_image_core && m_image_get_name) ? m_image_get_name(g_image_core) : "-";
    const char* mn = (g_image_corlib && m_image_get_name) ? m_image_get_name(g_image_corlib) : "-";
    logf("images: game=%p(%s) core=%p(%s) corlib=%p(%s) ready=%d",
         g_image_game, gn ? gn : "-",
         g_image_core, cn ? cn : "-",
         g_image_corlib, mn ? mn : "-",
         g_image_game && g_image_core && g_image_corlib);
    g_ready = (g_image_game && g_image_core && g_image_corlib) ? 1 : 0;
}

// ---------------- helpers ----------------
static MonoClass* cls(const char* ns, const char* name) {
    if (!g_image_game || !m_class_from_name) return 0;
    return m_class_from_name(g_image_game, ns, name);
}

// Resolve a class whose full name may use dotted namespace form ("TUNING.SKILLS"
// -> ns "TUNING", name "SKILLS"; "MinionResume" -> ns "", name "MinionResume").
static MonoClass* cls_dotted(const char* full) {
    const char* dot = strrchr(full, '.');
    if (dot) {
        char ns[96], nm[96];
        int n = (int)(dot - full);
        if (n >= 96) n = 95;
        memcpy(ns, full, n); ns[n] = 0;
        strncpy(nm, dot + 1, 95); nm[95] = 0;
        return cls(ns, nm);
    }
    return cls("", full);
}

static MonoMethod* m_class_get_method(MonoClass* c, const char* name, int args) {
    return (c && m_class_get_method_from_name) ? m_class_get_method_from_name(c, name, args) : 0;
}

static MonoField* m_class_get_field(MonoClass* c, const char* name) {
    return (c && m_class_get_field_from_name) ? m_class_get_field_from_name(c, name) : 0;
}

static MonoObject* box_int(int v) {
    MonoClass* ic = m_get_corlib ? m_class_from_name(m_get_corlib(), "System", "Int32") : 0;
    if (!ic || !m_value_box) return 0;
    return m_value_box(g_domain, ic, &v);
}

static MonoObject* box_float(float v) {
    MonoClass* fc = m_get_corlib ? m_class_from_name(m_get_corlib(), "System", "Single") : 0;
    if (!fc || !m_value_box) return 0;
    return m_value_box(g_domain, fc, &v);
}

static int unbox_i(MonoObject* o) {
    return (o && m_object_unbox) ? *(int*)m_object_unbox(o) : 0;
}

static MonoObject* invoke_boxed(MonoMethod* m, MonoObject* self, MonoObject** args, int n, MonoObject** exc) {
    if (!m || !m_runtime_invoke) return 0;
    if (exc) *exc = 0;
    return m_runtime_invoke(m, self, (void**)args, exc);
}

static void copy_mono_string(MonoString* s, char* out, int outsz) {
    if (!s || !out || outsz <= 0) return;
    int len = *(int*)((char*)s + 16);   // MonoString: vtable@0, length@16, utf16@20
    if (len <= 0) { out[0] = 0; return; }
    unsigned short* chars = (unsigned short*)((char*)s + 20);
    int n = WideCharToMultiByte(CP_UTF8, 0, (LPCWCH)chars, len, out, outsz - 1, 0, 0);
    if (n <= 0) { out[0] = 0; return; }
    out[n] = 0;
}

// Find a method by name up the inheritance chain (1-arg or N-arg overloads may live in a parent).
static MonoMethod* find_method_chain(MonoClass* c, const char* name, int args) {
    for (MonoClass* cur = c; cur && m_class_get_parent; cur = m_class_get_parent(cur)) {
        MonoMethod* m = m_class_get_method(cur, name, args);
        if (m) return m;
    }
    return 0;
}

// Find a field by name up the inheritance chain (e.g. ResourceSet<T>.resources, Resource.Id).
static MonoField* find_field_chain(MonoClass* c, const char* name) {
    for (MonoClass* cur = c; cur; cur = m_class_get_parent ? m_class_get_parent(cur) : 0) {
        MonoField* f = m_class_get_field(cur, name);
        if (f) return f;
    }
    return 0;
}

// "Id" field offset for a concrete object class. Never resolve the "Resource" class
// by name: in this game build it lives in Assembly-CSharp-firstpass.dll, so
// cls("", "Resource") always fails. Walking the instance's own inheritance chain
// (Tech -> Resource, Database.Skill -> Resource, ...) works across assemblies.
static int id_offset_for(MonoClass* c) {
    if (!c) return -1;
    MonoField* f = find_field_chain(c, "Id");
    return (f && m_field_get_offset) ? (int)m_field_get_offset(f) : -1;
}

static MonoObject* volatile g_game_inst = 0;

// World..cctor only sets World.DebugCellID = -1 (zero thread dependence),
// whereas Game..cctor captures Game.MainThread = Thread.CurrentThread!
// Never touch Game's static data/vtable from pipe_thread while World.Instance
// is null (main menu), or Game.MainThread will be poisoned for the entire
// game process and crash StandardChoreBase.CollectChores on every save load.
static MonoObject* world_instance() {
    MonoClass* wc = cls("", "World");
    MonoField* f = wc ? m_class_get_field(wc, "<Instance>k__BackingField") : 0;
    MonoVTable* vt = (wc && m_class_vtable) ? m_class_vtable(g_domain, wc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    return (sd && f) ? *(MonoObject**)((char*)sd + m_field_get_offset(f)) : 0;
}

static void ensure_game_main_thread() {
    MonoImage* corlib = m_get_corlib ? m_get_corlib() : g_image_corlib;
    MonoClass* tc = (corlib && m_class_from_name) ? m_class_from_name(corlib, "System.Threading", "Thread") : 0;
    MonoMethod* getCur = tc ? m_class_get_method(tc, "get_CurrentThread", 0) : 0;
    MonoClass* gc = cls("", "Game");
    MonoField* mtf = gc ? m_class_get_field(gc, "MainThread") : 0;
    if (!getCur || !mtf) return;
    MonoObject* exc = 0;
    MonoObject* cur = m_runtime_invoke(getCur, 0, 0, &exc);
    if (exc || !cur) return;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, gc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return;
    MonoObject** slot = (MonoObject**)((char*)sd + m_field_get_offset(mtf));
    if (*slot != cur) {
        logf("main: repaired Game.MainThread %p -> %p", *slot, cur);
        *slot = cur;
    }
}

static MonoObject* game_instance() {
    if (!g_game_inst && !world_instance()) return 0;
    MonoClass* gc = cls("", "Game");
    MonoField* f = gc ? m_class_get_field(gc, "<Instance>k__BackingField") : 0;
    MonoVTable* vt = (gc && m_class_vtable) ? m_class_vtable(g_domain, gc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (sd && f) {
        MonoObject* g = *(MonoObject**)((char*)sd + m_field_get_offset(f));
        if (!g) g_game_inst = 0;
        return g;
    }
    return g_game_inst;
}

static int trigger_game_event(int hash, MonoObject* data) {
    MonoObject* game = game_instance();
    if (!game) return -1;
    MonoClass* gc = m_object_get_class(game);
    MonoMethod* trigger = gc ? find_method_chain(gc, "Trigger", 2) : 0;
    if (!trigger) return -2;
    void* a[2] = { &hash, data };
    MonoObject* exc = 0;
    m_runtime_invoke(trigger, game, a, &exc);
    if (exc) {
        MonoClass* ec = m_object_get_class(exc);
        logf("trigger_game_event(%d): exc=%s", hash, (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
        return -3;
    }
    return 1;
}

// Legacy "Resource.Id" offset resolved by class name (kept as fallback only).
// In current builds Resource lives in Assembly-CSharp-firstpass, so this usually
// returns -1; callers should prefer id_offset_for()/id_offset_for_obj().
static int resource_id_offset() {
    static int cached = -2;
    if (cached != -2) return cached;
    MonoClass* rc = cls("", "Resource");
    MonoField* f = rc ? m_class_get_field(rc, "Id") : 0;
    cached = (f && m_field_get_offset) ? (int)m_field_get_offset(f) : -1;
    return cached;
}

// "Id" offset for a live object; falls back to the legacy class-name lookup.
static int id_offset_for_obj(MonoObject* obj) {
    if (!obj) return -1;
    int off = id_offset_for(m_object_get_class(obj));
    if (off < 0) off = resource_id_offset();
    return off;
}

// Db.Get().Skills (the skills ResourceSet). Db.Get is a 0-arg static method and
// Skills is a field directly on Db (U60 renamed Database -> Db).
static MonoObject* get_skills_db() {
    MonoClass* dbc = cls("", "Db");
    if (!dbc) { logf("sm: no Db class"); return 0; }
    MonoMethod* get = m_class_get_method(dbc, "Get", 0);
    if (!get) { logf("sm: no Db.Get"); return 0; }
    MonoObject* exc = 0;
    MonoObject* db = m_runtime_invoke(get, 0, 0, &exc);
    if (exc || !db) { logf("sm: Db.Get failed"); return 0; }
    MonoField* sf = m_class_get_field(dbc, "Skills");
    if (!sf) { logf("sm: no Skills field"); return 0; }
    return *(MonoObject**)((char*)db + m_field_get_offset(sf));
}

// Read a duplicant's model tag from MinionResume.identity -> MinionIdentity.model.
static void dupe_model(MonoObject* obj, char* out, int outsz) {
    if (!out || outsz <= 0) return;
    out[0] = 0;
    MonoClass* mc = cls("", "MinionResume");
    MonoClass* mic = cls("", "MinionIdentity");
    if (!mc || !mic) return;
    MonoField* if_ = m_class_get_field(mc, "identity");
    MonoField* mf = m_class_get_field(mic, "model");
    if (!if_ || !mf) return;
    MonoObject* ident = *(MonoObject**)((char*)obj + m_field_get_offset(if_));
    if (!ident) return;
    MonoObject* tag = *(MonoObject**)((char*)ident + m_field_get_offset(mf));
    if (!tag) return;
    // Tag.Name is a string property; use the Name field or ToString fallback via GetProperName-style copy.
    MonoClass* tagc = m_object_get_class(tag);
    if (!tagc) return;
    // Tag has a Name property backed by <Name>k__BackingField; try ToString() which yields the tag name.
    MonoMethod* tostr = find_method_chain(tagc, "ToString", 0);
    if (tostr) {
        MonoObject* exc = 0;
        MonoObject* r = m_runtime_invoke(tostr, tag, 0, &exc);
        if (r && !exc) copy_mono_string((MonoString*)r, out, outsz);
    }
    if (!out[0]) {
        MonoField* nf = m_class_get_field(tagc, "Name");
        if (!nf) nf = m_class_get_field(tagc, "<Name>k__BackingField");
        if (nf) copy_mono_string(*(MonoString**)((char*)tag + m_field_get_offset(nf)), out, outsz);
    }
}

// skill_registered: ResourceSet.Exists(string) -> bool
static int skill_registered(MonoObject* skillsDb, const char* id, char* why, int whysz) {
    if (why && whysz > 0) why[0] = 0;
    if (!skillsDb) { if (why) snprintf(why, whysz, "no-db"); return 0; }
    MonoClass* sc = m_object_get_class(skillsDb);
    if (!sc) { if (why) snprintf(why, whysz, "no-class"); return 0; }
    // ResourceSet.Exists(string) -> bool (the 1-arg Get overload is not guaranteed to take a string)
    MonoMethod* exists = 0;
    for (MonoClass* c = sc; c && !exists && m_class_get_parent; c = m_class_get_parent(c))
        exists = m_class_get_method(c, "Exists", 1);
    if (!exists) { if (why) snprintf(why, whysz, "no-exists"); return 0; }
    MonoString* s = m_string_new(g_domain, id);
    void* args[1];
    args[0] = s;
    MonoObject* exc = 0;
    MonoObject* r = m_runtime_invoke(exists, skillsDb, args, &exc);
    if (exc) {
        MonoClass* ec = m_object_get_class(exc);
        const char* en = (ec && m_class_get_name) ? m_class_get_name(ec) : "?";
        if (why) snprintf(why, whysz, "exc=%s", en);
        return 0;
    }
    int ok = (r && m_object_unbox && *(unsigned char*)m_object_unbox(r)) ? 1 : 0;
    if (why) snprintf(why, whysz, "%s", ok ? "ok" : "missing");
    return ok;
}

// ---------------- x86-64 instruction length decoder (prologue-safe) ----------------
static int modrm_len(const unsigned char* p) {
    unsigned char m = p[0];
    int mod = (m >> 6) & 3, rm = m & 7;
    int len = 1;
    if (mod != 3 && rm == 4) {
        unsigned char sib = p[1];
        len++;
        if (mod == 0 && (sib & 7) == 5) len += 4; // SIB base==5 -> disp32
    }
    if (mod == 1) len += 1;
    else if (mod == 2) len += 4;
    else if (mod == 0 && rm == 5) len += 4;
    return len;
}

static int insn_len(const unsigned char* p) {
    const unsigned char* s = p;
    int rex = 0;
    for (;;) {
        unsigned char b = *s;
        if (b == 0x66 || b == 0x67 || b == 0xF2 || b == 0xF3 ||
            b == 0x2E || b == 0x36 || b == 0x3E || b == 0x26 || b == 0x64 || b == 0x65) { ++s; continue; }
        if (b >= 0x40 && b <= 0x4F) { rex = b; ++s; continue; }
        break;
    }
    unsigned char op = *s++;
    int base = (int)(s - p);

    if (op == 0x0F) {
        unsigned char o2 = *s++;
        base++;
        if (o2 == 0x0F) { return base + 1; }   // 3-byte opcode map (rare in prologue)
        switch (o2) {
            case 0x80: case 0x81: case 0x82: case 0x83: case 0x84: case 0x85:
            case 0x86: case 0x87: case 0x88: case 0x89: case 0x8A: case 0x8B:
            case 0x8C: case 0x8D: case 0x8E: case 0x8F: case 0x90: case 0x91:
            case 0x92: case 0x93: case 0x94: case 0x95: case 0x96: case 0x97:
            case 0x98: case 0x99: case 0x9A: case 0x9B: case 0x9C: case 0x9D:
            case 0x9E: case 0x9F: case 0xA0: case 0xA1: case 0xA2: case 0xA3:
            case 0xA4: case 0xA5: case 0xA8: case 0xA9: case 0xAA: case 0xAB:
            case 0xAC: case 0xAD: case 0xAE: case 0xAF: case 0xB0: case 0xB1:
            case 0xB2: case 0xB3: case 0xB4: case 0xB5: case 0xB6: case 0xB7:
            case 0xB8: case 0xB9: case 0xBA: case 0xBB: case 0xBC: case 0xBD:
            case 0xBE: case 0xBF: case 0xC0: case 0xC1: case 0xC2: case 0xC3:
            case 0xC4: case 0xC5: case 0xC6: case 0xC7: case 0xC8: case 0xC9:
            case 0xCA: case 0xCB: case 0xCC: case 0xCD: case 0xCE: case 0xCF:
            case 0x10: case 0x11: case 0x28: case 0x29: case 0x2A: case 0x2B:
            case 0x2E: case 0x2F: case 0x51: case 0x54: case 0x55: case 0x57:
            case 0x58: case 0x59: case 0x5A: case 0x5B: case 0x5C: case 0x5D:
            case 0x5E: case 0x5F: case 0x6E: case 0x6F: case 0x7E: case 0x7F:
            case 0xD0: case 0xD1: case 0xD2: case 0xD3: case 0xD4: case 0xD5:
            case 0xD6: case 0xD7: case 0xD8: case 0xD9: case 0xDA: case 0xDB:
            case 0xDC: case 0xDD: case 0xDE: case 0xDF: case 0xE0: case 0xE1:
            case 0xE2: case 0xE3: case 0xE4: case 0xE5: case 0xE6: case 0xE7:
            case 0xE8: case 0xE9: case 0xEA: case 0xEB: case 0xEC: case 0xED:
            case 0xEE: case 0xEF: case 0xF0: case 0xF1: case 0xF2: case 0xF3:
            case 0xF4: case 0xF5: case 0xF6: case 0xF7: case 0xF8: case 0xF9:
            case 0xFA: case 0xFB: case 0xFC: case 0xFD: case 0xFE: case 0xFF:
                return base + modrm_len(s);
        }
        return -1;
    }

    switch (op) {
        case 0x50: case 0x51: case 0x52: case 0x53: case 0x54: case 0x55:
        case 0x56: case 0x57: case 0x58: case 0x59: case 0x5A: case 0x5B:
        case 0x5C: case 0x5D: case 0x5E: case 0x5F:
            return base;                      // push/pop reg
        case 0x68: return base + 4;           // push imm32
        case 0x6A: return base + 1;           // push imm8
        case 0x90: return base;               // nop
        case 0xE9: return base + 4;           // jmp rel32
        case 0xEB: return base + 1;           // jmp rel8
        case 0xE8: return base + 4;           // call rel32
        case 0xC3: case 0xC2: return base + (op == 0xC3 ? 0 : 2);
        case 0xB8: case 0xB9: case 0xBA: case 0xBB: case 0xBC: case 0xBD:
        case 0xBE: case 0xBF:
            return base + (rex & 8 ? 8 : 4);  // mov reg, imm
        case 0xC7: return base + modrm_len(s) + ((s[0] >> 6) == 1 ? 1 : ((s[0] >> 6) == 2 ? 4 : 0)) + 4;
        case 0x83: case 0x81: return base + modrm_len(s) + ((op == 0x81) ? 4 : 1);
        case 0x80: case 0x82: return base + modrm_len(s) + 1;
        case 0x8B: case 0x89: case 0x8A: case 0x8D: case 0x88: case 0x3B:
        case 0x39: case 0x2B: case 0x29: case 0x01: case 0x03: case 0x33:
        case 0x31: case 0x23: case 0x21: case 0x85: case 0x84: case 0x87:
        case 0x63: case 0x69: case 0x6B: case 0x0F: case 0xFF:
            return base + modrm_len(s) + ((op == 0x69) ? 4 : (op == 0x6B) ? 1 : 0);
        case 0x70: case 0x71: case 0x72: case 0x73: case 0x74: case 0x75:
        case 0x76: case 0x77: case 0x78: case 0x79: case 0x7A: case 0x7B:
        case 0x7C: case 0x7D: case 0x7E: case 0x7F:
            return base + 1;                  // jcc rel8
        case 0x48: case 0x40: case 0x41: case 0x44: case 0x45:
            return -1;                        // stray rex (already consumed)
    }
    return -1;
}

// ---------------- queued commands (dispatched on Game.Update) ----------------
typedef struct {
    int type;
    uintptr_t a, b;
    int i1, i2;
    float f1, f2;
    LONG seq;   // >0: signal g_cmd_done_evt with result after main-thread execution
} QcCmd;

enum {
    QC_TECH_ALL = 1,
    QC_TECH_PATH,
    QC_TECH_QUEUE,
    QC_COMPLETE_QUEUE,
    QC_RESEARCH_COMPLETE,
    QC_RESEARCH_RESET,
    QC_RESEARCH_PATH,
    QC_RESEARCH_ALL,
    QC_REFRESH_PLAN,
    QC_SKILL_ALL,
    QC_SPAWN,
    QC_SPEED,
    QC_NOTIFY,
    QC_STRESS,
    QC_MORALE,
    QC_MORALE_RESUME,
    QC_MORALE_EXP,
    QC_REVEAL,
    QC_CLEANUP,
    QC_HELPER_CMD,
    QC_SURVIVAL,
    QC_PREVIEW,
};

static volatile float g_stress_cap = -1.f;
    static volatile int g_printpod_lock = 0;   // -1 = disabled
static volatile int g_survival_mask = 0;     // bitmask for TickMainThread
static volatile int g_logistics_mask = 0;    // bitmask for M2 logistics (512 | 1024)
static char g_hcmd_in[65536] = {0};
static char g_hcmd_out[65536] = {0};
static char g_prev_in[65536] = {0};
static char g_prev_out[2048] = {0};
static int g_frame = 0;
static int set_stress_cap(float cap);
static int set_morale_floor(float floor);
static int set_morale_exp_cap(float cap);
static int clamp_stress_all(float cap);
static int morale_resume(MonoObject* obj, float floor);
static int swap_dict(MonoObject* obj);
static int feature_put(int cell, int hash, float mass, float temp);
static int feature_speed(float speed);
static int queue_tech(MonoObject* tech);
static int complete_research_queue();
static int research_complete(MonoObject* ti, MonoObject* tech);
static int research_reset();
static int research_complete_path(MonoObject* tech);
static int research_complete_all();
static int refresh_plan();
static int reveal_all();
static int run_helper_exec(const char* inStr, char* outBuf, int outCap);
static int run_helper_preview(const char* inStr, char* outBuf, int outCap);
static void run_helper_tick(int mask);
static void* g_game_update_tramp = 0;

#define QC_CAP 512
static QcCmd g_qc[QC_CAP];
static volatile LONG g_qc_head = 0;  // written by pipe thread
static volatile LONG g_qc_tail = 0;  // written by main thread
static HANDLE g_cmd_done_evt = 0;
static volatile LONG g_cmd_seq = 0;
static volatile LONG g_cmd_done_seq = 0;
static volatile int g_cmd_result = 0;
static volatile LONG g_pending_disconnect_cleanup = 0;

static int qc_enqueue(QcCmd c) {
    LONG h = g_qc_head, t = g_qc_tail;
    if (h - t >= QC_CAP) return 0;
    g_qc[h % QC_CAP] = c;
    InterlockedExchange(&g_qc_head, h + 1);
    return 1;
}

static int qc_dequeue(QcCmd* c) {
    LONG t = g_qc_tail;
    if (g_qc_head == t) return 0;
    *c = g_qc[t % QC_CAP];
    InterlockedExchange(&g_qc_tail, t + 1);
    return 1;
}

// Enqueue a main-thread command and wait for Game.Update to finish executing it
// so the trainer can report real task completion (not just "queued").
static int qc_run_sync(QcCmd c, int timeoutMs, int* outRes) {
    if (outRes) *outRes = 0;
    if (!g_game_update_tramp) return -1;
    if (!game_instance()) return -2;
    if (!g_cmd_done_evt) g_cmd_done_evt = CreateEventA(0, TRUE, FALSE, 0);
    LONG seq = InterlockedIncrement(&g_cmd_seq);
    if (seq == 0) seq = InterlockedIncrement(&g_cmd_seq);
    c.seq = seq;
    if (g_cmd_done_evt) ResetEvent(g_cmd_done_evt);
    if (!qc_enqueue(c)) return -3;

    DWORD start = GetTickCount();
    for (;;) {
        if (InterlockedCompareExchange(&g_cmd_done_seq, 0, 0) == seq) {
            if (outRes) *outRes = g_cmd_result;
            return 1;
        }
        DWORD elapsed = GetTickCount() - start;
        if ((int)elapsed >= timeoutMs) return 0;
        DWORD rem = (DWORD)(timeoutMs - (int)elapsed);
        if (g_cmd_done_evt) {
            WaitForSingleObject(g_cmd_done_evt, rem > 50 ? 50 : rem);
            if (InterlockedCompareExchange(&g_cmd_done_seq, 0, 0) != seq)
                ResetEvent(g_cmd_done_evt);
        } else {
            Sleep(5);
        }
    }
}

// ---------------- stress / morale ----------------
// Per-duplicant stress/morale live on the Klei.AI.Modifiers component:
//   MinionIdentity.modifiers -> Modifiers.amounts   (Klei.AI.Amounts instance)
//                               Modifiers.attributes (Klei.AI.Attributes instance)
//   Amounts.SetValue(string id, float value)
//   Attributes.Get(string id) -> AttributeInstance; Add(AttributeModifier)
static MonoField* g_f_mod_amounts;          // Modifiers.amounts
static MonoField* g_f_mod_attributes;       // Modifiers.attributes
static MonoMethod* g_m_amounts_setvalue;    // Klei.AI.Amounts.SetValue(string, float)
static MonoMethod* g_m_attrs_get;           // Klei.AI.Attributes.Get(string) -> AttributeInstance
static MonoMethod* g_m_attrinst_add;        // AttributeInstance.Add(AttributeModifier)
static MonoMethod* g_m_attrmod_ctor;        // AttributeModifier.ctor(string, float, string, bool, bool, bool)
static float g_morale_mod = 0.f;

static int resolve_stress_morale() {
    if (g_m_amounts_setvalue && g_m_attrs_get) return 1;
    MonoClass* modc = cls("Klei.AI", "Modifiers");
    if (!modc) { logf("sm: no Modifiers class"); return 0; }
    g_f_mod_amounts = m_class_get_field(modc, "amounts");
    g_f_mod_attributes = m_class_get_field(modc, "attributes");
    if (!g_f_mod_amounts || !g_f_mod_attributes) { logf("sm: no Modifiers.amounts/attributes"); return 0; }
    MonoClass* amc = cls("Klei.AI", "Amounts");
    g_m_amounts_setvalue = amc ? m_class_get_method(amc, "SetValue", 2) : 0;
    MonoClass* atc = cls("Klei.AI", "Attributes");
    g_m_attrs_get = atc ? m_class_get_method(atc, "Get", 1) : 0;
    MonoClass* atic = cls("Klei.AI", "AttributeInstance");
    g_m_attrinst_add = atic ? m_class_get_method(atic, "Add", 1) : 0;
    MonoClass* amodc = cls("Klei.AI", "AttributeModifier");
    g_m_attrmod_ctor = amodc ? m_class_get_method(amodc, ".ctor", 6) : 0;
    if (!g_m_amounts_setvalue) { logf("sm: no Amounts.SetValue"); return 0; }
    if (!g_m_attrs_get || !g_m_attrinst_add || !g_m_attrmod_ctor) { logf("sm: morale path incomplete"); }
    logf("sm: resolved ok=1 amounts_set=%p attrs_get=%p", g_m_amounts_setvalue, g_m_attrs_get);
    return 1;
}

// Enumerate live MinionIdentity objects (raw cache walk, no managed code).
static MonoObject* g_minions[512];
static int g_minion_count = 0;

static int collect_live_minions() {
    g_minion_count = 0;
    MonoClass* cc = cls("", "Components");
    if (!cc) return -1;
    MonoField* f = m_class_get_field(cc, "LiveMinionIdentities");
    if (!f) return -2;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, cc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return -3;
    void* cache = *(void**)((char*)sd + m_field_get_offset(f));
    if (!cache) return -4;
    void* hls = *(void**)((char*)cache + 16);
    if (!hls) return -5;
    void* list = *(void**)((char*)hls + 24);
    if (!list) return -6;
    void* arr = *(void**)((char*)list + 16);
    int n = *(int*)((char*)list + 24);
    if (!arr || n < 0 || n > 512) return -7;
    void* data = (char*)arr + 32;
    for (int i = 0; i < n && i < 512; ++i)
        g_minions[g_minion_count++] = *(MonoObject**)((char*)data + i * 8);
    return g_minion_count;
}

// Get a MinionIdentity's Klei.AI.Modifiers component (field on MinionIdentity).
static MonoObject* minion_modifiers(MonoObject* identity) {
    MonoClass* mic = m_object_get_class(identity);
    MonoField* mf = m_class_get_field(mic, "modifiers");
    if (!mf) return 0;
    return *(MonoObject**)((char*)identity + m_field_get_offset(mf));
}

static int clamp_stress_all(float cap) {
    if (!resolve_stress_morale()) return -1;
    int n = collect_live_minions();
    int clamped = 0;
    MonoString* sid = m_string_new(g_domain, "Stress");
    for (int i = 0; i < n; ++i) {
        MonoObject* mods = minion_modifiers(g_minions[i]);
        if (!mods) continue;
        MonoObject* amts = *(MonoObject**)((char*)mods + m_field_get_offset(g_f_mod_amounts));
        if (!amts) continue;
        void* a[2]; a[0] = sid; a[1] = &cap;
        MonoObject* exc = 0;
        m_runtime_invoke(g_m_amounts_setvalue, amts, a, &exc);
        if (!exc) ++clamped;
    }
    return clamped;
}

static int set_stress_cap(float cap) {
    g_stress_cap = cap;
    return 0;
}

// Morale floor: attach a dedicated "Trainer" AttributeModifier to each
// duplicant's QualityOfLife AttributeInstance. The game owns
// skillsMoraleModifier (aptitude bonus, recomputed by UpdateMorale on every
// skill change) — never write it or the expectation modifier. Both normal and
// bionic duplicants carry QualityOfLife (BionicMinionConfig.GetAttributes
// includes BaseMinionAttributes), so the same path covers both.
static MonoObject* g_morale_applied[512];   // resumes we attached a modifier to
static int g_morale_applied_n = 0;

static void morale_track(MonoObject* resume) {
    for (int i = 0; i < g_morale_applied_n; ++i)
        if (g_morale_applied[i] == resume) return;
    if (g_morale_applied_n < 512)
        g_morale_applied[g_morale_applied_n++] = resume;
}

// MORALE -1 backstop: clear every resume we touched this session.
static int set_morale_floor(float floor) {
    g_morale_mod = floor < 0.f ? 0.f : floor;
    if (floor >= 0.f) return 0;   // per-dupe application goes through MORALERESUME
    int n = 0;
    for (int i = 0; i < g_morale_applied_n; ++i)
        if (morale_resume(g_morale_applied[i], -1.f) == 1) ++n;
    g_morale_applied_n = 0;
    return n;
}

// MORALERESUME <addr> <floor>: add/remove our own modifier on the duplicant's
// QualityOfLife instance. Previous "Trainer" modifiers (including ones saved
// into the colony and reconstructed on load) are removed first by description
// scan, so re-applying never stacks.
static int morale_resume(MonoObject* obj, float floor) {
    logf("morale_resume: enter obj=%p floor=%.1f", obj, floor);
    MonoClass* rc = cls("", "MinionResume");
    if (!rc || !obj) return -1;
    MonoObject* exc = 0;

    // 1) qol AttributeInstance via Db.Get().Attributes.QualityOfLife.Lookup(resume)
    MonoClass* dbc = cls("", "Db");
    MonoMethod* get = dbc ? m_class_get_method(dbc, "Get", 0) : 0;
    if (!get) return -2;
    MonoObject* db = m_runtime_invoke(get, 0, 0, &exc);
    if (exc || !db) return -3;
    MonoField* af = m_class_get_field(dbc, "Attributes");
    if (!af) return -4;
    MonoObject* attrs = *(MonoObject**)((char*)db + m_field_get_offset(af));
    if (!attrs) return -5;
    MonoClass* atc = m_object_get_class(attrs);
    MonoField* qf = atc ? m_class_get_field(atc, "QualityOfLife") : 0;
    if (!qf) return -6;
    MonoObject* qol = *(MonoObject**)((char*)attrs + m_field_get_offset(qf));
    if (!qol) return -7;
    MonoClass* qc = m_object_get_class(qol);
    MonoMethod* lookup = qc ? m_class_get_method(qc, "Lookup", 1) : 0;
    if (!lookup) return -8;
    void* la[1]; la[0] = obj;
    exc = 0;
    MonoObject* inst = m_runtime_invoke(lookup, qol, la, &exc);
    if (exc || !inst) { logf("morale_resume: lookup failed exc=%d", exc != 0); return -9; }

    MonoClass* aic = cls("Klei.AI", "AttributeInstance");
    MonoMethod* rem = aic ? m_class_get_method(aic, "Remove", 1) : 0;
    MonoMethod* add = aic ? m_class_get_method(aic, "Add", 1) : 0;
    if (!rem || !add) return -10;

    // 2) remove existing "Trainer" modifiers (collect first, then remove —
    //    removing mutates the list we are reading).
    MonoClass* amc = cls("Klei.AI", "AttributeModifier");
    MonoField* mfs = aic ? m_class_get_field(aic, "Modifiers") : 0;
    MonoField* dfs = amc ? m_class_get_field(amc, "Description") : 0;
    if (mfs && dfs) {
        MonoObject* list = *(MonoObject**)((char*)inst + m_field_get_offset(mfs));
        if (list) {
            void* arr = *(void**)((char*)list + 16);
            int n = *(int*)((char*)list + 24);
            if (arr && n > 0 && n < 4096) {
                MonoObject* stale[64]; int ns = 0;
                int doff = (int)m_field_get_offset(dfs);
                for (int i = 0; i < n && ns < 64; ++i) {
                    MonoObject* mod = *(MonoObject**)((char*)arr + 32 + i * 8);
                    if (!mod) continue;
                    char desc[64]; desc[0] = 0;
                    copy_mono_string(*(MonoString**)((char*)mod + doff), desc, sizeof(desc));
                    if (!strcmp(desc, "Trainer")) stale[ns++] = mod;
                }
                for (int i = 0; i < ns; ++i) {
                    void* ra[1]; ra[0] = stale[i];
                    exc = 0;
                    m_runtime_invoke(rem, inst, ra, &exc);
                }
                if (ns) logf("morale_resume: removed %d old Trainer mod(s)", ns);
            }
        }
    }

    // 3) floor <= 0: removal only
    if (floor <= 0.f) return 1;

    // Only current morale is modified. QualityOfLifeExpectation is deliberately
    // never read or written here (skill-driven expectation belongs to the game).

    // 4) build AttributeModifier(id, value, description, isMultiplier, uiOnly,
    //    isReadonly) without running the managed ctor: mono_object_new zeroes
    //    the object, then write the four fields the ctor would set (its body
    //    is nothing but trivial stfld setters). Invoking the ctor through
    //    mono_runtime_invoke threw for every dupe (n:-12, 2026-11-24 13:05).
    MonoString* sid = m_string_new(g_domain, "QualityOfLife");
    MonoString* snm = m_string_new(g_domain, "Trainer");
    MonoObject* mod = (amc && m_object_new) ? m_object_new(g_domain, amc) : 0;
    if (!mod) return -12;
    MonoField* f_id = m_class_get_field(amc, "<AttributeId>k__BackingField");
    MonoField* f_val = m_class_get_field(amc, "<Value>k__BackingField");
    MonoField* f_desc = m_class_get_field(amc, "Description");
    MonoField* f_ro = m_class_get_field(amc, "<IsReadonly>k__BackingField");
    if (!f_id || !f_val || !f_desc || !f_ro) return -12;
    *(MonoObject**)((char*)mod + m_field_get_offset(f_id)) = (MonoObject*)sid;
    *(float*)((char*)mod + m_field_get_offset(f_val)) = floor;
    *(MonoObject**)((char*)mod + m_field_get_offset(f_desc)) = (MonoObject*)snm;
    *(unsigned char*)((char*)mod + m_field_get_offset(f_ro)) = 1;
    void* aa[1]; aa[0] = mod;
    exc = 0;
    m_runtime_invoke(add, inst, aa, &exc);
    if (exc) {
        MonoClass* ec = m_object_get_class(exc);
        logf("morale_resume: add failed exc=%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
        return -13;
    }
    morale_track(obj);
    logf("morale_resume: done obj=%p ok=1", obj);
    return 1;
}

// Morale expectation cap: clamp QualityOfLifeExpectation globally via
// Klei.AI.Attribute.TotalValueUpperBound. Both GetTotalValue() (gameplay
// QualityOfLifeNeed.Sim4000ms, MinionResume.BelowMoraleExpectation,
// SkillsScreen) and GetTotalDisplayValue() (info panel & tooltips) clamp
// through Attribute.ClampTotalValue(). Runtime-only on the Db singleton:
// zero save-file pollution, covers normal + bionic + newly printed dupes,
// and survives skill changes. Pass cap < 0 to restore the original bound.
static float g_orig_morale_exp_upper = 0.f;
static int g_morale_exp_saved = 0;

static int set_morale_exp_cap(float cap) {
    MonoClass* dbc = cls("", "Db");
    MonoMethod* get = dbc ? m_class_get_method(dbc, "Get", 0) : 0;
    if (!get) return -1;
    MonoObject* exc = 0;
    MonoObject* db = m_runtime_invoke(get, 0, 0, &exc);
    if (exc || !db) return -2;
    MonoField* af = find_field_chain(dbc, "Attributes");
    if (!af) return -3;
    MonoObject* attrs = *(MonoObject**)((char*)db + m_field_get_offset(af));
    if (!attrs) return -4;
    MonoClass* atc = m_object_get_class(attrs);
    MonoField* qef = atc ? m_class_get_field(atc, "QualityOfLifeExpectation") : 0;
    if (!qef) return -5;
    MonoObject* qolExp = *(MonoObject**)((char*)attrs + m_field_get_offset(qef));
    if (!qolExp) return -6;
    MonoClass* ac = m_object_get_class(qolExp);
    MonoField* ubf = ac ? find_field_chain(ac, "TotalValueUpperBound") : 0;
    if (!ubf) return -7;
    float* ubp = (float*)((char*)qolExp + m_field_get_offset(ubf));
    if (!g_morale_exp_saved) {
        g_orig_morale_exp_upper = *ubp;
        g_morale_exp_saved = 1;
    }
    float target = (cap < 0.f) ? g_orig_morale_exp_upper : cap;
    *ubp = target;

    // Notify live duplicants' QualityOfLifeExpectation AttributeInstances so
    // any open UI/listeners update immediately.
    int n = collect_live_minions();
    MonoMethod* lookup = ac ? find_method_chain(ac, "Lookup", 1) : 0;
    MonoClass* aic = cls("Klei.AI", "AttributeInstance");
    MonoField* odf = aic ? m_class_get_field(aic, "OnDirty") : 0;
    MonoMethod* invokeAct = 0;
    int notified = 0;
    if (lookup && odf && n > 0) {
        int odoff = (int)m_field_get_offset(odf);
        for (int i = 0; i < n; ++i) {
            if (!g_minions[i]) continue;
            void* la[1] = { g_minions[i] };
            exc = 0;
            MonoObject* inst = m_runtime_invoke(lookup, qolExp, la, &exc);
            if (!inst || exc) continue;
            MonoObject* cb = *(MonoObject**)((char*)inst + odoff);
            if (cb) {
                if (!invokeAct) invokeAct = m_class_get_method(m_object_get_class(cb), "Invoke", 0);
                if (invokeAct) { exc = 0; m_runtime_invoke(invokeAct, cb, 0, &exc); }
            }
            ++notified;
        }
    }

    // Mark SkillsScreen dirty so if it is open, it refreshes on the next frame.
    MonoClass* mmc = cls("", "ManagementMenu");
    if (mmc) {
        MonoField* inf = m_class_get_field(mmc, "Instance");
        MonoField* ssf = m_class_get_field(mmc, "skillsScreen");
        MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, mmc) : 0;
        void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
        MonoObject* mm = (sd && inf) ? *(MonoObject**)((char*)sd + m_field_get_offset(inf)) : 0;
        MonoObject* ss = (mm && ssf) ? *(MonoObject**)((char*)mm + m_field_get_offset(ssf)) : 0;
        if (ss) {
            MonoField* df = m_class_get_field(m_object_get_class(ss), "dirty");
            if (df) *(unsigned char*)((char*)ss + m_field_get_offset(df)) = 1;
        }
    }

    logf("set_morale_exp_cap: cap=%.1f target=%.1f notified=%d", cap, target, notified);
    return 1;
}

// ---------------- spawn (SimMessages.ReplaceElement) ----------------
static int feature_put(int cell, int hash, float mass, float temp) {
    MonoClass* simcls = cls("", "SimMessages");
    if (!simcls) return -1;
    MonoMethod* replace = m_class_get_method(simcls, "ReplaceElement", 8);
    if (!replace) return -2;
    void* ev = 0;
    unsigned char disease = 255;
    int diseaseCount = 0, callbackIdx = -1;
    void* args[8];
    args[0] = &cell;
    args[1] = &hash;
    args[2] = &ev;
    args[3] = &mass;
    args[4] = &temp;
    args[5] = &disease;
    args[6] = &diseaseCount;
    args[7] = &callbackIdx;
    MonoObject* exc = 0;
    m_runtime_invoke(replace, 0, args, &exc);
    return exc ? -3 : 1;
}

// ---------------- speed ----------------
static int feature_speed(float speed) {
    if (speed < 0.1f) speed = 0.1f;
    if (speed > 100.0f) speed = 100.0f;
    char cmd[64];
    char out[256];
    snprintf(cmd, sizeof(cmd), "SPEEDCTL set:%.2f", speed);
    out[0] = 0;
    if (run_helper_exec(cmd, out, sizeof(out)) == 1 && !strncmp(out, "OK", 2))
        return (int)(speed * 100.0f + 0.5f);
    int is_paused = 0;
    MonoClass* spd = cls("", "SpeedControlScreen");
    MonoMethod* setspd = spd ? m_class_get_method(spd, "SetSpeed", 1) : 0;
    MonoMethod* onchg = spd ? m_class_get_method(spd, "OnChanged", 0) : 0;
    MonoMethod* getpaused = spd ? m_class_get_method(spd, "get_IsPaused", 0) : 0;
    MonoMethod* getinst = spd ? m_class_get_method(spd, "get_Instance", 0) : 0;
    if (spd && getinst) {
        MonoObject* exc = 0;
        MonoObject* inst = m_runtime_invoke(getinst, 0, 0, &exc);
        if (inst && !exc) {
            MonoField* fNorm = m_class_get_field(spd, "normalSpeed");
            MonoField* fFast = m_class_get_field(spd, "fastSpeed");
            MonoField* fUltra = m_class_get_field(spd, "ultraSpeed");
            // Reset all three presets first so clicking the game's top-left 1x/2x/3x buttons or Tab never inherits a stale speed.
            if (fNorm) *(float*)((char*)inst + m_field_get_offset(fNorm)) = 1.0f;
            if (fFast) *(float*)((char*)inst + m_field_get_offset(fFast)) = 2.0f;
            if (fUltra) *(float*)((char*)inst + m_field_get_offset(fUltra)) = 3.0f;
            int slot = 0;
            if (speed <= 1.25f) {
                if (fNorm) *(float*)((char*)inst + m_field_get_offset(fNorm)) = speed;
                slot = 0;
            } else if (speed <= 2.50f) {
                if (fFast) *(float*)((char*)inst + m_field_get_offset(fFast)) = speed;
                slot = 1;
            } else {
                if (fUltra) *(float*)((char*)inst + m_field_get_offset(fUltra)) = speed;
                slot = 2;
            }
            if (setspd) {
                int sv = slot;
                void* a[1] = { &sv };
                exc = 0;
                m_runtime_invoke(setspd, inst, a, &exc);
            }
            if (onchg) {
                exc = 0;
                m_runtime_invoke(onchg, inst, 0, &exc);
            }
            if (getpaused) {
                exc = 0;
                MonoObject* pv = m_runtime_invoke(getpaused, inst, 0, &exc);
                if (pv && !exc && m_object_unbox) {
                    is_paused = (*(unsigned char*)m_object_unbox(pv)) ? 1 : 0;
                }
            }
        }
    }
    if (!is_paused) {
        MonoClass* timecls = m_class_from_name(g_image_core, "UnityEngine", "Time");
        MonoMethod* setts = timecls ? m_class_get_method(timecls, "set_timeScale", 1) : 0;
        if (setts) {
            float ts = speed;
            void* a[1]; a[0] = &ts;
            MonoObject* exc = 0;
            m_runtime_invoke(setts, 0, a, &exc);
        }
    }
    return (int)(speed * 100.0f + 0.5f);
}

// ---------------- research ----------------
// Set complete=1 on every TechInstance reachable from a Tech root chain.
static int unlock_tech_chain(MonoObject* tech) {
    if (!tech) return 0;
    MonoClass* tc = cls("", "Tech");
    MonoClass* tic = cls("", "TechInstance");
    MonoClass* rc = cls("", "Research");
    if (!tc || !tic || !rc) return 0;
    MonoField* idf = m_class_get_field(tc, "Id");
    int idoff = idf ? (int)m_field_get_offset(idf) : -1;
    MonoField* rqf = m_class_get_field(tc, "requiredTech");
    int reqoff = rqf ? (int)m_field_get_offset(rqf) : -1;
    MonoField* cpf = m_class_get_field(tic, "complete");
    int compoff = cpf ? (int)m_field_get_offset(cpf) : -1;
    MonoMethod* getti = m_class_get_method(rc, "GetTechInstance", 1);
    MonoField* inf = m_class_get_field(rc, "Instance");
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, rc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    MonoObject* research = (sd && inf) ? *(MonoObject**)((char*)sd + m_field_get_offset(inf)) : 0;
    if (!research || !getti || reqoff < 0 || compoff < 0) return 0;

    MonoObject* stack[512];
    MonoObject* visited[512];
    int sp = 0, vn = 0, count = 0;
    stack[sp++] = tech;
    while (sp > 0) {
        MonoObject* t = stack[--sp];
        if (!t) continue;
        int seen = 0;
        for (int i = 0; i < vn; ++i) if (visited[i] == t) { seen = 1; break; }
        if (seen) continue;
        if (vn < 512) visited[vn++] = t;

        char id[96];
        id[0] = 0;
        if (idoff >= 0)
            copy_mono_string(*(MonoString**)((char*)t + idoff), id, sizeof(id));
        if (id[0]) {
            MonoString* s = m_string_new(g_domain, id);
            void* args[1];
            args[0] = s;
            MonoObject* exc = 0;
            MonoObject* ti = m_runtime_invoke(getti, research, args, &exc);
            if (ti && !exc) {
                unsigned char* cp = (unsigned char*)((char*)ti + compoff);
                if (*cp != 1) { *cp = 1; ++count; }
            }
        }

        MonoObject* list = *(MonoObject**)((char*)t + reqoff);
        if (list) {
            void* arr = *(void**)((char*)list + 16);
            int n = *(int*)((char*)list + 24);
            if (arr && n > 0 && n < 256) {
                void* data = (char*)arr + 32;
                for (int i = 0; i < n && sp < 512; ++i)
                    stack[sp++] = *(MonoObject**)((char*)data + i * 8);
            }
        }
    }
    return count;
}

// Unlock every tech in Research.Instance.techs (dictionary Values -> CopyTo).
static int feature_tech_all() {
    MonoClass* tc = cls("", "TechInstance");
    MonoClass* rc = cls("", "Research");
    if (!tc || !rc) { logf("tech: class not found"); return -1; }
    MonoField* inf = m_class_get_field(rc, "Instance");
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, rc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd || !inf) { logf("tech: Research.Instance null"); return -2; }
    MonoObject* research = *(MonoObject**)((char*)sd + m_field_get_offset(inf));
    if (!research) { logf("tech: Research.Instance null"); return -2; }
    MonoField* tf = m_class_get_field(rc, "techs");
    if (!tf) { logf("tech: no techs field"); return -3; }
    MonoObject* dict = *(MonoObject**)((char*)research + m_field_get_offset(tf));
    if (!dict) { logf("tech: techs null"); return -4; }
    MonoClass* dc = m_object_get_class(dict);
    MonoMethod* gv = m_class_get_method(dc, "get_Values", 0);
    if (!gv) { logf("tech: no get_Values"); return -5; }
    MonoObject* exc = 0;
    MonoObject* vals = m_runtime_invoke(gv, dict, 0, &exc);
    if (exc || !vals) { logf("tech: get_Values failed"); return -6; }
    MonoClass* vc = m_object_get_class(vals);
    MonoMethod* gc = m_class_get_method(vc, "get_Count", 0);
    MonoObject* cnt = gc ? m_runtime_invoke(gc, vals, 0, &exc) : 0;
    int n = (cnt && !exc) ? *(int*)m_object_unbox(cnt) : 0;
    logf("tech: techs count=%d", n);
    if (n <= 0) return 0;
    MonoMethod* ct = m_class_get_method(vc, "CopyTo", 1);
    if (!ct) { logf("tech: no CopyTo"); return -7; }
    MonoClass* ac = m_class_from_name(m_get_corlib(), "System", "Array");
    // Array.CreateInstance(Tech, n): use System.Array with the Tech type via mono_array_new on a generic-free path.
    MonoClass* arrc = m_class_from_name(m_get_corlib(), "System", "Array");
    MonoMethod* ci = arrc ? m_class_get_method(arrc, "CreateInstance", 2) : 0;
    MonoObject* arr = 0;
    if (ci) {
        MonoClass* tec = cls("", "Tech");
        MonoType* tt = tec ? m_class_get_type(tec) : 0;
        MonoObject* to = (tt && m_type_get_object) ? m_type_get_object(g_domain, tt) : 0;
        if (to) {
            void* a[2]; a[0] = to; a[1] = &n;
            MonoObject* e2 = 0;
            arr = m_runtime_invoke(ci, 0, a, &e2);
        }
    }
    if (!arr) { logf("tech: CopyTo exception"); return -8; }
    void* a1[1]; a1[0] = arr;
    exc = 0;
    m_runtime_invoke(ct, vals, a1, &exc);
    if (exc) { logf("tech: CopyTo exception"); return -9; }

    MonoField* cpf = m_class_get_field(tc, "complete");
    int compoff = cpf ? (int)m_field_get_offset(cpf) : -1;
    MonoField* tef = m_class_get_field(tc, "tech");
    int teoff = tef ? (int)m_field_get_offset(tef) : -1;
    int unlocked = 0;
    for (int i = 0; i < n; ++i) {
        MonoObject* tech = *(MonoObject**)((char*)arr + 32 + i * 8);
        if (!tech) continue;
        MonoMethod* getti = m_class_get_method(rc, "GetTechInstance", 1);
        MonoObject* exc2 = 0;
        MonoObject* ti = getti ? m_runtime_invoke(getti, research, (void**)&tech, &exc2) : 0;
        if (!ti || exc2) {
            // fallback: read the tech's instance field directly
            if (teoff >= 0) ti = *(MonoObject**)((char*)tech + teoff);
        }
        if (ti && compoff >= 0) {
            unsigned char* cp = (unsigned char*)((char*)ti + compoff);
            if (*cp != 1) { *cp = 1; ++unlocked; }
        }
    }
    logf("tech: research dict unlock=%d", unlocked);
    return unlocked;
}

// Proper research completion pipeline: queue the tech (AddTechToQueue also
// recursively queues every prerequisite) then let Research.CompleteQueue run
// the game's own completion events, backgrounds and PlanScreen updates.
static MonoObject* research_instance() {
    MonoClass* rc = cls("", "Research");
    MonoField* inf = rc ? m_class_get_field(rc, "Instance") : 0;
    MonoVTable* vt = rc && m_class_vtable ? m_class_vtable(g_domain, rc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd || !inf) return 0;
    MonoObject* r = *(MonoObject**)((char*)sd + m_field_get_offset(inf));
    return r;
}

static int queue_tech(MonoObject* tech) {
    if (!tech) return 0;
    MonoClass* rc = cls("", "Research");
    MonoMethod* add = rc ? m_class_get_method(rc, "AddTechToQueue", 1) : 0;
    MonoObject* research = research_instance();
    if (!add || !research) return -1;
    // Re-arm the target so a previously data-only "complete=1" (broken old F5)
    // does not make AddTechToQueue skip it and leave UI/build state stale.
    MonoMethod* gti = rc ? m_class_get_method(rc, "GetTechInstance", 1) : 0;
    if (gti) {
        void* ta[1] = { tech };
        MonoObject* exc = 0;
        MonoObject* ti = m_runtime_invoke(gti, research, ta, &exc);
        MonoClass* tc = cls("", "TechInstance");
        MonoField* cf = tc ? m_class_get_field(tc, "complete") : 0;
        if (ti && !exc && cf) *(unsigned char*)((char*)ti + m_field_get_offset(cf)) = 0;
    }
    void* a[1] = { tech };
    MonoObject* exc = 0;
    m_runtime_invoke(add, research, a, &exc);
    return exc ? -2 : 1;
}

static int complete_research_queue() {
    MonoClass* rc = cls("", "Research");
    MonoMethod* done = rc ? m_class_get_method(rc, "CompleteQueue", 0) : 0;
    MonoObject* research = research_instance();
    if (!done || !research) return -1;
    MonoObject* exc = 0;
    m_runtime_invoke(done, research, 0, &exc);
    return exc ? -2 : 1;
}

static int research_reset() {
    MonoClass* rc = cls("", "Research");
    MonoMethod* set = rc ? m_class_get_method(rc, "SetActiveResearch", 2) : 0;
    MonoObject* research = research_instance();
    if (!set || !research) return -1;
    unsigned char clear = 1;
    void* a[2] = { 0, &clear };
    MonoObject* exc = 0;
    m_runtime_invoke(set, research, a, &exc);
    return exc ? -2 : 1;
}

// Validate that a Tech object carries a non-null, non-empty Resource.Id so we
// never insert a stale/template Tech into Research.Instance.techs (which breaks
// Research.OnSerializing / PauseScreen.DoSave with NullReferenceException).
static int tech_has_valid_id(MonoObject* tech) {
    if (!tech) return 0;
    int idoff = id_offset_for_obj(tech);
    if (idoff < 0) return 1;
    MonoString* s = *(MonoString**)((char*)tech + idoff);
    if (!s) return 0;
    int len = *(int*)((char*)s + 16);
    return (len > 0 && len < 256) ? 1 : 0;
}

static MonoObject* research_screen_instance() {
    MonoClass* mmc = cls("", "ManagementMenu");
    if (!mmc) return 0;
    MonoField* inf = m_class_get_field(mmc, "Instance");
    MonoField* rsf = m_class_get_field(mmc, "researchScreen");
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, mmc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd || !inf || !rsf) return 0;
    MonoObject* mm = *(MonoObject**)((char*)sd + m_field_get_offset(inf));
    if (!mm) return 0;
    return *(MonoObject**)((char*)mm + m_field_get_offset(rsf));
}

// Resolve the tech currently selected on the research screen (or queued target).
// Pure field reads — safe to call from pipe_thread without a heap scan.
static MonoObject* current_selected_tech() {
    // 1) ManagementMenu.Instance.researchScreen.currentResearch
    MonoObject* rscreen = research_screen_instance();
    if (rscreen) {
        MonoClass* rsc = cls("", "ResearchScreen");
        MonoField* crf = rsc ? m_class_get_field(rsc, "currentResearch") : 0;
        if (crf) {
            MonoObject* t = *(MonoObject**)((char*)rscreen + m_field_get_offset(crf));
            if (tech_has_valid_id(t)) return t;
        }
    }
    // 2) Fallback: Research.Instance.queuedTech[last].tech or activeResearch.tech
    MonoObject* research = research_instance();
    MonoClass* rc = cls("", "Research");
    MonoClass* tic = cls("", "TechInstance");
    MonoField* tf = tic ? m_class_get_field(tic, "tech") : 0;
    if (research && rc && tf) {
        int toff = (int)m_field_get_offset(tf);
        MonoField* qf = m_class_get_field(rc, "queuedTech");
        if (qf) {
            MonoObject* list = *(MonoObject**)((char*)research + m_field_get_offset(qf));
            if (list) {
                void* arr = *(void**)((char*)list + 16);
                int n = *(int*)((char*)list + 24);
                if (arr && n > 0 && n < 512) {
                    MonoObject* lastTi = *(MonoObject**)((char*)arr + 32 + (n - 1) * 8);
                    if (lastTi) {
                        MonoObject* t = *(MonoObject**)((char*)lastTi + toff);
                        if (tech_has_valid_id(t)) return t;
                    }
                }
            }
        }
        MonoField* af = m_class_get_field(rc, "activeResearch");
        if (af) {
            MonoObject* act = *(MonoObject**)((char*)research + m_field_get_offset(af));
            if (act) {
                MonoObject* t = *(MonoObject**)((char*)act + toff);
                if (tech_has_valid_id(t)) return t;
            }
        }
    }
    return 0;
}

// The native completion event is GameHashes.ResearchComplete (-107300940) fired
// on Game.Instance (NOT Research.Instance — see Research.CheckBuyResearch IL).
// PlanScreen, PlanBuildingToggle, BuildMenu, BuildMenuBuildingsScreen,
// MaterialSelectionPanel, OverlayMenu, ResearchScreen, ResearchScreenSideBar,
// SelectModuleSideScreen, ConsumerManager, and MinionBrain all subscribe to
// Game.Instance for -107300940.
static int research_complete(MonoObject* ti, MonoObject* tech) {
    if (!tech_has_valid_id(tech)) return 0;
    (void)ti;   // always resolve the authoritative TechInstance in Research.techs
    MonoClass* tc = cls("", "TechInstance");
    MonoField* cf = tc ? m_class_get_field(tc, "complete") : 0;
    MonoObject* research = research_instance();
    MonoClass* rc = cls("", "Research");
    MonoMethod* gor = rc ? m_class_get_method(rc, "GetOrAdd", 1) : 0;
    if (!cf || !research || !gor) return -1;
    // Note: Research.GetTechInstance takes a string techID, NOT a Tech object.
    // Always use Research.GetOrAdd(Tech), which returns the live TechInstance
    // in Research.techs or creates and adds it if absent.
    void* ga[1] = { tech };
    MonoObject* exc = 0;
    MonoObject* live = m_runtime_invoke(gor, research, ga, &exc);
    if (!live || exc) return -3;
    unsigned char* cp = (unsigned char*)((char*)live + m_field_get_offset(cf));
    int was_complete = (*cp != 0);
    *cp = 1;
    if (!was_complete) {
        int tr = trigger_game_event(-107300940, tech);
        if (tr < 0) return -2;
    }
    return 1;
}

static int research_complete_path_inner(MonoObject* tech, MonoObject** visited, int* vn, int depth) {
    if (!tech || depth > 64) return 0;
    for (int i = 0; i < *vn; ++i)
        if (visited[i] == tech) return 0;
    if (*vn < 256) visited[(*vn)++] = tech;

    MonoClass* tc = cls("", "Tech");
    MonoField* rf = tc ? m_class_get_field(tc, "requiredTech") : 0;
    int count = 0;
    if (rf) {
        MonoObject* list = *(MonoObject**)((char*)tech + m_field_get_offset(rf));
        if (list) {
            void* arr = *(void**)((char*)list + 16);
            int n = *(int*)((char*)list + 24);
            if (arr && n > 0 && n < 256) {
                for (int i = 0; i < n; ++i) {
                    MonoObject* req = *(MonoObject**)((char*)arr + 32 + i * 8);
                    count += research_complete_path_inner(req, visited, vn, depth + 1);
                }
            }
        }
    }
    if (research_complete(0, tech) == 1) ++count;
    return count;
}

static int research_complete_path(MonoObject* tech) {
    if (!tech_has_valid_id(tech)) return -1;
    MonoObject* visited[256];
    int vn = 0;
    int count = research_complete_path_inner(tech, visited, &vn, 0);
    research_reset();
    // Ensure PlanBuildingToggle.CheckResearch & build menu sync even if techs
    // were previously marked complete without firing Game.Instance.Trigger.
    trigger_game_event(-107300940, 0);
    refresh_plan();
    return count;
}

// Unlock every tech directly from Db.Get().Techs.resources (authoritative
// List<Tech> for the active game/DLCs — no 10GB heap scan, zero risk of
// inserting null-Id template objects into Research.techs).
static int research_complete_all() {
    MonoClass* dbc = cls("", "Db");
    MonoMethod* dbget = dbc ? m_class_get_method(dbc, "Get", 0) : 0;
    if (!dbget) return -1;
    MonoObject* exc = 0;
    MonoObject* db = m_runtime_invoke(dbget, 0, 0, &exc);
    if (exc || !db) return -2;
    MonoField* tsf = m_class_get_field(dbc, "Techs");
    MonoObject* techsDb = tsf ? *(MonoObject**)((char*)db + m_field_get_offset(tsf)) : 0;
    if (!techsDb) return -3;
    MonoField* resf = find_field_chain(m_object_get_class(techsDb), "resources");
    MonoObject* list = resf ? *(MonoObject**)((char*)techsDb + m_field_get_offset(resf)) : 0;
    if (!list) return -4;
    void* arr = *(void**)((char*)list + 16);
    int n = *(int*)((char*)list + 24);
    if (!arr || n <= 0 || n > 1024) return -5;

    MonoObject* research = research_instance();
    MonoClass* rc = cls("", "Research");
    MonoClass* tic = cls("", "TechInstance");
    MonoMethod* gor = rc ? m_class_get_method(rc, "GetOrAdd", 1) : 0;
    MonoField* cf = tic ? m_class_get_field(tic, "complete") : 0;
    if (!research || !gor || !cf) return -6;
    int compoff = (int)m_field_get_offset(cf);

    research_reset();

    // Update ResearchScreen nodes silently (notify=false avoids 100+ popup banners
    // and redundant O(N*M) toggle refreshes in a single frame).
    MonoObject* rscreen = research_screen_instance();
    MonoClass* rsc = cls("", "ResearchScreen");
    MonoMethod* getEntry = (rscreen && rsc) ? m_class_get_method(rsc, "GetEntry", 1) : 0;
    MonoClass* rec = cls("", "ResearchEntry");
    MonoMethod* entryDone = rec ? m_class_get_method(rec, "ResearchCompleted", 1) : 0;

    int total = 0, newly = 0;
    for (int i = 0; i < n; ++i) {
        MonoObject* tech = *(MonoObject**)((char*)arr + 32 + i * 8);
        if (!tech_has_valid_id(tech)) continue;
        void* ga[1] = { tech };
        exc = 0;
        MonoObject* live = m_runtime_invoke(gor, research, ga, &exc);
        if (!live || exc) continue;
        unsigned char* cp = (unsigned char*)((char*)live + compoff);
        if (*cp == 0) ++newly;
        *cp = 1;
        ++total;

        if (rscreen && getEntry && entryDone) {
            void* ea[1] = { tech };
            exc = 0;
            MonoObject* entry = m_runtime_invoke(getEntry, rscreen, ea, &exc);
            if (entry && !exc) {
                unsigned char notify = 0;
                void* ba[1] = { &notify };
                exc = 0;
                m_runtime_invoke(entryDone, entry, ba, &exc);
            }
        }
    }

    if (rscreen && rsc) {
        MonoMethod* upb = m_class_get_method(rsc, "UpdateProgressBars", 0);
        MonoMethod* upd = m_class_get_method(rsc, "UpdatePointDisplay", 0);
        if (upb) { exc = 0; m_runtime_invoke(upb, rscreen, 0, &exc); }
        if (upd) { exc = 0; m_runtime_invoke(upd, rscreen, 0, &exc); }
    }

    // Fire GameHashes.ResearchComplete (-107300940) ONCE on Game.Instance with
    // data=null so every subscriber (PlanBuildingToggle.CheckResearch on all
    // building buttons, BuildMenuBuildingsScreen, MaterialSelectionPanel,
    // OverlayMenu, ResearchScreenSideBar, SelectModuleSideScreen,
    // ConsumerManager, MinionBrain) refreshes cleanly in one pass.
    int tr = trigger_game_event(-107300940, 0);
    int rp = refresh_plan();
    logf("research_complete_all: total=%d newly=%d trigger=%d refresh_plan=%d", total, newly, tr, rp);
    return total;
}

// NOTIFY <screen> <tech>: ResearchScreen.GetEntry(tech).ResearchCompleted(false) + PlanScreen.OnResearchComplete(tech)
static int notify_tech(MonoObject* screen, MonoObject* tech) {
    if (!tech) return 0;
    int ok = 0;
    MonoClass* rsc = cls("", "ResearchScreen");
    MonoMethod* ge = rsc ? m_class_get_method(rsc, "GetEntry", 1) : 0;
    if (ge && screen) {
        void* a[1]; a[0] = tech;
        MonoObject* exc = 0;
        MonoObject* entry = m_runtime_invoke(ge, screen, a, &exc);
        if (entry && !exc) {
            MonoClass* ec = m_object_get_class(entry);
            MonoMethod* rc = m_class_get_method(ec, "ResearchCompleted", 1);
            if (rc) {
                unsigned char f = 0;
                void* b[1]; b[0] = &f;
                exc = 0;
                m_runtime_invoke(rc, entry, b, &exc);
                ++ok;
            }
        }
    }
    MonoClass* psc = cls("", "PlanScreen");
    MonoMethod* orc = psc ? m_class_get_method(psc, "OnResearchComplete", 1) : 0;
    if (orc) {
        void* a[1]; a[0] = tech;
        MonoObject* exc = 0;
        m_runtime_invoke(orc, 0, a, &exc);
        ++ok;
    }
    return ok;
}

// ---------------- skills ----------------
// Build a brand-new MasteryBySkillID dictionary (all valid skills) and atomically
// swap the field pointer. The game may be enumerating the old dictionary on another
// thread; it keeps using the old object, so no "Collection was modified" crash.
static int add_skill_dict(MonoObject* obj, const char* skill) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return 0;
    MonoField* mf = m_class_get_field(mc, "MasteryBySkillID");
    if (!mf) return 0;
    MonoObject* dict = *(MonoObject**)((char*)obj + m_field_get_offset(mf));
    if (!dict) return 0;
    MonoClass* dc = m_object_get_class(dict);
    MonoMethod* set = dc ? m_class_get_method(dc, "set_Item", 2) : 0;
    if (!set) return 0;
    MonoString* s = m_string_new(g_domain, skill);
    int one = 1;
    void* args[2];
    args[0] = s;
    args[1] = &one;
    MonoObject* exc = 0;
    m_runtime_invoke(set, dict, args, &exc);
    return exc ? 0 : 1;
}

static int swap_dict(MonoObject* obj) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return 0;
    MonoField* mf = m_class_get_field(mc, "MasteryBySkillID");
    if (!mf) return 0;
    int off = (int)m_field_get_offset(mf);
    MonoObject* old = *(MonoObject**)((char*)obj + off);
    if (!old) return 0;
    MonoClass* dc = m_object_get_class(old);
    if (!dc || !m_object_new) return 0;
    MonoMethod* set = m_class_get_method(dc, "set_Item", 2);
    if (!set) return 0;
    MonoObject* skills = get_skills_db();
    if (!skills) return 0;
    MonoClass* sc = m_object_get_class(skills);
    if (!sc) return 0;
    MonoObject* nd = m_object_new(g_domain, dc);
    if (!nd) return 0;

    // Per-duplicant model filtering: normal dupes must not receive Bionic skills
    // (their SkillAttributePerk lambdas dereference missing bionic attributes),
    // and Bionic dupes must not receive the normal skill tree. Cross-writing
    // persists into the save and crashes the colony on reload.
    MonoClass* skc = cls("", "Database.Skill");
    MonoField* rmf = skc ? m_class_get_field(skc, "requiredDuplicantModel") : 0;
    int rmoff = rmf ? (int)m_field_get_offset(rmf) : -1;
    MonoField* depf = skc ? m_class_get_field(skc, "deprecated") : 0;
    int depoff = depf ? (int)m_field_get_offset(depf) : -1;
    char model[64];
    dupe_model(obj, model, sizeof(model));
    int isBionic = (strstr(model, "Bionic") != 0);

    int one = 1, ok = 0;

    // Walk the known skill ids; read the real Resource.Id from each Skill object
    // (field names and ids can differ, e.g. Swimming1). Skills missing from the
    // database in this game version/DLC are skipped below (see the
    // skill_registered guard); never force-register them.
    for (int i = 0; i < SKILL_ID_COUNT; ++i) {
        const char* fname = SKILL_IDS[i];
        MonoField* sf = m_class_get_field(sc, fname);
        if (!sf) continue;
        void* skill = *(void**)((char*)skills + m_field_get_offset(sf));
        if (!skill) continue;
        int isBionicSkill = (_strnicmp(fname, "Bionics", 7) == 0);
        if (isBionic != isBionicSkill) continue;
        if (depoff >= 0 && *(unsigned char*)((char*)skill + depoff)) continue;

        if (rmoff >= 0) {
            MonoString* ms = *(MonoString**)((char*)skill + rmoff);
            char req[64];
            copy_mono_string(ms, req, sizeof(req));
            if (req[0] && (!model[0] || _stricmp(req, model) != 0)) continue;
        }

        char id[96];
        id[0] = 0;
        int idoff = id_offset_for_obj((MonoObject*)skill);
        if (idoff >= 0)
            copy_mono_string(*(MonoString**)((char*)skill + idoff), id, sizeof(id));
        if (!id[0]) strncpy(id, fname, sizeof(id) - 1);

        // NEVER force-register missing skills into the global database. A skill
        // that is not registered in this game version/DLC would be persisted
        // into the save via MasteryBySkillID, and after reloading the colony the
        // database is clean again -> duplicant AI (chore collection) NREs on the
        // dangling skill id and the game crashes on startup.
        if (!skill_registered(skills, id, 0, 0)) continue;

        MonoString* s = m_string_new(g_domain, id);
        void* args[2];
        args[0] = s;
        args[1] = &one;
        MonoObject* exc = 0;
        m_runtime_invoke(set, nd, args, &exc);
        if (!exc) ++ok;
    }
    *(MonoObject**)((char*)obj + off) = nd;
    return ok;
}

// F7 path: master each registered skill via the game's own MinionResume.MasterSkill.
static int master_skill_all_main(MonoObject* obj) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return 0;
    MonoMethod* setpts = m_class_get_method(mc, "ForceSetSkillPoints", 1);
    MonoMethod* master = m_class_get_method(mc, "MasterSkill", 1);
    if (!master) return 0;
    if (setpts) {
        // mono_runtime_invoke wants a pointer to the raw value for value-type
        // params; a boxed object made the game read the box's vtable pointer
        // as the point count (1737960917-point explosion, 2026-11-24).
        int pts = 50;   // per-dupe skill point cap; also repairs corrupted XP
        void* pa[1] = { &pts };
        MonoObject* exc = 0;
        m_runtime_invoke(setpts, obj, pa, &exc);
    }
    // Rebuild the mastery dictionary first: purges cross-model / unregistered
    // entries left by older builds, then MasterSkill re-applies perks below.
    swap_dict(obj);
    MonoObject* skillsDb = get_skills_db();
    if (!skillsDb) return 0;
    MonoClass* sc = m_object_get_class(skillsDb);
    if (!sc) return 0;

    char model[64];
    dupe_model(obj, model, sizeof(model));
    MonoClass* skc = cls("", "Database.Skill");
    MonoField* rmf = skc ? m_class_get_field(skc, "requiredDuplicantModel") : 0;
    int rmoff = rmf ? (int)m_field_get_offset(rmf) : -1;
    MonoField* depf = skc ? m_class_get_field(skc, "deprecated") : 0;
    int depoff = depf ? (int)m_field_get_offset(depf) : -1;

    // Bionic duplicants (Ceres/Frosty Planet) must only receive Bionic skills
    // and never the normal skill tree; normal duplicants must never receive
    // Bionic skills. Cross-writing persists into the save and crashes the
    // colony on reload (StandardChoreBase.CollectChores NRE, 2026-11-24).
    // Model tag strings are "Minion" / "BionicMinion" (Tag.ToString).
    int isBionic = (strstr(model, "Bionic") != 0);
    int ok = 0;
    for (int i = 0; i < SKILL_ID_COUNT; ++i) {
        const char* fname = SKILL_IDS[i];
        MonoField* sf = m_class_get_field(sc, fname);
        if (!sf) continue;
        void* skill = *(void**)((char*)skillsDb + m_field_get_offset(sf));
        if (!skill) continue;
        int isBionicSkill = (_strnicmp(fname, "Bionics", 7) == 0);
        if (isBionic != isBionicSkill) continue;
        if (depoff >= 0 && *(unsigned char*)((char*)skill + depoff)) continue;
        if (rmoff >= 0) {
            MonoString* ms = *(MonoString**)((char*)skill + rmoff);
            char req[64];
            copy_mono_string(ms, req, sizeof(req));
            if (req[0] && (!model[0] || _stricmp(req, model) != 0)) continue;
        }
        char id[96];
        id[0] = 0;
        int idoff = id_offset_for_obj((MonoObject*)skill);
        if (idoff >= 0)
            copy_mono_string(*(MonoString**)((char*)skill + idoff), id, sizeof(id));
        if (!id[0]) strncpy(id, fname, sizeof(id) - 1);
        if (!skill_registered(skillsDb, id, 0, 0)) continue;
        MonoString* s = m_string_new(g_domain, id);
        MonoObject* a[1] = { (MonoObject*)s };
        MonoObject* exc = 0; invoke_boxed(master, obj, a, 1, &exc);
        if (!exc) ++ok;
    }
    return ok;
}

static int master_dict_all(MonoObject* obj) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return 0;

    // Filter out skill ids that are not registered in this game version/DLC.
    MonoObject* skillsDb = get_skills_db();
    if (!skillsDb) return 0;

    int ok = 0;
    for (int i = 0; i < SKILL_ID_COUNT; ++i) {
        if (!skill_registered(skillsDb, SKILL_IDS[i], 0, 0)) continue;
        ok += add_skill_dict(obj, SKILL_IDS[i]);
    }
    return ok;
}

static int has_skill(MonoObject* obj, const char* skill) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return -1;
    MonoMethod* hm = m_class_get_method(mc, "HasMasteredSkill", 1);
    if (!hm) return -1;
    MonoString* s = m_string_new(g_domain, skill);
    void* args[1];
    args[0] = s;
    MonoObject* exc = 0;
    MonoObject* r = m_runtime_invoke(hm, obj, args, &exc);
    if (exc || !r) return -1;
    return *(unsigned char*)m_object_unbox(r) ? 1 : 0;
}

// Enumerate a Components.Cmps<T> static collection without touching managed code.
static int read_cmps_ptrs(const char* fieldName, const char* tag, char* out, int outsz) {
    MonoClass* cc = cls("", "Components");
    if (!cc) return -1;
    MonoField* f = m_class_get_field(cc, fieldName);
    if (!f) return -2;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, cc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return -3;
    void* cache = *(void**)((char*)sd + m_field_get_offset(f));
    if (!cache) return -4;
    void* hls = *(void**)((char*)cache + 16);
    if (!hls) return -5;
    void* list = *(void**)((char*)hls + 24);
    if (!list) return -6;
    void* arr = *(void**)((char*)list + 16);
    int n = *(int*)((char*)list + 24);
    if (!arr || n < 0 || n > 512) return -7;
    void* data = (char*)arr + 32;
    int used = snprintf(out, outsz, "OK %s:%d", tag, n);
    for (int i = 0; i < n && used < outsz - 24; ++i) {
        void* id = *(void**)((char*)data + i * 8);
        used += snprintf(out + used, outsz - used, " %llx", (unsigned long long)(uintptr_t)id);
    }
    return n;
}

// Enumerate Components.LiveMinionIdentities without touching managed code.
static int live_ids(char* out, int outsz) {
    return read_cmps_ptrs("LiveMinionIdentities", "liveids", out, outsz);
}

// Enumerate Components.MinionResumes without touching managed code.
static int live_resumes(char* out, int outsz) {
    return read_cmps_ptrs("MinionResumes", "liveresumes", out, outsz);
}

static int skill_count(MonoObject* obj) {
    MonoClass* mc = cls("", "MinionResume");
    if (!mc || !obj) return -1;
    MonoMethod* gm = m_class_get_method(mc, "get_SkillsMastered", 0);
    if (!gm) return -1;
    MonoObject* exc = 0;
    MonoObject* r = m_runtime_invoke(gm, obj, 0, &exc);
    if (exc || !r) return -1;
    return unbox_i(r);
}

// ---------------- grid / elements ----------------
// Read the live Grid element index / mass of one cell (elementIdx is a double-buffered
// shadow array; the real backing array is one indirection deeper when the wrapper
// length equals CellCount).
static int grid_cell(int cell, int* idx, float* mass) {
    MonoClass* gc = cls("", "Grid");
    if (!gc) return -1;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, gc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return -2;
    MonoField* ef = m_class_get_field(gc, "elementIdx");
    MonoField* mf = m_class_get_field(gc, "mass");
    if (!ef || !mf) return -3;
    void* ep = *(void**)((char*)sd + m_field_get_offset(ef));
    void* mp = *(void**)((char*)sd + m_field_get_offset(mf));
    if (!ep || !mp) return -4;
    MonoField* cf = m_class_get_field(gc, "CellCount");
    int cellCount = cf ? *(int*)((char*)sd + m_field_get_offset(cf)) : 0;
    if (cellCount > 0) {
        if (*(unsigned int*)((char*)ep + 24) == (unsigned)cellCount) ep = *(void**)((char*)ep + 32);
        if (*(unsigned int*)((char*)mp + 24) == (unsigned)cellCount) mp = *(void**)((char*)mp + 32);
    }
    *idx = ((unsigned short*)ep)[cell];
    *mass = ((float*)mp)[cell];
    return 0;
}

static int element_state(int idx) {
    MonoClass* elc = cls("", "ElementLoader");
    if (!elc) return -1;
    MonoField* lf = m_class_get_field(elc, "elements");
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, elc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!lf || !sd) return -1;
    void* list = *(void**)((char*)sd + m_field_get_offset(lf));
    void* arr = list ? *(void**)((char*)list + 16) : 0;
    int n = arr ? *(int*)((char*)arr + 24) : 0;
    if (idx < 0 || idx >= n) return -1;
    void* elem = *(void**)((char*)arr + 32 + idx * 8);
    MonoClass* ec = cls("", "Element");
    MonoField* sf = ec ? m_class_get_field(ec, "state") : 0;
    if (!elem || !sf) return -1;
    // Element.State is a byte-sized flags enum (base state in low 2 bits,
    // 4/8/16 = Unbreakable/Unstable/TemperatureInsulated). Read one byte only.
    return (int)(*(unsigned char*)((char*)elem + m_field_get_offset(sf)));
}

// Dump every loaded Element: idx, hash id, state, maxMass, lowTemp, highTemp, name.
static void dump_elements(char* out, int outsz) {
    MonoClass* ec = cls("", "Element");
    MonoClass* elc = cls("", "ElementLoader");
    if (!ec || !elc) { snprintf(out, outsz, "ERR no-class"); return; }
    MonoField* fid = m_class_get_field(ec, "id");
    MonoField* fidx = m_class_get_field(ec, "idx");
    MonoField* fst = m_class_get_field(ec, "state");
    MonoField* fmm = m_class_get_field(ec, "maxMass");
    MonoField* flo = m_class_get_field(ec, "lowTemp");
    MonoField* fhi = m_class_get_field(ec, "highTemp");
    MonoField* fnm = m_class_get_field(ec, "<name>k__BackingField");
    MonoField* lf = m_class_get_field(elc, "elements");
    if (!fid || !fidx || !fst || !fmm || !flo || !fhi || !fnm || !lf) {
        snprintf(out, outsz, "ERR missing-field");
        return;
    }
    int off_id = (int)m_field_get_offset(fid), off_idx = (int)m_field_get_offset(fidx);
    int off_st = (int)m_field_get_offset(fst), off_mm = (int)m_field_get_offset(fmm);
    int off_lo = (int)m_field_get_offset(flo), off_hi = (int)m_field_get_offset(fhi), off_nm = (int)m_field_get_offset(fnm);

    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, elc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) { snprintf(out, outsz, "ERR no-static"); return; }
    void* list = *(void**)((char*)sd + m_field_get_offset(lf));
    void* arr = list ? *(void**)((char*)list + 16) : 0;
    int n = arr ? *(int*)((char*)arr + 24) : 0;
    if (!arr || n <= 0 || n > 1000) { snprintf(out, outsz, "ERR empty"); return; }
    void* data = (char*)arr + 32;

    int used = snprintf(out, outsz, "OK elems:%d", n);
    char nm[160];
    for (int i = 0; i < n && used < outsz - 96; ++i) {
        void* e = *(void**)((char*)data + i * 8);
        if (!e) continue;
        int id = *(int*)((char*)e + off_id);
        int idx = *(unsigned short*)((char*)e + off_idx);
        int state = (int)(*(unsigned char*)((char*)e + off_st));  // byte-sized flags enum
        float mm = *(float*)((char*)e + off_mm);
        float lo = *(float*)((char*)e + off_lo);
        float hi = *(float*)((char*)e + off_hi);
        nm[0] = 0;
        MonoString* ns = *(MonoString**)((char*)e + off_nm);
        copy_mono_string(ns, nm, sizeof(nm));
        if (!nm[0]) { char t[16]; snprintf(t, sizeof(t), "元素%d", idx); strncpy(nm, t, sizeof(nm) - 1); }
        used += snprintf(out + used, outsz - used, "\n%d|%d|%d|%.4g|%.4g|%.4g|%s",
                         idx, id, state, mm, lo, hi, nm);
    }
}

// Reveal fog of war on Unity's main thread (QC_REVEAL):
// 1) Reveals all discovered non-rocket worlds (plus activeWorld) by updating
//    Grid.Visible = 255, Grid.Spawnable = 255, and Grid.VisMasks = (mask & ~2) | 1
//    (clears PreventFogOfWarReveal so sealed Gravitas POI rooms unseal cleanly
//    and persist via PreventFOWRevealTracker.OnSerialize).
// 2) Invokes WorldGenSpawner.Spawnable.TrySpawn() on every unspawned object
//    inside revealed cells (volcanoes, geysers, Gravitas POI buildings/backwalls,
//    critters, plants) so they materialize immediately with zero blank rooms and
//    no reload required — and also heals saves previously revealed without Spawnable.
static int reveal_all() {
    MonoClass* gc = cls("", "Grid");
    if (!gc) return -1;
    MonoField* vf = m_class_get_field(gc, "Visible");
    MonoField* sf = m_class_get_field(gc, "Spawnable");
    MonoField* mf = m_class_get_field(gc, "VisMasks");
    MonoField* wf = m_class_get_field(gc, "WidthInCells");
    MonoField* hf = m_class_get_field(gc, "HeightInCells");
    MonoField* cf = m_class_get_field(gc, "CellCount");
    MonoField* wif = m_class_get_field(gc, "WorldIdx");
    if (!vf || !cf || !wf || !hf) return -2;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, gc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return -3;

    int gridW = *(int*)((char*)sd + m_field_get_offset(wf));
    int gridH = *(int*)((char*)sd + m_field_get_offset(hf));
    int cellCount = *(int*)((char*)sd + m_field_get_offset(cf));
    void* visArr = *(void**)((char*)sd + m_field_get_offset(vf));
    void* spArr = sf ? *(void**)((char*)sd + m_field_get_offset(sf)) : 0;
    void* mskArr = mf ? *(void**)((char*)sd + m_field_get_offset(mf)) : 0;
    void* wiArr = wif ? *(void**)((char*)sd + m_field_get_offset(wif)) : 0;
    if (!visArr) return -4;

    int n = *(int*)((char*)visArr + 24);
    if (n <= 0 || n > 10000000) return -6;
    if (cellCount > 0 && cellCount < n) n = cellCount;
    unsigned char* visData = (unsigned char*)((char*)visArr + 32);
    unsigned char* spData = 0;
    if (spArr) {
        int sn = *(int*)((char*)spArr + 24);
        if (sn >= n) spData = (unsigned char*)((char*)spArr + 32);
    }
    unsigned char* mskData = 0;
    if (mskArr) {
        int mn = *(int*)((char*)mskArr + 24);
        if (mn >= n) mskData = (unsigned char*)((char*)mskArr + 32);
    }
    unsigned char* wiData = 0;
    if (wiArr) {
        int wn = *(int*)((char*)wiArr + 24);
        if (wn >= n) wiData = (unsigned char*)((char*)wiArr + 32);
    }

    int worldsRevealed = 0;
    int cellsRevealed = 0;

    // Prefer per-world reveal using ClusterManager.Instance.m_worldContainers
    // so undiscovered Spaced Out asteroids, rocket interiors, and void padding
    // (WorldIdx == 255) are never corrupted.
    MonoClass* cmc = cls("", "ClusterManager");
    MonoField* cmif = cmc ? m_class_get_field(cmc, "Instance") : 0;
    MonoVTable* cmvt = (cmc && m_class_vtable) ? m_class_vtable(g_domain, cmc) : 0;
    void* cmsd = (cmvt && m_vtable_static_data) ? m_vtable_static_data(cmvt) : 0;
    MonoObject* cm = (cmsd && cmif) ? *(MonoObject**)((char*)cmsd + m_field_get_offset(cmif)) : 0;
    if (cm && gridW > 0 && gridH > 0) {
        MonoField* awf = m_class_get_field(cmc, "activeWorldIdx");
        MonoField* wcf = m_class_get_field(cmc, "m_worldContainers");
        int activeIdx = awf ? *(int*)((char*)cm + m_field_get_offset(awf)) : -1;
        MonoObject* wlist = wcf ? *(MonoObject**)((char*)cm + m_field_get_offset(wcf)) : 0;
        MonoClass* wcc = cls("", "WorldContainer");
        MonoField* fId = wcc ? m_class_get_field(wcc, "id") : 0;
        MonoField* fOff = wcc ? m_class_get_field(wcc, "worldOffset") : 0;
        MonoField* fSz = wcc ? m_class_get_field(wcc, "worldSize") : 0;
        MonoField* fDisc = wcc ? m_class_get_field(wcc, "isDiscovered") : 0;
        MonoField* fMod = wcc ? m_class_get_field(wcc, "isModuleInterior") : 0;
        if (wlist && fId && fOff && fSz && fDisc && fMod) {
            void* arr = *(void**)((char*)wlist + 16);
            int cnt = *(int*)((char*)wlist + 24);
            int oId = (int)m_field_get_offset(fId);
            int oOff = (int)m_field_get_offset(fOff);
            int oSz = (int)m_field_get_offset(fSz);
            int oDisc = (int)m_field_get_offset(fDisc);
            int oMod = (int)m_field_get_offset(fMod);
            if (arr && cnt > 0 && cnt < 256) {
                for (int i = 0; i < cnt; ++i) {
                    MonoObject* wc = *(MonoObject**)((char*)arr + 32 + i * 8);
                    if (!wc) continue;
                    unsigned char isMod = *(unsigned char*)((char*)wc + oMod);
                    if (isMod) continue;
                    int wid = *(int*)((char*)wc + oId);
                    if (wid < 0 || wid >= 255) continue;
                    unsigned char isDisc = *(unsigned char*)((char*)wc + oDisc);
                    if (!isDisc && wid != activeIdx) continue;
                    int ox = *(int*)((char*)wc + oOff);
                    int oy = *(int*)((char*)wc + oOff + 4);
                    int sx = *(int*)((char*)wc + oSz);
                    int sy = *(int*)((char*)wc + oSz + 4);
                    int x0 = ox < 0 ? 0 : ox;
                    int y0 = oy < 0 ? 0 : oy;
                    int x1 = ox + sx; if (x1 > gridW) x1 = gridW;
                    int y1 = oy + sy; if (y1 > gridH) y1 = gridH;
                    ++worldsRevealed;
                    for (int y = y0; y < y1; ++y) {
                        int row = y * gridW;
                        for (int x = x0; x < x1; ++x) {
                            int c = row + x;
                            if (c < 0 || c >= n) continue;
                            if (wiData && wiData[c] != (unsigned char)wid) continue;
                            visData[c] = 255;
                            if (spData) spData[c] = 255;
                            if (mskData) mskData[c] = (unsigned char)((mskData[c] & ~2) | 1);
                            ++cellsRevealed;
                        }
                    }
                }
            }
        }
    }

    // Fallback when ClusterManager has no matching worlds (e.g. pure vanilla edge case)
    if (cellsRevealed == 0) {
        for (int c = 0; c < n; ++c) {
            if (wiData && wiData[c] == 255) continue;
            visData[c] = 255;
            if (spData) spData[c] = 255;
            if (mskData) mskData[c] = (unsigned char)((mskData[c] & ~2) | 1);
            ++cellsRevealed;
        }
    }

    // Materialize every deferred WorldGenSpawner.Spawnable (volcanoes, geysers,
    // Gravitas POI buildings/backwalls, critters, plants) inside revealed cells.
    int spawned = 0, spExc = 0;
    MonoClass* sgc = cls("", "SaveGame");
    MonoField* sgif = sgc ? m_class_get_field(sgc, "Instance") : 0;
    MonoField* wgsf = sgc ? m_class_get_field(sgc, "worldGenSpawner") : 0;
    MonoVTable* sgvt = (sgc && m_class_vtable) ? m_class_vtable(g_domain, sgc) : 0;
    void* sgsd = (sgvt && m_vtable_static_data) ? m_vtable_static_data(sgvt) : 0;
    MonoObject* sg = (sgsd && sgif) ? *(MonoObject**)((char*)sgsd + m_field_get_offset(sgif)) : 0;
    MonoObject* spawner = (sg && wgsf) ? *(MonoObject**)((char*)sg + m_field_get_offset(wgsf)) : 0;
    if (spawner) {
        MonoClass* wgsc = m_object_get_class(spawner);
        MonoField* listf = wgsc ? m_class_get_field(wgsc, "spawnables") : 0;
        MonoObject* slist = listf ? *(MonoObject**)((char*)spawner + m_field_get_offset(listf)) : 0;
        if (slist) {
            void* sarr = *(void**)((char*)slist + 16);
            int scnt = *(int*)((char*)slist + 24);
            MonoMethod* mTry = 0;
            int oCell = -1, oIsSp = -1;
            if (sarr && scnt > 0 && scnt < 200000) {
                for (int i = 0; i < scnt; ++i) {
                    MonoObject* sp = *(MonoObject**)((char*)sarr + 32 + i * 8);
                    if (!sp) continue;
                    if (!mTry) {
                        MonoClass* spc = m_object_get_class(sp);
                        MonoField* fCell = spc ? m_class_get_field(spc, "<cell>k__BackingField") : 0;
                        MonoField* fSp = spc ? m_class_get_field(spc, "<isSpawned>k__BackingField") : 0;
                        mTry = spc ? m_class_get_method(spc, "TrySpawn", 0) : 0;
                        if (!fCell || !fSp || !mTry) break;
                        oCell = (int)m_field_get_offset(fCell);
                        oIsSp = (int)m_field_get_offset(fSp);
                    }
                    if (*(unsigned char*)((char*)sp + oIsSp)) continue;
                    int cell = *(int*)((char*)sp + oCell);
                    if (cell < 0 || cell >= n) continue;
                    if (spData && spData[cell] == 0) continue;
                    MonoObject* exc = 0;
                    m_runtime_invoke(mTry, sp, 0, &exc);
                    if (exc) {
                        ++spExc;
                        if (spExc <= 5) {
                            MonoClass* ec = m_object_get_class(exc);
                            logf("reveal: TrySpawn cell=%d exc=%s", cell, (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
                        }
                    } else {
                        ++spawned;
                    }
                }
            }
        }
    }

    logf("reveal_all: worlds=%d cells=%d spawned=%d exc=%d", worldsRevealed, cellsRevealed, spawned, spExc);
    return spawned;
}

// ---------------- Game.Update hook ----------------
static void game_update_hook(MonoObject* self);

static void qc_dispatch(QcCmd* c) {
    int res = 0;
    switch (c->type) {
        case QC_TECH_ALL:  { res = feature_tech_all(); logf("main tech_all:%d", res); break; }
        case QC_TECH_PATH: { res = unlock_tech_chain((MonoObject*)c->a); logf("main tech_path:%d", res); break; }
        case QC_TECH_QUEUE: { res = queue_tech((MonoObject*)c->a); logf("main tech_queue:%d", res); break; }
        case QC_COMPLETE_QUEUE: { res = complete_research_queue(); logf("main complete_queue:%d", res); break; }
        case QC_RESEARCH_COMPLETE: { res = research_complete((MonoObject*)c->a, (MonoObject*)c->b); logf("main research_complete:%d", res); break; }
        case QC_RESEARCH_RESET: { res = research_reset(); logf("main research_reset:%d", res); break; }
        case QC_RESEARCH_PATH: { res = research_complete_path((MonoObject*)c->a); logf("main research_path:%d", res); break; }
        case QC_RESEARCH_ALL: { res = research_complete_all(); logf("main research_all:%d", res); break; }
        case QC_REFRESH_PLAN: { res = refresh_plan(); logf("main refresh_plan:%d", res); break; }
        case QC_SKILL_ALL: { res = master_skill_all_main((MonoObject*)c->a); logf("main skill_all:%d", res); break; }
        case QC_SPAWN:     { res = feature_put(c->i1, c->i2, c->f1, c->f2); logf("main spawn:%d", res); break; }
        case QC_SPEED:     { res = feature_speed(c->f1); logf("main speed:%d", res); break; }
        case QC_NOTIFY:    { res = notify_tech((MonoObject*)c->a, (MonoObject*)c->b); logf("main notify:%d", res); break; }
        case QC_STRESS:    { res = set_stress_cap(c->f1); logf("main stress_cap:%.1f n:%d", c->f1, res); break; }
        case QC_MORALE:    { res = set_morale_floor(c->f1); logf("main morale_floor:%.1f n:%d", c->f1, res); break; }
        case QC_MORALE_RESUME: { res = morale_resume((MonoObject*)c->a, c->f1); logf("main morale_resume:%.1f n:%d", c->f1, res); break; }
        case QC_MORALE_EXP: { res = set_morale_exp_cap(c->f1); logf("main morale_exp_cap:%.1f n:%d", c->f1, res); break; }
        case QC_REVEAL: { res = reveal_all(); logf("main reveal:%d", res); break; }
        case QC_HELPER_CMD: { res = run_helper_exec(g_hcmd_in, g_hcmd_out, sizeof(g_hcmd_out)); logf("main helper:%d", res); break; }
        case QC_PREVIEW: { res = run_helper_preview(g_prev_in, g_prev_out, sizeof(g_prev_out)); logf("main preview:%d", res); break; }
        case QC_SURVIVAL: {
            g_survival_mask = c->i1 & 0x8FF;
            if (g_survival_mask != 0) run_helper_tick(g_survival_mask);
            res = g_survival_mask;
            logf("main survival:%d", res);
            break;
        }
        case QC_CLEANUP: {
            g_survival_mask = 0;
            g_logistics_mask = 0;
            g_printpod_lock = 0;
            if (c->i1) feature_speed(1.0f);
            if (c->i2) set_stress_cap(-1.f);
            if (c->f1 > 0.f) set_morale_floor(-1.f);
            if (c->f2 > 0.f) set_morale_exp_cap(-1.f);
            run_helper_exec("CLEANUP", 0, 0);
            logf("main cleanup spd=%d str=%d mor=%d mexp=%d", c->i1, c->i2, c->f1 > 0.f ? 1 : 0, c->f2 > 0.f ? 1 : 0);
            res = 1;
            break;
        }
    }
    if (c->seq) {
        g_cmd_result = res;
        InterlockedExchange(&g_cmd_done_seq, c->seq);
        if (g_cmd_done_evt) SetEvent(g_cmd_done_evt);
    }
}

static void game_update_hook(MonoObject* self) {
    if (self && self != g_game_inst) {
        if (g_game_inst && g_logistics_mask) {
            g_logistics_mask = 0;
            run_helper_exec("LOGISTICS_RESET", 0, 0);
            logf("logistics: reset on new game instance");
        }
        g_game_inst = self;
        ensure_game_main_thread();
    } else {
        g_game_inst = self;
    }
    QcCmd c;
    while (qc_dequeue(&c)) qc_dispatch(&c);
    if (InterlockedExchange(&g_pending_disconnect_cleanup, 0) != 0) {
        QcCmd cc; memset(&cc, 0, sizeof(cc)); cc.type = QC_CLEANUP;
        cc.i1 = 1; cc.i2 = 1; cc.f1 = 1.f; cc.f2 = 1.f;
        qc_dispatch(&cc);
    }
    unsigned int f = (unsigned int)(++g_frame);
    if ((f & 31u) == 0u) {
        if (g_stress_cap >= 0.f) clamp_stress_all(g_stress_cap);
        int tickMask = g_survival_mask | (g_printpod_lock ? 256 : 0) | g_logistics_mask;
        run_helper_tick(tickMask);
    } else if ((f & 7u) == 0u) {
        run_helper_tick(0);
    }
    ((void(*)(MonoObject*))g_game_update_tramp)(self);
}

static bool install_game_update_hook() {
    if (g_game_update_tramp) return true;
    MonoClass* gc = cls("", "Game");
    MonoMethod* um = gc ? m_class_get_method(gc, "Update", 0) : 0;
    if (!um || !m_compile_method) { logf("hook: no Game.Update"); return false; }
    unsigned char* code = (unsigned char*)m_compile_method(um);
    if (!code) { logf("hook: no code"); return false; }

    int need = 14;                 // FF 25 imm32 + 8-byte absolute address
    int total = 0;
    while (total < need) {
        int l = insn_len(code + total);
        if (l < 0) { logf("hook: undecodable opcode at +%d (0x%02x)", total, code[total]); return false; }
        total += l;
    }
    logf("hook: prologue %d bytes at %p", total, code);

    void* mem = VirtualAlloc(0, 256, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!mem) { logf("hook: VirtualAlloc failed"); return false; }
    unsigned char* tramp = (unsigned char*)mem;
    memcpy(tramp, code, total);
    tramp[total] = 0xFF; tramp[total + 1] = 0x25;
    *(int*)(tramp + total + 2) = 0;
    *(void**)(tramp + total + 6) = (void*)(code + total);

    DWORD oldp = 0;
    if (!VirtualProtect(code, total, PAGE_EXECUTE_READWRITE, &oldp)) {
        logf("hook: VirtualProtect failed");
        VirtualFree(mem, 0, MEM_RELEASE);
        return false;
    }
    code[0] = 0xFF; code[1] = 0x25;
    *(int*)(code + 2) = 0;
    *(void**)(code + 6) = (void*)game_update_hook;
    VirtualProtect(code, total, oldp, &oldp);
    FlushInstructionCache(GetCurrentProcess(), code, total);
    FlushInstructionCache(GetCurrentProcess(), tramp, total + 14);

    g_game_update_tramp = tramp;
    logf("hook: Game.Update installed code=%p tramp=%p", code, tramp);
    return true;
}

static int refresh_plan() {
    MonoClass* pc = cls("", "PlanScreen");
    if (!pc) return -1;
    MonoField* inf = m_class_get_field(pc, "<Instance>k__BackingField");
    if (!inf) return -1;
    MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, pc) : 0;
    void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
    if (!sd) return -1;
    MonoObject* inst = *(MonoObject**)((char*)sd + m_field_get_offset(inf));
    if (!inst) return -2;

    MonoObject* exc = 0;

    // 1) Clear PlanScreen._researchedDefs cache so IsDefResearched re-queries
    //    Db.Get().TechItems.IsTechItemComplete for every BuildingDef.
    MonoField* rdf = m_class_get_field(pc, "_researchedDefs");
    if (rdf) {
        MonoObject* dict = *(MonoObject**)((char*)inst + m_field_get_offset(rdf));
        if (dict) {
            MonoMethod* clr = m_class_get_method(m_object_get_class(dict), "Clear", 0);
            if (clr) { exc = 0; m_runtime_invoke(clr, dict, 0, &exc); }
        }
    }

    // 2) Refresh every ToggleEntry in PlanScreen.toggleEntries so locked
    //    categories (Automation, Shipping, Rocketry, Medicine, etc.) mark
    //    _areAnyRequiredTechItemsAvailable = true.
    MonoField* tef = m_class_get_field(pc, "toggleEntries");
    if (tef) {
        MonoObject* list = *(MonoObject**)((char*)inst + m_field_get_offset(tef));
        if (list) {
            void* arr = *(void**)((char*)list + 16);
            int n = *(int*)((char*)list + 24);
            if (arr && n > 0 && n < 256) {
                MonoMethod* teRef = 0;
                for (int i = 0; i < n; ++i) {
                    MonoObject* te = *(MonoObject**)((char*)arr + 32 + i * 8);
                    if (!te) continue;
                    if (!teRef) teRef = m_class_get_method(m_object_get_class(te), "Refresh", 0);
                    if (teRef) { exc = 0; m_runtime_invoke(teRef, te, 0, &exc); }
                }
            }
        }
    }

    // 3) Recompute _buildableStatesByID for ALL BuildingDefs immediately.
    MonoMethod* rbs = m_class_get_method(pc, "RefreshBuildableStates", 1);
    if (rbs) {
        unsigned char force = 1;
        void* a[1] = { &force };
        exc = 0;
        m_runtime_invoke(rbs, inst, a, &exc);
        if (exc) {
            MonoClass* ec = m_object_get_class(exc);
            logf("refresh_plan: RefreshBuildableStates exc=%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
        }
    }

    // 4) Force all category buttons and building toggles to refresh immediately.
    MonoMethod* fuc = m_class_get_method(pc, "ForceUpdateAllCategoryToggles", 1);
    if (fuc) {
        void* a[1] = { 0 };
        exc = 0;
        m_runtime_invoke(fuc, inst, a, &exc);
    }

    MonoMethod* rf = m_class_get_method(pc, "Refresh", 0);
    if (!rf) return -3;
    exc = 0;
    m_runtime_invoke(rf, inst, 0, &exc);
    if (exc) {
        MonoClass* ec = m_object_get_class(exc);
        logf("refresh_plan: Refresh exc=%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
        return -4;
    }
    MonoMethod* fr = m_class_get_method(pc, "ForceRefreshAllBuildingToggles", 0);
    if (fr) {
        exc = 0;
        m_runtime_invoke(fr, inst, 0, &exc);
        if (exc) {
            MonoClass* ec = m_object_get_class(exc);
            logf("refresh_plan: toggles exc=%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
            return -5;
        }
    }
    return 1;
}

static void reply_sync(char* out, int outsz, QcCmd c, int timeoutMs) {
    int res = 0;
    int st = qc_run_sync(c, timeoutMs, &res);
    if (st == 1) {
        if (res >= 0) snprintf(out, outsz, "OK done:%d", res);
        else snprintf(out, outsz, "ERR fail:%d", res);
    } else if (st == 0) {
        snprintf(out, outsz, "ERR main-timeout");
    } else if (st == -2) {
        snprintf(out, outsz, "ERR not-in-save");
    } else {
        snprintf(out, outsz, "ERR queue:%d", st);
    }
}

static MonoImage* g_helper_img = 0;
static MonoMethod* g_helper_preview = 0;
static MonoMethod* g_helper_starmap = 0;
static MonoMethod* g_helper_exec_main = 0;
static MonoMethod* g_helper_tick_main = 0;
static MonoMethod* g_helper_exec_menu = 0;
static char g_helper_path[512] = {0};

static int invoke_helper_str(MonoMethod* m, const char* inStr, char* outBuf, int outCap) {
    if (!m) {
        if (outBuf && outCap > 0) snprintf(outBuf, outCap, "ERR no-helper");
        return -1;
    }
    MonoString* ms = m_string_new(g_domain, inStr ? inStr : "");
    if (!ms) {
        if (outBuf && outCap > 0) snprintf(outBuf, outCap, "ERR string");
        return -2;
    }
    void* a[1] = { ms };
    MonoObject* exc = 0;
    MonoObject* ret = m_runtime_invoke(m, 0, a, &exc);
    if (exc) {
        char eb[512] = {0};
        MonoClass* ec = m_object_get_class(exc);
        MonoMethod* ts = ec ? find_method_chain(ec, "ToString", 0) : 0;
        if (ts) {
            MonoObject* exc2 = 0;
            MonoObject* er = m_runtime_invoke(ts, exc, 0, &exc2);
            if (er && !exc2) copy_mono_string((MonoString*)er, eb, sizeof(eb));
        }
        if (!eb[0]) snprintf(eb, sizeof(eb), "%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
        logf("helper exc: %s", eb);
        if (outBuf && outCap > 0) snprintf(outBuf, outCap, "ERR exc:%s", eb);
        return -3;
    }
    if (!ret) {
        if (outBuf && outCap > 0) snprintf(outBuf, outCap, "ERR null-ret");
        return -4;
    }
    if (outBuf && outCap > 0) {
        copy_mono_string((MonoString*)ret, outBuf, outCap);
        if (!outBuf[0]) snprintf(outBuf, outCap, "ERR empty-ret");
    }
    return 1;
}

static int run_helper_exec(const char* inStr, char* outBuf, int outCap) {
    return invoke_helper_str(g_helper_exec_main, inStr, outBuf, outCap);
}

static int run_helper_preview(const char* inStr, char* outBuf, int outCap) {
    return invoke_helper_str(g_helper_preview, inStr, outBuf, outCap);
}

static int run_helper_starmap(const char* inStr, char* outBuf, int outCap) {
    return invoke_helper_str(g_helper_starmap, inStr, outBuf, outCap);
}

static void run_helper_tick(int mask) {
    if (!g_helper_tick_main) return;
    void* a[1] = { &mask };
    MonoObject* exc = 0;
    m_runtime_invoke(g_helper_tick_main, 0, a, &exc);
    if (exc) {
        MonoClass* ec = m_object_get_class(exc);
        logf("helper_tick exc=%s", (ec && m_class_get_name) ? m_class_get_name(ec) : "?");
    }
}

// ---------------- tech catalog (read-only) ----------------
// Copies Tech.Resource.Id into out. Returns 1 when a non-empty id was written.
static int tech_id_copy(MonoObject* tech, char* out, int outsz) {
    if (out && outsz > 0) out[0] = 0;
    if (!tech) return 0;
    int idoff = id_offset_for_obj(tech);
    if (idoff < 0) return 0;
    copy_mono_string(*(MonoString**)((char*)tech + idoff), out, outsz);
    return out[0] ? 1 : 0;
}

// Iterates Db.Get().Techs.resources (same authoritative list as research_complete_all)
// and reports id + prerequisite id. Pure field reads, no dictionary access, safe on
// the pipe thread.
static void dump_techs(char* out, int outsz) {
    MonoClass* dbc = cls("", "Db");
    MonoMethod* dbget = dbc ? m_class_get_method(dbc, "Get", 0) : 0;
    if (!dbget) { snprintf(out, outsz, "ERR no-db"); return; }
    MonoObject* exc = 0;
    MonoObject* db = m_runtime_invoke(dbget, 0, 0, &exc);
    if (exc || !db) { snprintf(out, outsz, "ERR no-db-instance"); return; }
    MonoField* tsf = m_class_get_field(dbc, "Techs");
    MonoObject* techsDb = tsf ? *(MonoObject**)((char*)db + m_field_get_offset(tsf)) : 0;
    if (!techsDb) { snprintf(out, outsz, "ERR no-techs-db"); return; }
    MonoField* resf = find_field_chain(m_object_get_class(techsDb), "resources");
    MonoObject* list = resf ? *(MonoObject**)((char*)techsDb + m_field_get_offset(resf)) : 0;
    if (!list) { snprintf(out, outsz, "ERR no-tech-list"); return; }
    void* arr = *(void**)((char*)list + 16);
    int n = *(int*)((char*)list + 24);
    if (!arr || n <= 0 || n > 1024) { snprintf(out, outsz, "ERR empty"); return; }

    MonoClass* tc = cls("", "Tech");
    MonoField* rqf = tc ? m_class_get_field(tc, "requiredTech") : 0;
    int reqoff = rqf ? (int)m_field_get_offset(rqf) : -1;

    // Build rows into a scratch buffer first, then emit "OK techs:N\n" + rows in one
    // pass. The old code patched the header in place and left stale bytes behind
    // ("OK techs:100" -> "OK techs:000"); this can never leave residue.
    static char scratch[32768];
    int used = 0;
    int count = 0;
    for (int i = 0; i < n; ++i) {
        MonoObject* tech = *(MonoObject**)((char*)arr + 32 + i * 8);
        if (!tech_has_valid_id(tech)) continue;
        char id[96];
        if (!tech_id_copy(tech, id, sizeof(id))) continue;
        char req[96];
        req[0] = 0;
        if (reqoff >= 0) {
            MonoObject* rt = *(MonoObject**)((char*)tech + reqoff);
            tech_id_copy(rt, req, sizeof(req));
        }
        int need = (int)strlen(id) + (int)strlen(req) + 3;
        if (used + need >= (int)sizeof(scratch)) break;
        used += snprintf(scratch + used, sizeof(scratch) - used, "%s\t%s\n", id, req);
        ++count;
    }

    char head[48];
    int hlen = snprintf(head, sizeof(head), "OK techs:%d\n", count);
    int total = hlen + used;
    if (total > outsz - 1) total = outsz - 1;
    if (total < 0) total = 0;
    if (out && outsz > 0) {
        int copyHead = hlen < total ? hlen : total;
        int copyRows = total - copyHead;
        memcpy(out, head, (size_t)copyHead);
        if (copyRows > used) copyRows = used;
        if (copyRows > 0) memcpy(out + copyHead, scratch, (size_t)copyRows);
        out[total] = 0;
    }
    logf("TECHLIST: db=%d valid=%d used=%d reply=%s", n, count, used, (count > 0 ? "ok" : "empty"));
}

// Resolve a Tech object by its Resource.Id from the authoritative Techs list.
static MonoObject* tech_by_id(const char* want) {
    if (!want || !want[0]) return 0;
    MonoClass* dbc = cls("", "Db");
    MonoMethod* dbget = dbc ? m_class_get_method(dbc, "Get", 0) : 0;
    if (!dbget) return 0;
    MonoObject* exc = 0;
    MonoObject* db = m_runtime_invoke(dbget, 0, 0, &exc);
    if (exc || !db) return 0;
    MonoField* tsf = m_class_get_field(dbc, "Techs");
    MonoObject* techsDb = tsf ? *(MonoObject**)((char*)db + m_field_get_offset(tsf)) : 0;
    if (!techsDb) return 0;
    MonoField* resf = find_field_chain(m_object_get_class(techsDb), "resources");
    MonoObject* list = resf ? *(MonoObject**)((char*)techsDb + m_field_get_offset(resf)) : 0;
    if (!list) return 0;
    void* arr = *(void**)((char*)list + 16);
    int n = *(int*)((char*)list + 24);
    if (!arr || n <= 0 || n > 1024) return 0;
    for (int i = 0; i < n; ++i) {
        MonoObject* tech = *(MonoObject**)((char*)arr + 32 + i * 8);
        if (!tech_has_valid_id(tech)) continue;
        char id[96];
        if (!tech_id_copy(tech, id, sizeof(id))) continue;
        if (!_stricmp(id, want)) return tech;
    }
    return 0;
}

// ---------------- command dispatch ----------------
static void proc_cmd(char* buf, char* out, int outsz) {
    // trim
    while (*buf == ' ' || *buf == '\r' || *buf == '\n') memmove(buf, buf + 1, strlen(buf) + 1);
    size_t l = strlen(buf);
    while (l && (buf[l - 1] == ' ' || buf[l - 1] == '\r' || buf[l - 1] == '\n')) buf[--l] = 0;

    if (g_runtime_mode == 0) {
        if (GetModuleHandleA("mono-2.0-bdwgc.dll")) g_runtime_mode = 1;
        else if (GetModuleHandleA("coreclr.dll")) g_runtime_mode = 2;
    }

    if (g_runtime_mode == 2) {
        if (!_stricmp(buf, "PING")) {
            if (!g_coreclr_ready) init_coreclr();
            if (g_coreclr_ready) snprintf(out, outsz, "OK ready coreclr");
            else snprintf(out, outsz, "ERR not-ready");
            return;
        }
        if (!_strnicmp(buf, "LOADHELPER ", 11)) {
            const char* pargs = buf + 11;
            while (*pargs == ' ') ++pargs;
            coreclr_load_helper(pargs, out, outsz);
            return;
        }
        if (!_stricmp(buf, "SAVESTATE") && !g_coreclr_dispatch) {
            snprintf(out, outsz, "OK loading");
            return;
        }
        coreclr_call(buf, out, outsz);
        return;
    }

    if (!_stricmp(buf, "PING")) {
        if (!g_ready) { init(); }
        // Only install Game.Update hook after World.Instance exists (save loaded),
        // so Game..cctor is guaranteed to run on Unity's real main thread.
        if (g_ready && !g_game_update_tramp && world_instance()) { install_game_update_hook(); }
        if (g_ready) { snprintf(out, outsz, "OK ready"); }
        else snprintf(out, outsz, "ERR not-ready");
        return;
    }
    if (!_stricmp(buf, "CAPS")) {
        // Static capability handshake: pure bookkeeping, no Mono call, safe in menu and in save.
        if (!g_ready) { init(); }
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        const char* feats = "geysertooltip,immigrantsreroll,dupeprofiles,nomanualdelivery,efficientsupply,betterinfocards,gasoverlay,mapoverlay,automationoverlay";
        int hook = g_game_update_tramp ? 1 : 0;
        int helper = g_helper_exec_main ? 1 : 0;
        int save = world_instance() ? 1 : 0;
        snprintf(out, outsz, "OK proto:1|queue:1|hook:%d|helper:%d|save:%d|features:%s",
                 hook, helper, save, feats[0] ? feats : "-");
        logf("CAPS: hook=%d helper=%d save=%d features=%s", hook, helper, save, feats[0] ? feats : "-");
        return;
    }
    if (!_strnicmp(buf, "LOADHELPER ", 11)) {
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        const char* rawPath = buf + 11;
        while (*rawPath == ' ') ++rawPath;
        char pathOnly[512];
        const char* bar = strchr(rawPath, '|');
        if (bar) {
            size_t plen = (size_t)(bar - rawPath);
            if (plen >= sizeof(pathOnly)) plen = sizeof(pathOnly) - 1;
            memcpy(pathOnly, rawPath, plen);
            pathOnly[plen] = 0;
        } else {
            strncpy(pathOnly, rawPath, sizeof(pathOnly) - 1);
            pathOnly[sizeof(pathOnly) - 1] = 0;
        }
        const char* path = pathOnly;
        if (!path[0]) { snprintf(out, outsz, "ERR args"); return; }
        if (g_helper_preview && !_stricmp(g_helper_path, path)) {
            snprintf(out, outsz, "OK loaded");
            return;
        }
        if (!m_domain_assembly_open || !m_assembly_get_image) {
            snprintf(out, outsz, "ERR no-open-api");
            return;
        }
        MonoAssembly* ha = m_domain_assembly_open(g_domain, path);
        if (!ha) {
            logf("LOADHELPER: open failed path=%s", path);
            snprintf(out, outsz, "ERR open-failed");
            return;
        }
        MonoImage* hi = m_assembly_get_image(ha);
        MonoClass* ec = hi ? m_class_from_name(hi, "ONIPreviewHelper", "Entry") : 0;
        MonoMethod* em = ec ? m_class_get_method(ec, "GeneratePreview", 1) : 0;
        if (!hi || !ec || !em) {
            logf("LOADHELPER: missing entry hi=%p ec=%p em=%p", hi, ec, em);
            snprintf(out, outsz, "ERR missing-entry");
            return;
        }
        g_helper_img = hi;
        g_helper_preview = em;
        g_helper_starmap = m_class_get_method(ec, "GenerateStarmap", 1);
        g_helper_exec_main = m_class_get_method(ec, "ExecMainThread", 1);
        g_helper_tick_main = m_class_get_method(ec, "TickMainThread", 1);
        g_helper_exec_menu = m_class_get_method(ec, "ExecMenuThread", 1);
        strncpy(g_helper_path, path, sizeof(g_helper_path) - 1);
        g_helper_path[sizeof(g_helper_path) - 1] = 0;
        logf("LOADHELPER: ok img=%p prev=%p main=%p tick=%p menu=%p",
             hi, em, g_helper_exec_main, g_helper_tick_main, g_helper_exec_menu);
        snprintf(out, outsz, "OK loaded");
        return;
    }
    if (!_strnicmp(buf, "STARMAP ", 8)) {
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        if (world_instance()) { snprintf(out, outsz, "ERR in-save"); return; }
        if (!g_helper_starmap) { snprintf(out, outsz, "ERR no-helper"); return; }
        const char* pargs = buf + 8;
        while (*pargs == ' ') ++pargs;
        invoke_helper_str(g_helper_starmap, pargs, out, outsz);
        return;
    }
    if (!_strnicmp(buf, "PREVIEW ", 8)) {
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        const char* pargs = buf + 8;
        while (*pargs == ' ') ++pargs;
        if (world_instance()) {
            if (!g_game_update_tramp && !install_game_update_hook()) {
                snprintf(out, outsz, "ERR no-hook");
                return;
            }
            if (!g_helper_preview) {
                snprintf(out, outsz, "ERR no-helper");
                return;
            }
            strncpy(g_prev_in, pargs, sizeof(g_prev_in) - 1);
            g_prev_in[sizeof(g_prev_in) - 1] = 0;
            g_prev_out[0] = 0;
            QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_PREVIEW;
            int res = 0;
            int st = qc_run_sync(c, 40000, &res);
            if (st == 1) {
                strncpy(out, g_prev_out, outsz - 1);
                out[outsz - 1] = 0;
            } else if (st == 0) {
                snprintf(out, outsz, "ERR preview-timeout");
            } else if (st == -2) {
                snprintf(out, outsz, "ERR not-in-save");
            } else {
                snprintf(out, outsz, "ERR queue:%d", st);
            }
            return;
        }
        invoke_helper_str(g_helper_preview, pargs, out, outsz);
        return;
    }
    if (!_strnicmp(buf, "MENUCMD ", 8)) {
        // Gate strictly on World.Instance == null (never touch Game class while on Main Menu).
        if (world_instance()) {
            snprintf(out, outsz, "ERR in-save");
            return;
        }
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        const char* pargs = buf + 8;
        while (*pargs == ' ') ++pargs;
        invoke_helper_str(g_helper_exec_menu, pargs, out, outsz);
        return;
    }
    if (!_strnicmp(buf, "HELPERCMD ", 10)) {
        if (!g_game_update_tramp) {
            if (!world_instance()) { snprintf(out, outsz, "ERR not-in-save"); return; }
            if (!install_game_update_hook()) { snprintf(out, outsz, "ERR no-hook"); return; }
        }
        if (!g_helper_exec_main) { snprintf(out, outsz, "ERR no-helper"); return; }
        const char* pargs = buf + 10;
        while (*pargs == ' ') ++pargs;
        strncpy(g_hcmd_in, pargs, sizeof(g_hcmd_in) - 1);
        g_hcmd_in[sizeof(g_hcmd_in) - 1] = 0;
        g_hcmd_out[0] = 0;
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_HELPER_CMD;
        int res = 0;
        // 复核 BR-04/PB-01：客户端 RunHelperCmd 最长等到 25s（TECHICONS 等），服务端必须
        // 不先于客户端超时，否则会误报失败且迟到任务继续执行/覆盖共享 g_hcmd_in。
        int st = qc_run_sync(c, 30000, &res);
        if (st == 1) {
            strncpy(out, g_hcmd_out, outsz - 1);
            out[outsz - 1] = 0;
        } else if (st == 0) {
            snprintf(out, outsz, "ERR main-timeout");
        } else if (st == -2) {
            snprintf(out, outsz, "ERR not-in-save");
        } else {
            snprintf(out, outsz, "ERR queue:%d", st);
        }
        return;
    }
    if (!_strnicmp(buf, "PRINTPODLOCK ", 12)) {
        if (!g_game_update_tramp) {
            if (!world_instance()) { snprintf(out, outsz, "ERR not-in-save"); return; }
            if (!install_game_update_hook()) { snprintf(out, outsz, "ERR no-hook"); return; }
        }
        if (!g_helper_tick_main) { snprintf(out, outsz, "ERR no-helper"); return; }
        g_printpod_lock = atoi(buf + 12) ? 1 : 0;
        snprintf(out, outsz, "OK done:%d", g_printpod_lock);
        return;
    }
    if (!_strnicmp(buf, "LOGISTICSMASK ", 14)) {
        if (!g_game_update_tramp) {
            if (!world_instance()) { snprintf(out, outsz, "ERR not-in-save"); return; }
            if (!install_game_update_hook()) { snprintf(out, outsz, "ERR no-hook"); return; }
        }
        if (!g_helper_tick_main) { snprintf(out, outsz, "ERR no-helper"); return; }
        g_logistics_mask = atoi(buf + 14) & (512 | 1024);
        snprintf(out, outsz, "OK done:%d", g_logistics_mask);
        return;
    }
    if (!_strnicmp(buf, "SURVIVAL", 8)) {
        if (!g_game_update_tramp) {
            if (!world_instance()) { snprintf(out, outsz, "ERR not-in-save"); return; }
            if (!install_game_update_hook()) { snprintf(out, outsz, "ERR no-hook"); return; }
        }
        if (!g_helper_tick_main) { snprintf(out, outsz, "ERR no-helper"); return; }
        int mask = atoi(buf + 8);
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SURVIVAL; c.i1 = mask;
        reply_sync(out, outsz, c, 3000);
        return;
    }
    if (!_stricmp(buf, "SAVESTATE")) {
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "OK loading"); return; }
        // Check World.Instance FIRST — World..cctor has zero thread dependence.
        // Do NOT touch Game's vtable/static data while on the main menu!
        if (!world_instance()) {
            g_game_inst = 0;
            snprintf(out, outsz, "OK menu");
            return;
        }
        if (!g_game_update_tramp && !install_game_update_hook()) {
            snprintf(out, outsz, "OK loading");
            return;
        }
        // Wait until Unity's main thread has entered Game.Update at least once
        // (and ensure_game_main_thread has verified Game.MainThread).
        if (!g_game_inst) { snprintf(out, outsz, "OK loading"); return; }
        MonoObject* g = game_instance();
        MonoObject* r = research_instance();
        if (!g || !r) { snprintf(out, outsz, "OK menu"); return; }
        MonoClass* gc = cls("", "Grid");
        MonoClass* pc = cls("", "PlayerController");
        if (!gc || !pc) { snprintf(out, outsz, "OK menu"); return; }
        MonoVTable* gvt = m_class_vtable ? m_class_vtable(g_domain, gc) : 0;
        void* gsd = (gvt && m_vtable_static_data) ? m_vtable_static_data(gvt) : 0;
        MonoField* wf = m_class_get_field(gc, "WidthInCells");
        MonoField* cf = m_class_get_field(gc, "CellCount");
        MonoField* ef = m_class_get_field(gc, "elementIdx");
        MonoField* mf = m_class_get_field(gc, "mass");
        if (!gsd || !wf || !cf || !ef || !mf) { snprintf(out, outsz, "OK menu"); return; }
        int w = *(int*)((char*)gsd + m_field_get_offset(wf));
        int cells = *(int*)((char*)gsd + m_field_get_offset(cf));
        void* ep = *(void**)((char*)gsd + m_field_get_offset(ef));
        void* mp = *(void**)((char*)gsd + m_field_get_offset(mf));
        if (w <= 0 || cells <= 0 || !ep || !mp) { snprintf(out, outsz, "OK menu"); return; }
        MonoVTable* pvt = m_class_vtable ? m_class_vtable(g_domain, pc) : 0;
        void* psd = (pvt && m_vtable_static_data) ? m_vtable_static_data(pvt) : 0;
        MonoField* pif = m_class_get_field(pc, "<Instance>k__BackingField");
        void* pl = (psd && pif) ? *(void**)((char*)psd + m_field_get_offset(pif)) : 0;
        if (!pl) { snprintf(out, outsz, "OK menu"); return; }
        snprintf(out, outsz, "OK insave game:%llx w:%d h:%d",
                 (unsigned long long)(uintptr_t)g, w, cells / w);
        return;
    }
    if (!_stricmp(buf, "ELEMENTS")) { dump_elements(out, outsz); return; }
    if (!_stricmp(buf, "REVEAL")) {
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_REVEAL;
        reply_sync(out, outsz, c, 8000);
        return;
    }
    if (!strncmp(buf, "STRESS", 6)) {
        float cap = (float)atof(buf + 6);
        if (cap < 0.f) cap = -1.f;
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_STRESS; c.f1 = cap;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    // NOTE: MORALERESUME / MORALEEXP must be checked BEFORE MORALE — both start
    // with "MORALE" and would otherwise be misparsed as MORALE.
    if (!_strnicmp(buf, "MORALEEXP", 9)) {
        float cap = (float)atof(buf + 9);
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_MORALE_EXP; c.f1 = cap;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    if (!_strnicmp(buf, "MORALERESUME ", 13)) {
        unsigned long long a = 0; float floor = 0;
        if (sscanf(buf + 13, "%llx %f", &a, &floor) != 2) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_MORALE_RESUME; c.a = (uintptr_t)a; c.f1 = floor;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    if (!strncmp(buf, "MORALE", 6)) {
        float floor = (float)atof(buf + 6);
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_MORALE; c.f1 = floor;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    if (!_stricmp(buf, "TECH_ALL")) {
        int n = feature_tech_all();
        snprintf(out, outsz, n < 0 ? "ERR tech" : "OK tech:%d", n); return;
    }
    if (!_stricmp(buf, "TECHALL")) {
        int n = feature_tech_all();
        snprintf(out, outsz, n < 0 ? "ERR techall:%d" : "OK techall:%d", n); return;
    }
    if (!_stricmp(buf, "TECHLIST")) {
        if (!g_ready) init();
        if (!g_ready) { snprintf(out, outsz, "ERR not-ready"); return; }
        if (!world_instance()) { snprintf(out, outsz, "ERR not-in-save"); return; }
        dump_techs(out, outsz);
        logf("TECHLIST: reply head=%.24s bytes=%d", out, (int)strlen(out));
        return;
    }
    if (!_strnicmp(buf, "QUEUETECHID ", 12)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        const char* id = buf + 12;
        while (*id == ' ') ++id;
        if (!id[0]) { snprintf(out, outsz, "ERR args"); return; }
        MonoObject* tech = tech_by_id(id);
        if (!tech) {
            logf("QUEUETECHID: not-found id=%s", id);
            snprintf(out, outsz, "ERR no-tech");
            return;
        }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_TECH_QUEUE; c.a = (uintptr_t)tech;
        int qok = qc_enqueue(c);
        logf("QUEUETECHID: id=%s queued=%d", id, qok);
        snprintf(out, outsz, qok ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "QUEUETECH ", 9)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0;
        if (sscanf(buf + 9, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_TECH_QUEUE; c.a = (uintptr_t)a;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_stricmp(buf, "COMPLETEQUEUE")) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_COMPLETE_QUEUE;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_stricmp(buf, "RESETRESEARCH")) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_RESEARCH_RESET;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_stricmp(buf, "RESEARCHALL")) {
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_RESEARCH_ALL;
        reply_sync(out, outsz, c, 4500);
        return;
    }
    if (!_stricmp(buf, "RESEARCHPATHCUR")) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        MonoObject* tech = current_selected_tech();
        if (!tech) { snprintf(out, outsz, "ERR no-selection"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_RESEARCH_PATH; c.a = (uintptr_t)tech;
        reply_sync(out, outsz, c, 3500);
        return;
    }
    if (!_strnicmp(buf, "CLEANUP ", 8)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        int spd = 0, str = 0, mor = 0, mexp = 0;
        if (sscanf(buf + 8, "%d %d %d %d", &spd, &str, &mor, &mexp) < 3) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_CLEANUP;
        c.i1 = spd; c.i2 = str; c.f1 = mor ? 1.f : 0.f; c.f2 = mexp ? 1.f : 0.f;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "RESEARCHCOMPLETE ", 17)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0, b = 0;
        if (sscanf(buf + 17, "%llx %llx", &a, &b) != 2) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_RESEARCH_COMPLETE; c.a = (uintptr_t)a; c.b = (uintptr_t)b;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "RESEARCHPATH ", 13)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0;
        if (sscanf(buf + 13, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_RESEARCH_PATH; c.a = (uintptr_t)a;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_stricmp(buf, "TECHCOMPLETE")) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR hook"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_TECH_ALL;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_stricmp(buf, "SKILL_ADD")) {
        int n = 0;
        // +1 skill point for every duplicant: handled fully by the trainer (XP write);
        // bridge-side fallback uses ForceAddSkillPoint on the main thread.
        MonoClass* mc = cls("", "MinionResume");
        MonoMethod* fa = mc ? m_class_get_method(mc, "ForceAddSkillPoint", 0) : 0;
        if (fa) {
            int cnt = collect_live_minions();
            for (int i = 0; i < cnt; ++i) {
                MonoClass* mic = m_object_get_class(g_minions[i]);
                MonoField* rf = mic ? m_class_get_field(mic, "resume") : 0;
                if (!rf) rf = mic ? m_class_get_field(mic, "Resume") : 0;
                MonoObject* res = rf ? *(MonoObject**)((char*)g_minions[i] + m_field_get_offset(rf)) : 0;
                if (!res) continue;
                MonoObject* exc = 0;
                m_runtime_invoke(fa, res, 0, &exc);
                if (!exc) ++n;
            }
        }
        snprintf(out, outsz, n < 0 ? "ERR skilladd" : "OK skilladd:%d", n); return;
    }
    if (!_stricmp(buf, "SKILL_ALL")) {
        int n = 0;
        int cnt = collect_live_minions();
        for (int i = 0; i < cnt; ++i) {
            MonoClass* mic = m_object_get_class(g_minions[i]);
            MonoField* rf = mic ? m_class_get_field(mic, "resume") : 0;
            MonoObject* res = rf ? *(MonoObject**)((char*)g_minions[i] + m_field_get_offset(rf)) : 0;
            if (!res) continue;
            n += master_skill_all_main(res);
        }
        snprintf(out, outsz, n < 0 ? "ERR skillall" : "OK skillall:%d", n); return;
    }
    if (!strncmp(buf, "SPEED", 5)) {
        float s = (float)atof(buf + 5);
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SPEED; c.f1 = s;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    if (!strncmp(buf, "SPAWN", 5)) {
        char elem[64] = {0}; int radius = 2; float mass = 1000.f, temp = 293.15f;
        sscanf(buf + 5, "%63s %d %f %f", elem, &radius, &mass, &temp);
        if (radius < 0) radius = 0; if (radius > 30) radius = 30;
        int hash = 0;
        for (int i = 0; i < ELEMENT_HASH_COUNT; ++i) {
            if (!_stricmp(elem, ELEMENT_HASHES[i].name)) { hash = ELEMENT_HASHES[i].value; break; }
        }
        int n = feature_put(0, hash, mass, temp);
        snprintf(out, outsz, n >= 0 ? "OK spawn:%d" : "ERR spawn:%d", n); return;
    }
    if (!_stricmp(buf, "REFRESHPLAN")) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_REFRESH_PLAN;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "SWAPDICT ", 9)) {
        unsigned long long a = 0;
        if (sscanf(buf + 9, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SKILL_ALL; c.a = (uintptr_t)a;
        reply_sync(out, outsz, c, 4000);
        return;
    }
    if (!_strnicmp(buf, "MASTERALL ", 10)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0;
        if (sscanf(buf + 10, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SKILL_ALL; c.a = (uintptr_t)a;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "HASSKILL ", 9)) {
        unsigned long long a = 0; char sk[96] = {0};
        if (sscanf(buf + 9, "%llx %95s", &a, sk) != 2) { snprintf(out, outsz, "ERR args"); return; }
        int n = has_skill((MonoObject*)(uintptr_t)a, sk);
        snprintf(out, outsz, "OK hasskill:%d", n);
        return;
    }
    if (!_strnicmp(buf, "SKILLCOUNT ", 11)) {
        unsigned long long a = 0;
        if (sscanf(buf + 11, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        int n = skill_count((MonoObject*)(uintptr_t)a);
        snprintf(out, outsz, "OK skillcount:%d", n); return;
    }
    if (!_strnicmp(buf, "NOTIFY ", 7)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0, b = 0;
        if (sscanf(buf + 7, "%llx %llx", &a, &b) != 2) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_NOTIFY; c.a = (uintptr_t)a; c.b = (uintptr_t)b;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "SCREENCOUNT ", 12)) {
        unsigned long long a = 0;
        if (sscanf(buf + 12, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        MonoClass* rsc = cls("", "ResearchScreen");
        MonoField* emf = rsc ? m_class_get_field(rsc, "entryMap") : 0;
        if (!emf) { snprintf(out, outsz, "ERR no-entrymap"); return; }
        MonoObject* map = *(MonoObject**)((char*)(uintptr_t)a + m_field_get_offset(emf));
        if (!map) { snprintf(out, outsz, "OK screencount:0"); return; }
        MonoClass* mc = m_object_get_class(map);
        MonoMethod* gc = m_class_get_method(mc, "get_Count", 0);
        MonoObject* exc = 0;
        MonoObject* r = gc ? m_runtime_invoke(gc, map, 0, &exc) : 0;
        int n = (r && !exc) ? *(int*)m_object_unbox(r) : -1;
        snprintf(out, outsz, "OK screencount:%d", n);
        return;
    }
    if (!_strnicmp(buf, "TECHPATH ", 9)) {
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        unsigned long long a = 0;
        if (sscanf(buf + 9, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_TECH_PATH; c.a = (uintptr_t)a;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "NAME ", 5)) {
        unsigned long long a = 0;
        if (sscanf(buf + 5, "%llx", &a) != 1) { snprintf(out, outsz, "ERR args"); return; }
        MonoObject* ident = (MonoObject*)(uintptr_t)a;
        MonoClass* mic = cls("", "MinionIdentity");
        if (!mic) { snprintf(out, outsz, "ERR no-class"); return; }
        char nb[512];
        nb[0] = 0;
        MonoObject* exc = 0;
        // 1) MinionIdentity.GetProperName() forwards to selectable.GetProperName()
        //    and can NRE when the selectable component is missing.
        MonoField* sf = m_class_get_field(mic, "selectable");
        MonoObject* sel = sf ? *(MonoObject**)((char*)ident + m_field_get_offset(sf)) : 0;
        if (sel) {
            MonoClass* sc = m_object_get_class(sel);
            MonoMethod* gp = find_method_chain(sc, "GetProperName", 0);
            if (gp) {
                exc = 0;
                MonoObject* r = m_runtime_invoke(gp, sel, 0, &exc);
                if (r && !exc) copy_mono_string((MonoString*)r, nb, sizeof(nb));
            }
        }
        // 2) identity-level GetProperName (safe path when selectable exists).
        if (!nb[0]) {
            MonoMethod* gp = m_class_get_method(mic, "GetProperName", 0);
            exc = 0;
            MonoObject* r = gp ? m_runtime_invoke(gp, ident, 0, &exc) : 0;
            if (r && !exc) copy_mono_string((MonoString*)r, nb, sizeof(nb));
        }
        // 3) raw name field.
        if (!nb[0]) {
            MonoField* nf = m_class_get_field(mic, "name");
            if (nf) copy_mono_string(*(MonoString**)((char*)ident + m_field_get_offset(nf)), nb, sizeof(nb));
        }
        // 4) localized name via Strings.Get(nameStringKey).
        if (!nb[0]) {
            MonoField* nkf = m_class_get_field(mic, "<nameStringKey>k__BackingField");
            MonoString* key = nkf ? *(MonoString**)((char*)ident + m_field_get_offset(nkf)) : 0;
            if (key) {
                MonoClass* strc = cls("", "Strings");
                MonoMethod* get = strc ? m_class_get_method(strc, "Get", 1) : 0;
                if (get) {
                    void* ga[1]; ga[0] = key;
                    exc = 0;
                    MonoObject* r = m_runtime_invoke(get, 0, ga, &exc);
                    if (r && !exc) copy_mono_string((MonoString*)r, nb, sizeof(nb));
                }
            }
        }
        // Also report the duplicant model (e.g. "Bionic") so the trainer can
        // label unnamed duplicants meaningfully.
        char model[64];
        model[0] = 0;
        MonoField* mdf = m_class_get_field(mic, "model");
        MonoObject* tag = mdf ? *(MonoObject**)((char*)ident + m_field_get_offset(mdf)) : 0;
        if (tag) {
            MonoClass* tagc = m_object_get_class(tag);
            if (tagc) {
                MonoMethod* tostr = find_method_chain(tagc, "ToString", 0);
                if (tostr) {
                    exc = 0;
                    MonoObject* r = m_runtime_invoke(tostr, tag, 0, &exc);
                    if (r && !exc) copy_mono_string((MonoString*)r, model, sizeof(model));
                }
                if (!model[0]) {
                    MonoField* nf = m_class_get_field(tagc, "Name");
                    if (!nf) nf = m_class_get_field(tagc, "<Name>k__BackingField");
                    if (nf) copy_mono_string(*(MonoString**)((char*)tag + m_field_get_offset(nf)), model, sizeof(model));
                }
            }
        }
        logf("NAME %p name='%s' model='%s'", ident, nb, model);
        snprintf(out, outsz, "OK name:%s|model:%s", nb, model);
        return;
    }
    if (!_strnicmp(buf, "LIVEIDS", 7)) {
        int n = live_ids(out, outsz);
        if (n < 0) snprintf(out, outsz, "ERR liveids:%d", n);
        return;
    }
    if (!_strnicmp(buf, "LIVERESUMES", 11)) {
        int n = live_resumes(out, outsz);
        if (n < 0) snprintf(out, outsz, "ERR liveresumes:%d", n);
        return;
    }
    if (!_strnicmp(buf, "CELLINFO ", 9)) {
        int cell = 0; int idx = -1; float mass = 0;
        if (sscanf(buf + 9, "%d", &cell) != 1) { snprintf(out, outsz, "ERR args"); return; }
        int r = grid_cell(cell, &idx, &mass);
        if (r != 0) { snprintf(out, outsz, "ERR cellinfo:%d", r); return; }
        int st = element_state(idx);
        snprintf(out, outsz, "OK cell idx:%d mass:%.3f state:%d", idx, mass, st);
        return;
    }
    if (!_strnicmp(buf, "PUTSAFE ", 8)) {
        int cell = 0, hash = 0; float mass = 1000.f, temp = 293.15f;
        if (sscanf(buf + 8, "%d %d %f %f", &cell, &hash, &mass, &temp) < 2) {
            snprintf(out, outsz, "ERR args"); return;
        }
        int idx = -1; float cmass = 0;
        int r = grid_cell(cell, &idx, &cmass);
        if (r != 0) { snprintf(out, outsz, "ERR cellinfo:%d", r); return; }
        int st = element_state(idx);
        // Element.State base phase: 0 vacuum / 1 gas / 2 liquid / 3 solid (flags 4/8/16).
        // Reject only solid cells; (st == 1) used to wrongly reject plain gas cells.
        if ((st & 3) == 3) { snprintf(out, outsz, "ERR solid idx:%d", idx); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SPAWN;
        c.i1 = cell; c.i2 = hash; c.f1 = mass; c.f2 = temp;
        reply_sync(out, outsz, c, 2500);
        return;
    }
    if (!_strnicmp(buf, "PUT ", 4)) {
        int cell = 0, hash = 0; float mass = 1000.f, temp = 293.15f;
        if (sscanf(buf + 4, "%d %d %f %f", &cell, &hash, &mass, &temp) < 2) {
            snprintf(out, outsz, "ERR args"); return;
        }
        if (!g_game_update_tramp) { snprintf(out, outsz, "ERR no-hook"); return; }
        QcCmd c; memset(&c, 0, sizeof(c)); c.type = QC_SPAWN;
        c.i1 = cell; c.i2 = hash; c.f1 = mass; c.f2 = temp;
        snprintf(out, outsz, qc_enqueue(c) ? "OK queued" : "ERR queue-full");
        return;
    }
    if (!_strnicmp(buf, "FILL ", 5)) {
        int cell = 0, hash = 0, radius = 2, width = 0, cellCount = 0;
        float mass = 1000.f, temp = 293.15f;
        if (sscanf(buf + 5, "%d %d %d %d %d %f %f", &cell, &hash, &radius, &width, &cellCount, &mass, &temp) < 5) {
            snprintf(out, outsz, "ERR args"); return;
        }
        if (width <= 0 || radius < 0 || radius > 30) { snprintf(out, outsz, "ERR range"); return; }
        int cx = cell % width, cy = cell / width, placed = 0;
        for (int dy = -radius; dy <= radius; ++dy) {
            for (int dx = -radius; dx <= radius; ++dx) {
                int gx = cx + dx, gy = cy + dy;
                if (gx < 0 || gx >= width || gy < 0) continue;
                int c = gy * width + gx;
                if (c < 0 || (cellCount > 0 && c >= cellCount)) continue;
                if (feature_put(c, hash, mass, temp) > 0) ++placed;
            }
        }
        snprintf(out, outsz, "OK fill:%d", placed);
        return;
    }
    if (!_strnicmp(buf, "VTABLE ", 7)) {
        char cn[64] = {0};
        if (sscanf(buf + 7, "%63s", cn) != 1) { snprintf(out, outsz, "ERR args"); return; }
        MonoClass* c = cls_dotted(cn);
        if (!c) { snprintf(out, outsz, "ERR no-class"); return; }
        MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, c) : 0;
        if (!vt) { snprintf(out, outsz, "ERR no-vtable"); return; }
        snprintf(out, outsz, "OK vtable %p", vt);
        return;
    }
    if (!_strnicmp(buf, "FIELD ", 6)) {
        char cn[64] = {0}, fn[64] = {0};
        if (sscanf(buf + 6, "%63s %63s", cn, fn) != 2) { snprintf(out, outsz, "ERR args"); return; }
        MonoClass* c = cls_dotted(cn);
        if (!c) { snprintf(out, outsz, "ERR no-class"); return; }
        MonoField* f = m_class_get_field(c, fn);
        if (!f) { snprintf(out, outsz, "ERR no-field"); return; }
        snprintf(out, outsz, "OK field %s@%d", fn, (int)m_field_get_offset(f));
        return;
    }
    if (!_strnicmp(buf, "STATIC ", 7)) {
        char cn[64] = {0}, fn[64] = {0};
        if (sscanf(buf + 7, "%63s %63s", cn, fn) != 2) { snprintf(out, outsz, "ERR args"); return; }
        MonoClass* c = cls_dotted(cn);
        if (!c) { snprintf(out, outsz, "ERR no-class"); return; }
        MonoField* f = m_class_get_field(c, fn);
        if (!f) { snprintf(out, outsz, "ERR no-field"); return; }
        MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, c) : 0;
        void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
        if (!sd) { snprintf(out, outsz, "ERR no-static"); return; }
        // Return the ADDRESS of the static field (base + offset); the trainer
        // reads the field's value from that address via ReadProcessMemory.
        snprintf(out, outsz, "OK static %p off:%d",
                 (char*)sd + (int)m_field_get_offset(f), (int)m_field_get_offset(f));
        return;
    }
    if (!_strnicmp(buf, "INFO ", 5)) {
        char cn[64] = {0};
        if (sscanf(buf + 5, "%63s", cn) != 1) { snprintf(out, outsz, "ERR args"); return; }
        MonoClass* c = cls("", cn);
        if (!c) { snprintf(out, outsz, "ERR no-class"); return; }
        MonoVTable* vt = m_class_vtable ? m_class_vtable(g_domain, c) : 0;
        void* sd = (vt && m_vtable_static_data) ? m_vtable_static_data(vt) : 0;
        snprintf(out, outsz, "OK info klass:%p vt:%p static:%p size:%d", c, vt, sd,
                 (int)(m_class_instance_size ? m_class_instance_size(c) : 0));
        return;
    }
    snprintf(out, outsz, "ERR unknown");
}

// ---------------- client PID watchdog & pipe server ----------------
// NOTE: Bridge.Cmd() opens a short-lived named pipe per RPC, so closing a pipe
// connection MUST NOT be treated as trainer exit. Watch the actual client process
// handle via KERNEL32 APIs and clean up only when the trainer exits unexpectedly.
typedef BOOL (WINAPI *PFN_GetNamedPipeClientProcessId)(HANDLE, PULONG);
static PFN_GetNamedPipeClientProcessId g_pfnGetNamedPipeClientProcessId = 0;
static volatile LONG g_npcpid_resolved = 0;
static CRITICAL_SECTION g_client_cs;
static DWORD g_client_pid = 0;
static DWORD g_clean_exit_pid = 0;
static HANDLE g_client_proc = 0;
static HANDLE g_client_wake_evt = 0;
static volatile LONG g_client_watch_started = 0;

static void trigger_client_disconnect_cleanup(DWORD exitedPid) {
    logf("client_watch: trainer pid=%lu exited unexpectedly -> cleanup", (unsigned long)exitedPid);
    g_survival_mask = 0;
    g_logistics_mask = 0;
    g_printpod_lock = 0;
    g_stress_cap = -1.f;
    if (g_runtime_mode == 2) {
        if (g_coreclr_dispatch) {
            char tmp[256];
            coreclr_call("__CLIENT_DISCONNECTED__", tmp, sizeof(tmp));
        }
    } else if (g_game_update_tramp) {
        // Defer QC_CLEANUP to game_update_hook (no Mono calls or g_qc_head race off-thread).
        InterlockedExchange(&g_pending_disconnect_cleanup, 1);
    }
}

static DWORD WINAPI client_watch_thread(void* p) {
    (void)p;
    for (;;) {
        HANDLE hWatch = 0;
        DWORD watchPid = 0;
        EnterCriticalSection(&g_client_cs);
        if (g_client_proc && g_client_pid) {
            if (DuplicateHandle(GetCurrentProcess(), g_client_proc, GetCurrentProcess(),
                                &hWatch, SYNCHRONIZE, FALSE, 0)) {
                watchPid = g_client_pid;
            } else {
                hWatch = 0;
            }
        }
        LeaveCriticalSection(&g_client_cs);

        if (!hWatch) {
            if (g_client_wake_evt) WaitForSingleObject(g_client_wake_evt, INFINITE);
            else Sleep(250);
            continue;
        }

        HANDLE hs[2] = { hWatch, g_client_wake_evt };
        DWORD r = WaitForMultipleObjects(2, hs, FALSE, INFINITE);
        CloseHandle(hWatch);

        if (r == WAIT_OBJECT_0) {
            bool shouldCleanup = false;
            bool cleanExit = false;
            EnterCriticalSection(&g_client_cs);
            if (g_client_pid == watchPid) {
                cleanExit = (g_clean_exit_pid == watchPid);
                shouldCleanup = !cleanExit;
                g_client_pid = 0;
                g_clean_exit_pid = 0;
                if (g_client_proc) {
                    CloseHandle(g_client_proc);
                    g_client_proc = 0;
                }
            }
            LeaveCriticalSection(&g_client_cs);

            if (shouldCleanup)
                trigger_client_disconnect_cleanup(watchPid);
            else if (cleanExit)
                logf("client_watch: trainer pid=%lu exited cleanly", (unsigned long)watchPid);
        }
    }
    return 0;
}

static void register_pipe_client(HANDLE hPipe, DWORD* outPid) {
    if (outPid) *outPid = 0;
    if (InterlockedCompareExchange(&g_npcpid_resolved, 1, 0) == 0) {
        HMODULE k32 = GetModuleHandleA("kernel32.dll");
        if (k32) {
            g_pfnGetNamedPipeClientProcessId =
                (PFN_GetNamedPipeClientProcessId)GetProcAddress(k32, "GetNamedPipeClientProcessId");
        }
    }
    if (!g_pfnGetNamedPipeClientProcessId) return;
    ULONG cpidUl = 0;
    if (!g_pfnGetNamedPipeClientProcessId(hPipe, &cpidUl)) return;
    DWORD cpid = (DWORD)cpidUl;
    if (cpid == 0 || cpid == GetCurrentProcessId()) return;
    if (outPid) *outPid = cpid;

    EnterCriticalSection(&g_client_cs);
    if (cpid == g_client_pid && g_client_proc != 0) {
        LeaveCriticalSection(&g_client_cs);
        return;
    }
    HANDLE hp = OpenProcess(SYNCHRONIZE, FALSE, cpid);
    if (g_client_proc) {
        CloseHandle(g_client_proc);
        g_client_proc = 0;
    }
    g_client_pid = cpid;
    g_client_proc = hp;
    g_clean_exit_pid = 0;
    LeaveCriticalSection(&g_client_cs);

    if (hp != 0) {
        if (InterlockedCompareExchange(&g_client_watch_started, 1, 0) == 0) {
            HANDLE th = CreateThread(0, 0, client_watch_thread, 0, 0, 0);
            if (th) CloseHandle(th);
            else InterlockedExchange(&g_client_watch_started, 0);
        }
        if (g_client_wake_evt) SetEvent(g_client_wake_evt);
    }
}

static void note_client_command(DWORD cpid, const char* cmd) {
    if (cpid == 0 || !cmd) return;
    EnterCriticalSection(&g_client_cs);
    if (cpid == g_client_pid) {
        if (!_strnicmp(cmd, "CLEANUP", 7)) {
            g_clean_exit_pid = cpid;
        } else {
            g_clean_exit_pid = 0;
            InterlockedExchange(&g_pending_disconnect_cleanup, 0);
        }
    }
    LeaveCriticalSection(&g_client_cs);
}

// NOTE: do NOT mono_thread_detach around the blocking pipe waits. Detach runs
// Mono thread cleanup (finalizers etc.) on this thread; SimDLL native code
// reached that way asserts thread affinity and raises a fatal SimDLL crash
// (2026-11-24 12:56 dump: pipe_gc_detach -> mono_thread_detach -> SimDLL fatal).
// The thread stays attached for the whole pipe loop, as in all verified builds.
static DWORD WINAPI pipe_thread(void* p) {
    InitializeCriticalSection(&g_client_cs);
    g_client_wake_evt = CreateEventA(0, FALSE, FALSE, 0);
    char name[256];
    HMODULE base = 0;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                       (LPCSTR)(uintptr_t)pipe_thread, &base);
    snprintf(name, sizeof(name), "\\\\.\\pipe\\oni_trainer_%lu_%llx",
             (unsigned long)GetCurrentProcessId(), (unsigned long long)(uintptr_t)base);
    logf("pipe: %s", name);
    HANDLE h = INVALID_HANDLE_VALUE;
    for (;;) {
        if (h == INVALID_HANDLE_VALUE) {
            h = CreateNamedPipeA(name, PIPE_ACCESS_DUPLEX,
                                 PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT,
                                 1, 65536, 65536, 0, 0);
            if (h == INVALID_HANDLE_VALUE) { Sleep(250); continue; }
        }
        if (!ConnectNamedPipe(h, 0) && GetLastError() != ERROR_PIPE_CONNECTED) {
            CloseHandle(h);
            h = INVALID_HANDLE_VALUE;
            continue;
        }
        DWORD cpid = 0;
        register_pipe_client(h, &cpid);
        for (;;) {
            // 复核 BR-03：消息模式管道按消息返回；原先 2048 字节缓冲会把 >2047 字节的
            // PREVIEW/BATCHPOI 等负载当作断线。与客户端 64K 读写缓冲对齐。
            char buf[65536];
            DWORD n = 0;
            if (!ReadFile(h, buf, sizeof(buf) - 1, &n, 0) || n == 0) break;
            buf[n] = 0;
            note_client_command(cpid, buf);
            char out[65536];
            proc_cmd(buf, out, sizeof(out));
            DWORD w = 0;
            if (!WriteFile(h, out, (DWORD)strlen(out) + 1, &w, 0)) break;
        }
        DisconnectNamedPipe(h);
    }
    return 0;
}

// ---------------- entry ----------------
static DWORD WINAPI worker(void* p) {
    logf("worker start pid=%lu", (unsigned long)GetCurrentProcessId());
    g_cmd_done_evt = CreateEventA(0, TRUE, FALSE, 0);
    // If injected early during game startup, wait briefly for Mono or CoreCLR.
    for (int i = 0; i < 60 && !g_ready && !g_coreclr_ready; ++i) {
        if (GetModuleHandleA("mono-2.0-bdwgc.dll")) {
            g_runtime_mode = 1;
            init();
        } else if (GetModuleHandleA("coreclr.dll")) {
            g_runtime_mode = 2;
            init_coreclr();
        }
        if (!g_ready && !g_coreclr_ready) Sleep(250);
    }
    logf("init done mode=%d ready=%d coreclr=%d", g_runtime_mode, g_ready, g_coreclr_ready);
    if (g_runtime_mode == 1 && g_ready && world_instance()) {
        logf("hook preinstall=%d", install_game_update_hook());
    }
    pipe_thread(0);
    return 0;
}

BOOL APIENTRY DllMain(HMODULE h, DWORD reason, LPVOID reserved) {
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(h);
        HANDLE th = CreateThread(0, 0, worker, 0, 0, 0);
        if (th) CloseHandle(th);
    }
    return TRUE;
}
