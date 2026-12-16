// Linux x86_64 headless Mono host for ONI-Trainer headless WorldGen screening & indexing.
// Loads Oxygen Not Included's libmonobdwgc-2.0.so and registers minimal Unity InternalCall stubs.
// Usage: ONIWorldGenWorker "<gameDir>" "<helperDllPath>"

#include <dlfcn.h>
#include <fcntl.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <time.h>
#include <unistd.h>
#include <vector>

typedef struct _MonoDomain MonoDomain;
typedef struct _MonoAssembly MonoAssembly;
typedef struct _MonoImage MonoImage;
typedef struct _MonoClass MonoClass;
typedef struct _MonoMethod MonoMethod;
typedef struct _MonoObject MonoObject;
typedef struct _MonoString MonoString;

struct ManagedSpanWrapper {
    void* begin;
    int32_t length;
};

struct Vec2 {
    float x;
    float y;
};

static MonoDomain* (*p_mono_jit_init_version)(const char* root_domain_name, const char* runtime_version);
static void (*p_mono_set_dirs)(const char* assembly_dir, const char* config_dir);
static void (*p_mono_set_assemblies_path)(const char* path);
static void (*p_mono_config_parse)(const char* filename);
static void (*p_mono_dllmap_insert)(MonoImage* assembly, const char* dll, const char* func, const char* tdll, const char* tfunc);
static void (*p_mono_add_internal_call)(const char* name, const void* method);
static MonoAssembly* (*p_mono_domain_assembly_open)(MonoDomain* domain, const char* name);
static MonoImage* (*p_mono_assembly_get_image)(MonoAssembly* assembly);
static MonoClass* (*p_mono_class_from_name)(MonoImage* image, const char* name_space, const char* name);
static MonoMethod* (*p_mono_class_get_method_from_name)(MonoClass* klass, const char* name, int param_count);
static MonoObject* (*p_mono_runtime_invoke)(MonoMethod* method, void* obj, void** params, MonoObject** exc);
static MonoString* (*p_mono_string_new)(MonoDomain* domain, const char* text);
static char* (*p_mono_string_to_utf8)(MonoString* s);
static MonoString* (*p_mono_object_to_string)(MonoObject* obj, MonoObject** exc);
static void* (*p_mono_object_unbox)(MonoObject* obj);
static void (*p_mono_free)(void* ptr);

static MonoDomain* g_domain = nullptr;
static char g_streamingAssets[2048];
static char g_dataPath[2048];
static char g_tempPath[2048];
static char g_logPath[2100];
static struct timespec g_startTs;
static uint32_t g_rngState = 0x12345678u;
static bool g_debugLog = false;

static void StripTrailingSlashes(char* s) {
    size_t n = strlen(s);
    while (n > 1 && s[n - 1] == '/') {
        s[--n] = '\0';
    }
}

// Unity's ManagedSpanWrapper always expects UTF-16 code units (uint16_t), NOT Linux 32-bit wchar_t.
static void FillSpanUtf16FromUtf8(ManagedSpanWrapper* ret, const char* src) {
    if (!ret) return;
    if (!src || !*src) {
        ret->begin = nullptr;
        ret->length = 0;
        return;
    }

    std::vector<uint16_t> u16;
    u16.reserve(strlen(src) + 1);
    const unsigned char* p = (const unsigned char*)src;
    while (*p) {
        uint32_t cp = 0;
        if (*p < 0x80u) {
            cp = *p++;
        } else if ((*p & 0xE0u) == 0xC0u && (p[1] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x1Fu) << 6) | (uint32_t)(p[1] & 0x3Fu);
            p += 2;
        } else if ((*p & 0xF0u) == 0xE0u && (p[1] & 0xC0u) == 0x80u && (p[2] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x0Fu) << 12) | ((uint32_t)(p[1] & 0x3Fu) << 6) | (uint32_t)(p[2] & 0x3Fu);
            p += 3;
        } else if ((*p & 0xF8u) == 0xF0u && (p[1] & 0xC0u) == 0x80u && (p[2] & 0xC0u) == 0x80u && (p[3] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x07u) << 18) | ((uint32_t)(p[1] & 0x3Fu) << 12) |
                 ((uint32_t)(p[2] & 0x3Fu) << 6) | (uint32_t)(p[3] & 0x3Fu);
            p += 4;
        } else {
            cp = 0xFFFDu;
            ++p;
        }

        if (cp <= 0xFFFFu) {
            u16.push_back((uint16_t)cp);
        } else {
            cp -= 0x10000u;
            u16.push_back((uint16_t)(0xD800u + (cp >> 10)));
            u16.push_back((uint16_t)(0xDC00u + (cp & 0x3FFu)));
        }
    }

    size_t count = u16.size();
    uint16_t* buf = (uint16_t*)malloc((count + 1) * sizeof(uint16_t));
    if (!buf) {
        ret->begin = nullptr;
        ret->length = 0;
        return;
    }
    if (count > 0) memcpy(buf, u16.data(), count * sizeof(uint16_t));
    buf[count] = 0;
    ret->begin = buf;
    ret->length = (int32_t)count;
}

// ---------------- Unity InternalCall stubs ----------------

static void* icall_Malloc(int32_t size) {
    return malloc(size > 0 ? (size_t)size : 1);
}

static void icall_Free(void* ptr) {
    if (ptr) free(ptr);
}

static void icall_App_get_streamingAssetsPath_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, g_streamingAssets);
}

static void icall_App_get_dataPath_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, g_dataPath);
}

static void icall_App_get_persistentDataPath_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, g_tempPath);
}

static void icall_App_get_temporaryCachePath_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, g_tempPath);
}

static void icall_App_get_consoleLogPath_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, g_logPath);
}

static void icall_App_get_unityVersion_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, "2022.3.50f1");
}

static void icall_App_get_version_Injected(ManagedSpanWrapper* ret) {
    FillSpanUtf16FromUtf8(ret, "1.0.0");
}

static void icall_App_get_emptyString_Injected(ManagedSpanWrapper* ret) {
    if (ret) { ret->begin = nullptr; ret->length = 0; }
}

static uint8_t icall_App_get_isPlaying() { return 1; }
static uint8_t icall_App_get_isEditor() { return 0; }
static uint8_t icall_App_get_isBatchMode() { return 1; }
static int32_t icall_App_get_platform() { return 16; } // RuntimePlatform.LinuxPlayer
static int32_t icall_App_get_systemLanguage() { return 10; } // English
static uint8_t icall_App_HasARGV_Injected(void*) { return 0; }
static void icall_App_SetLogCallbackDefined(uint8_t) {}
static uint8_t icall_App_IsPlaying_Injected(void*) { return 1; }

static void icall_Debug_Internal_Log_Injected(int32_t level, int32_t options, ManagedSpanWrapper* msg, void* obj) {
    (void)options; (void)obj;
    if (!g_debugLog || !msg || !msg->begin || msg->length <= 0) return;

    const uint16_t* u16 = (const uint16_t*)msg->begin;
    int32_t len = msg->length;
    std::vector<char> utf8;
    utf8.reserve((size_t)len * 3 + 1);
    for (int32_t i = 0; i < len; ++i) {
        uint32_t cp = u16[i];
        if (cp >= 0xD800u && cp <= 0xDBFFu && (i + 1) < len) {
            uint32_t lo = u16[i + 1];
            if (lo >= 0xDC00u && lo <= 0xDFFFu) {
                cp = 0x10000u + (((cp - 0xD800u) << 10) | (lo - 0xDC00u));
                ++i;
            }
        }
        if (cp < 0x80u) {
            utf8.push_back((char)cp);
        } else if (cp < 0x800u) {
            utf8.push_back((char)(0xC0u | (cp >> 6)));
            utf8.push_back((char)(0x80u | (cp & 0x3Fu)));
        } else if (cp < 0x10000u) {
            utf8.push_back((char)(0xE0u | (cp >> 12)));
            utf8.push_back((char)(0x80u | ((cp >> 6) & 0x3Fu)));
            utf8.push_back((char)(0x80u | (cp & 0x3Fu)));
        } else {
            utf8.push_back((char)(0xF0u | (cp >> 18)));
            utf8.push_back((char)(0x80u | ((cp >> 12) & 0x3Fu)));
            utf8.push_back((char)(0x80u | ((cp >> 6) & 0x3Fu)));
            utf8.push_back((char)(0x80u | (cp & 0x3Fu)));
        }
    }
    utf8.push_back('\0');
    fprintf(stderr, "[Unity:%d] %s\n", level, utf8.data());
    fflush(stderr);
}

static void icall_Debug_Internal_LogException_Injected(MonoObject* ex, void* obj) {
    (void)obj;
    if (!g_debugLog || !ex) return;
    MonoObject* exc2 = nullptr;
    MonoString* ms = p_mono_object_to_string(ex, &exc2);
    if (ms) {
        char* u8 = p_mono_string_to_utf8(ms);
        if (u8) {
            fprintf(stderr, "[UnityExc] %s\n", u8);
            fflush(stderr);
            p_mono_free(u8);
        }
    }
}

static double ElapsedSeconds() {
    struct timespec now;
    clock_gettime(CLOCK_MONOTONIC, &now);
    return (double)(now.tv_sec - g_startTs.tv_sec) + (double)(now.tv_nsec - g_startTs.tv_nsec) / 1e9;
}

static float icall_Time_sinceStartFloat() { return (float)ElapsedSeconds(); }
static double icall_Time_sinceStartDouble() { return ElapsedSeconds(); }
static float icall_Time_get_timeScale() { return 1.0f; }
static void icall_Time_set_timeScale(float) {}
static uint8_t icall_Time_get_inFixedTimeStep() { return 0; }
static int32_t icall_Time_get_frameCount() { return 1; }

static uint32_t NextRng32() {
    uint32_t x = g_rngState ? g_rngState : 0x6D2B79F5u;
    x ^= x << 13;
    x ^= x >> 17;
    x ^= x << 5;
    g_rngState = x;
    return x;
}

static void icall_Random_InitState(int32_t seed) {
    g_rngState = seed ? (uint32_t)seed : 0x6D2B79F5u;
}

static int32_t icall_Random_get_seed() { return (int32_t)g_rngState; }
static void icall_Random_set_seed(int32_t s) { icall_Random_InitState(s); }

static float icall_Random_get_value() {
    return (float)(NextRng32() & 0x00FFFFFFu) / 16777216.0f;
}

static float icall_Random_RangeFloat(float minV, float maxV) {
    return minV + (maxV - minV) * icall_Random_get_value();
}

static int32_t icall_Random_RangeInt(int32_t minV, int32_t maxV) {
    if (maxV <= minV) return minV;
    uint32_t span = (uint32_t)(maxV - minV);
    return minV + (int32_t)(NextRng32() % span);
}

static void icall_Random_GetRandomUnitCircle(Vec2* out) {
    if (!out) return;
    float a = icall_Random_get_value() * 6.283185307f;
    out->x = cosf(a);
    out->y = sinf(a);
}

static void icall_Random_GetRandomUnitSphere(Vec2* ret) {
    if (!ret) return;
    ret->x = 0.0f;
    ret->y = 1.0f;
}

static void icall_Object_GetName_Injected(void* self, ManagedSpanWrapper* ret) {
    (void)self;
    if (ret) { ret->begin = nullptr; ret->length = 0; }
}

static void icall_Object_SetName_Injected(void*, void*) {}
static uint8_t icall_Object_False1(void*) { return 0; }
static uint8_t icall_Object_CurrentThreadIsMainThread() { return 1; }
static int32_t icall_Object_GetOffsetOfInstanceIDInCPlusPlusObject() { return 16; }
static void icall_Object_Destroy(void*, float) {}
static void icall_Object_DestroyImmediate(void*, uint8_t) {}
static void icall_Object_DontDestroyOnLoad(void*) {}
static int32_t icall_Object_GetHideFlags(void*) { return 0; }
static void icall_Object_SetHideFlags(void*, int32_t) {}
static void icall_ScriptableObject_Create(void*) {}

static uint8_t icall_PlayerPrefs_HasKey(void*) { return 0; }
static uint8_t icall_PlayerPrefs_TrySet(void*, int32_t) { return 1; }
static int32_t icall_PlayerPrefs_GetInt(void*, int32_t defVal) { return defVal; }
static float icall_PlayerPrefs_GetFloat(void*, float defVal) { return defVal; }
static void icall_PlayerPrefs_GetString(void*, void*, ManagedSpanWrapper* ret) {
    if (ret) { ret->begin = nullptr; ret->length = 0; }
}
static void icall_PlayerPrefs_Void() {}
static void icall_PlayerPrefs_DeleteKey(void*) {}

static float icall_Mathf_GammaToLinear(float v) {
    if (v <= 0.04045f) return v / 12.92f;
    return powf((v + 0.055f) / 1.055f, 2.4f);
}

static float icall_Mathf_LinearToGamma(float v) {
    if (v <= 0.0031308f) return v * 12.92f;
    return 1.055f * powf(v, 1.0f / 2.4f) - 0.055f;
}

static float icall_Mathf_PerlinNoise(float x, float y) {
    uint32_t h = (uint32_t)(sinf(x * 12.9898f + y * 78.233f) * 43758.5453f);
    return (float)(h & 0xFFFFu) / 65535.0f;
}

static void RegisterInternalCalls() {
    auto R = [](const char* name, const void* fn) {
        p_mono_add_internal_call(name, fn);
    };

    R("UnityEngine.Bindings.BindingsAllocator::Malloc", (const void*)icall_Malloc);
    R("UnityEngine.Bindings.BindingsAllocator::Free", (const void*)icall_Free);
    R("UnityEngine.Bindings.BindingsAllocator::FreeNativeOwnedMemory", (const void*)icall_Free);

    R("UnityEngine.Application::get_streamingAssetsPath_Injected", (const void*)icall_App_get_streamingAssetsPath_Injected);
    R("UnityEngine.Application::get_dataPath_Injected", (const void*)icall_App_get_dataPath_Injected);
    R("UnityEngine.Application::get_persistentDataPath_Injected", (const void*)icall_App_get_persistentDataPath_Injected);
    R("UnityEngine.Application::get_temporaryCachePath_Injected", (const void*)icall_App_get_temporaryCachePath_Injected);
    R("UnityEngine.Application::get_consoleLogPath_Injected", (const void*)icall_App_get_consoleLogPath_Injected);
    R("UnityEngine.Application::get_unityVersion_Injected", (const void*)icall_App_get_unityVersion_Injected);
    R("UnityEngine.Application::get_version_Injected", (const void*)icall_App_get_version_Injected);
    R("UnityEngine.Application::get_buildGUID_Injected", (const void*)icall_App_get_emptyString_Injected);
    R("UnityEngine.Application::get_identifier_Injected", (const void*)icall_App_get_emptyString_Injected);
    R("UnityEngine.Application::get_productName_Injected", (const void*)icall_App_get_emptyString_Injected);
    R("UnityEngine.Application::get_companyName_Injected", (const void*)icall_App_get_emptyString_Injected);
    R("UnityEngine.Application::get_isPlaying", (const void*)icall_App_get_isPlaying);
    R("UnityEngine.Application::get_isEditor", (const void*)icall_App_get_isEditor);
    R("UnityEngine.Application::get_isBatchMode", (const void*)icall_App_get_isBatchMode);
    R("UnityEngine.Application::get_platform", (const void*)icall_App_get_platform);
    R("UnityEngine.Application::get_systemLanguage", (const void*)icall_App_get_systemLanguage);
    R("UnityEngine.Application::HasARGV_Injected", (const void*)icall_App_HasARGV_Injected);
    R("UnityEngine.Application::SetLogCallbackDefined", (const void*)icall_App_SetLogCallbackDefined);
    R("UnityEngine.Application::IsPlaying_Injected", (const void*)icall_App_IsPlaying_Injected);

    R("UnityEngine.DebugLogHandler::Internal_Log_Injected", (const void*)icall_Debug_Internal_Log_Injected);
    R("UnityEngine.DebugLogHandler::Internal_LogException_Injected", (const void*)icall_Debug_Internal_LogException_Injected);

    R("UnityEngine.Time::get_time", (const void*)icall_Time_sinceStartFloat);
    R("UnityEngine.Time::get_unscaledTime", (const void*)icall_Time_sinceStartFloat);
    R("UnityEngine.Time::get_realtimeSinceStartup", (const void*)icall_Time_sinceStartFloat);
    R("UnityEngine.Time::get_timeAsDouble", (const void*)icall_Time_sinceStartDouble);
    R("UnityEngine.Time::get_unscaledTimeAsDouble", (const void*)icall_Time_sinceStartDouble);
    R("UnityEngine.Time::get_realtimeSinceStartupAsDouble", (const void*)icall_Time_sinceStartDouble);
    R("UnityEngine.Time::get_timeScale", (const void*)icall_Time_get_timeScale);
    R("UnityEngine.Time::set_timeScale", (const void*)icall_Time_set_timeScale);
    R("UnityEngine.Time::get_inFixedTimeStep", (const void*)icall_Time_get_inFixedTimeStep);
    R("UnityEngine.Time::get_frameCount", (const void*)icall_Time_get_frameCount);

    R("UnityEngine.Random::InitState", (const void*)icall_Random_InitState);
    R("UnityEngine.Random::get_seed", (const void*)icall_Random_get_seed);
    R("UnityEngine.Random::set_seed", (const void*)icall_Random_set_seed);
    R("UnityEngine.Random::get_value", (const void*)icall_Random_get_value);
    R("UnityEngine.Random::Range", (const void*)icall_Random_RangeFloat);
    R("UnityEngine.Random::RandomRangeInt", (const void*)icall_Random_RangeInt);
    R("UnityEngine.Random::GetRandomUnitCircle", (const void*)icall_Random_GetRandomUnitCircle);
    R("UnityEngine.Random::get_onUnitCircle_Injected", (const void*)icall_Random_GetRandomUnitCircle);
    R("UnityEngine.Random::get_insideUnitSphere_Injected", (const void*)icall_Random_GetRandomUnitSphere);
    R("UnityEngine.Random::get_onUnitSphere_Injected", (const void*)icall_Random_GetRandomUnitSphere);

    R("UnityEngine.Object::GetName_Injected", (const void*)icall_Object_GetName_Injected);
    R("UnityEngine.Object::SetName_Injected", (const void*)icall_Object_SetName_Injected);
    R("UnityEngine.Object::DoesObjectWithInstanceIDExist_Injected", (const void*)icall_Object_False1);
    R("UnityEngine.Object::IsPersistent_Injected", (const void*)icall_Object_False1);
    R("UnityEngine.Object::CurrentThreadIsMainThread", (const void*)icall_Object_CurrentThreadIsMainThread);
    R("UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject", (const void*)icall_Object_GetOffsetOfInstanceIDInCPlusPlusObject);
    R("UnityEngine.Object::Destroy_Injected", (const void*)icall_Object_Destroy);
    R("UnityEngine.Object::DestroyImmediate_Injected", (const void*)icall_Object_DestroyImmediate);
    R("UnityEngine.Object::DontDestroyOnLoad_Injected", (const void*)icall_Object_DontDestroyOnLoad);
    R("UnityEngine.Object::get_hideFlags_Injected", (const void*)icall_Object_GetHideFlags);
    R("UnityEngine.Object::set_hideFlags_Injected", (const void*)icall_Object_SetHideFlags);

    R("UnityEngine.ScriptableObject::CreateScriptableObject", (const void*)icall_ScriptableObject_Create);
    R("UnityEngine.ScriptableObject::SetDirty_Injected", (const void*)icall_ScriptableObject_Create);

    R("UnityEngine.PlayerPrefs::HasKey_Injected", (const void*)icall_PlayerPrefs_HasKey);
    R("UnityEngine.PlayerPrefs::TrySetInt_Injected", (const void*)icall_PlayerPrefs_TrySet);
    R("UnityEngine.PlayerPrefs::TrySetFloat_Injected", (const void*)icall_PlayerPrefs_TrySet);
    R("UnityEngine.PlayerPrefs::TrySetSetString_Injected", (const void*)icall_PlayerPrefs_TrySet);
    R("UnityEngine.PlayerPrefs::GetInt_Injected", (const void*)icall_PlayerPrefs_GetInt);
    R("UnityEngine.PlayerPrefs::GetFloat_Injected", (const void*)icall_PlayerPrefs_GetFloat);
    R("UnityEngine.PlayerPrefs::GetString_Injected", (const void*)icall_PlayerPrefs_GetString);
    R("UnityEngine.PlayerPrefs::DeleteAll", (const void*)icall_PlayerPrefs_Void);
    R("UnityEngine.PlayerPrefs::Save", (const void*)icall_PlayerPrefs_Void);
    R("UnityEngine.PlayerPrefs::DeleteKey_Injected", (const void*)icall_PlayerPrefs_DeleteKey);

    R("UnityEngine.Mathf::GammaToLinearSpace", (const void*)icall_Mathf_GammaToLinear);
    R("UnityEngine.Mathf::LinearToGammaSpace", (const void*)icall_Mathf_LinearToGamma);
    R("UnityEngine.Mathf::PerlinNoise", (const void*)icall_Mathf_PerlinNoise);
    R("UnityEngine.Mathf::PerlinNoise1D", (const void*)icall_Random_get_value);
}

static void PrintException(MonoObject* exc) {
    if (!exc || !p_mono_object_to_string || !p_mono_string_to_utf8) return;
    MonoObject* exc2 = nullptr;
    MonoString* s = p_mono_object_to_string(exc, &exc2);
    if (s) {
        char* utf8 = p_mono_string_to_utf8(s);
        if (utf8) {
            fprintf(stderr, "%s\n", utf8);
            p_mono_free(utf8);
        }
    }
}

int main(int argc, char** argv) {
    if (argc < 3) {
        fprintf(stderr, "Usage: ONIWorldGenWorker <gameDir> <helperDllPath>\n");
        return 2;
    }

    setvbuf(stdout, nullptr, _IONBF, 0);
    clock_gettime(CLOCK_MONOTONIC, &g_startTs);

    const char* dbgEnv = getenv("ONI_WORKER_DEBUG");
    if (dbgEnv && dbgEnv[0] == '1') g_debugLog = true;

    char gameDir[1536];
    snprintf(gameDir, sizeof(gameDir), "%s", argv[1]);
    StripTrailingSlashes(gameDir);
    const char* helperPath = argv[2];

    char monoRuntimeDir[2048];
    char monoSoPath[2100];
    char monoNativeSoPath[2100];
    char monoPosixSoPath[2100];
    char managedDir[2048];
    char etcDir[2048];
    char monoCfgPath[2100];

    snprintf(monoRuntimeDir, sizeof(monoRuntimeDir), "%s/OxygenNotIncluded_Data/MonoBleedingEdge/x86_64", gameDir);
    snprintf(monoSoPath, sizeof(monoSoPath), "%s/libmonobdwgc-2.0.so", monoRuntimeDir);
    snprintf(monoNativeSoPath, sizeof(monoNativeSoPath), "%s/libmono-native.so", monoRuntimeDir);
    snprintf(monoPosixSoPath, sizeof(monoPosixSoPath), "%s/libMonoPosixHelper.so", monoRuntimeDir);
    snprintf(managedDir, sizeof(managedDir), "%s/OxygenNotIncluded_Data/Managed", gameDir);
    snprintf(etcDir, sizeof(etcDir), "%s/OxygenNotIncluded_Data/MonoBleedingEdge/etc", gameDir);
    snprintf(monoCfgPath, sizeof(monoCfgPath), "%s/mono/config", etcDir);

    snprintf(g_dataPath, sizeof(g_dataPath), "%s/OxygenNotIncluded_Data", gameDir);
    snprintf(g_streamingAssets, sizeof(g_streamingAssets), "%s/OxygenNotIncluded_Data/StreamingAssets", gameDir);
    snprintf(g_tempPath, sizeof(g_tempPath), "/tmp/ONITrainer_worker_tmp");
    mkdir(g_tempPath, 0755);
    snprintf(g_logPath, sizeof(g_logPath), "%s/worker.log", g_tempPath);

    void* hMono = dlopen(monoSoPath, RTLD_NOW | RTLD_GLOBAL);
    if (!hMono) {
        fprintf(stderr, "Failed to load %s: %s\n", monoSoPath, dlerror());
        return 3;
    }

#define LOAD_MONO(fn) *(void**)(&p_##fn) = dlsym(hMono, #fn); \
    if (!p_##fn) { fprintf(stderr, "Missing mono export: %s\n", #fn); return 4; }

    LOAD_MONO(mono_jit_init_version);
    LOAD_MONO(mono_set_dirs);
    LOAD_MONO(mono_set_assemblies_path);
    LOAD_MONO(mono_config_parse);
    LOAD_MONO(mono_dllmap_insert);
    LOAD_MONO(mono_add_internal_call);
    LOAD_MONO(mono_domain_assembly_open);
    LOAD_MONO(mono_assembly_get_image);
    LOAD_MONO(mono_class_from_name);
    LOAD_MONO(mono_class_get_method_from_name);
    LOAD_MONO(mono_runtime_invoke);
    LOAD_MONO(mono_string_new);
    LOAD_MONO(mono_string_to_utf8);
    LOAD_MONO(mono_object_to_string);
    LOAD_MONO(mono_object_unbox);
    LOAD_MONO(mono_free);
#undef LOAD_MONO

    p_mono_set_assemblies_path(managedDir);
    p_mono_set_dirs(managedDir, etcDir);
    p_mono_config_parse(monoCfgPath);
    p_mono_dllmap_insert(nullptr, "System.Native", nullptr, monoNativeSoPath, nullptr);
    p_mono_dllmap_insert(nullptr, "System.Net.Security.Native", nullptr, monoNativeSoPath, nullptr);
    p_mono_dllmap_insert(nullptr, "MonoPosixHelper", nullptr, monoPosixSoPath, nullptr);

    g_domain = p_mono_jit_init_version("ONIWorldGenWorker", "v4.0.30319");
    if (!g_domain) {
        fprintf(stderr, "mono_jit_init_version failed\n");
        return 5;
    }

    RegisterInternalCalls();

    MonoAssembly* helperAsm = p_mono_domain_assembly_open(g_domain, helperPath);
    if (!helperAsm) {
        fprintf(stderr, "Failed to open helper assembly: %s\n", helperPath);
        return 6;
    }

    MonoImage* img = p_mono_assembly_get_image(helperAsm);
    MonoClass* cls = p_mono_class_from_name(img, "ONIPreviewHelper", "Entry");
    if (!cls) {
        fprintf(stderr, "Class ONIPreviewHelper.Entry not found\n");
        return 7;
    }

    MonoMethod* meth = p_mono_class_get_method_from_name(cls, "RunHeadlessWorker", 1);
    if (!meth) {
        fprintf(stderr, "Method RunHeadlessWorker(string) not found\n");
        return 8;
    }

    MonoString* arg = p_mono_string_new(g_domain, gameDir);
    void* args[1] = { arg };
    MonoObject* exc = nullptr;
    MonoObject* res = p_mono_runtime_invoke(meth, nullptr, args, &exc);
    if (exc) {
        PrintException(exc);
        fflush(stderr);
        _exit(9);
    }

    int rc = 0;
    if (res) rc = *(int32_t*)p_mono_object_unbox(res);
    fflush(stdout);
    fflush(stderr);
    _exit(rc);
}
