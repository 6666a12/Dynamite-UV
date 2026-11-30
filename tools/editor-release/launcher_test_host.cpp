// Test-only executable: include the real bootstrap, replacing the dialog sink
// and registry lookup. All probe and application processes still use Win32.
#define NOMINMAX
#include <windows.h>
#include <filesystem>
#include <fstream>
#include <stdexcept>
#include <string_view>

static int WINAPI captureDialog(HWND, LPCWSTR message, LPCWSTR, UINT) {
    DWORD bytes = 0;
    WriteFile(GetStdHandle(STD_ERROR_HANDLE), message,
              static_cast<DWORD>(std::wstring_view(message).size() * sizeof(wchar_t)), &bytes, nullptr);
    return IDOK;
}

static LSTATUS WINAPI fixtureRegistry(HKEY, LPCWSTR, LPCWSTR, DWORD, LPDWORD, PVOID value, LPDWORD bytes) {
    const DWORD count = GetEnvironmentVariableW(L"M12_REGISTRY_ROOT", static_cast<PWSTR>(value), *bytes / sizeof(wchar_t));
    return count && count < *bytes / sizeof(wchar_t) ? ERROR_SUCCESS : ERROR_FILE_NOT_FOUND;
}

static BOOL WINAPI fixtureCreateProcess(LPCWSTR exe, LPWSTR command, LPSECURITY_ATTRIBUTES process,
    LPSECURITY_ATTRIBUTES thread, BOOL inherit, DWORD flags, LPVOID envBlock, LPCWSTR cwd,
    LPSTARTUPINFOW startup, LPPROCESS_INFORMATION result) {
    if (inherit || flags != CREATE_NO_WINDOW) throw std::runtime_error("Launcher changed subprocess flags");
    if (GetEnvironmentVariableW(L"M12_DELETE_BEFORE_REAL_START", nullptr, 0) &&
        std::wstring_view(command).find(L"\"--runtime-check\"") == std::wstring_view::npos) {
        // Simulate a Windows loader race after a successful probe. Invoke the
        // actual CreateProcessW on that now-missing path; don't fake LastError.
        if (!DeleteFileW(exe)) throw std::runtime_error("Could not remove synthetic executable");
    }
    return CreateProcessW(exe, command, process, thread, inherit, flags, envBlock, cwd, startup, result);
}

#define MessageBoxW captureDialog
#define RegGetValueW fixtureRegistry
#define CreateProcessW fixtureCreateProcess
#include "launcher.cpp"
#undef CreateProcessW
#undef RegGetValueW
#undef MessageBoxW

int wmain(int argc, wchar_t** argv) {
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
    wchar_t module[32768];
    if (!GetModuleFileNameW(nullptr, module, 32768)) return 99;
    const fs::path exe(module);
    if (exe.filename() == L"DynaMakerUV.exe") return wWinMain(nullptr, nullptr, nullptr, 0);

    const fs::path root(env(L"M12_PACKAGE"));
    const auto cwd = fs::current_path();
    const auto parent = exe.parent_path();
    const bool slim = exe.filename() == L"DynaMakerUv.Editor.Shell.exe";
    const int offset = slim ? 1 : 2;
    const bool probe = argc == offset + 1 && std::wstring_view(argv[offset]) == L"--runtime-check";
    if (cwd != root || (!slim && (argc < 2 || fs::path(argv[1]) != root / L"shell/DynaMakerUv.Editor.Shell.dll"))) return 90;
    if (env(L"DOTNET_ROLL_FORWARD") != L"LatestPatch" || env(L"DOTNET_ROLL_FORWARD_TO_PRERELEASE") != L"0" ||
        env(L"DOTNET_MULTILEVEL_LOOKUP") != L"0" || !env(L"DOTNET_ADDITIONAL_DEPS").empty() ||
        !env(L"DOTNET_SHARED_STORE").empty() || !env(L"DOTNET_STARTUP_HOOKS").empty()) return 91;
    if (!probe) {
        if (argc != offset + 2 || std::wstring_view(argv[offset]) != L"--headless" ||
            std::wstring_view(argv[offset + 1]) != L"chart \"with quotes\"\\") return 92;
        const auto source = (slim || parent == root / L"runtime") ? L"Bundled" : L"System";
        if (env(L"DYNAMAKER_RUNTIME_SOURCE") != source || env(L"DOTNET_ROOT") != parent.wstring() ||
            env(L"DOTNET_ROOT_X64") != parent.wstring()) return 93;
    }
    {
        std::ofstream trace(root / L"child-trace.txt", std::ios::app);
        if (!(trace << parent.filename().u8string() << (probe ? " probe\n" : " real\n"))) return 94;
    }
    if (probe) return fs::exists(parent / L"fail-probe") ? 65 : 0;
    if (!env(L"M12_ASYNC").empty()) {
        for (int attempts = 0; attempts < 1000 && !fs::exists(root / L"release-child"); ++attempts) Sleep(10);
        std::ofstream(root / L"child-finished").close();
    }
    return 37;
}
