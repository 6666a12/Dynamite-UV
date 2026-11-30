// Native Windows bootstrap: no managed runtime required to reach the fallback.
#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#include <windows.h>
#include <shellapi.h>
#include <filesystem>
#include <fstream>
#include <string>
#include <vector>
namespace fs = std::filesystem;

static std::wstring env(const wchar_t* name) {
    DWORD n = GetEnvironmentVariableW(name, nullptr, 0);
    if (!n) return {};
    std::wstring s(n, L'\0');
    DWORD written = GetEnvironmentVariableW(name, s.data(), n);
    if (!written || written >= n) return {};
    s.resize(written); return s;
}

class LauncherLog {
    fs::path path_;
    std::ofstream stream_;
public:
    void open() noexcept {
        try {
            auto local = env(L"LOCALAPPDATA");
            if (local.empty()) return;
            path_ = fs::absolute(fs::path(local) / L"DynaMakerUV" / L"logs" / L"launcher.log");
            std::error_code error;
            fs::create_directories(path_.parent_path(), error);
            if (error) return;
            stream_.open(path_, std::ios::app);
            append([](auto& log) { log << "\nLauncher start\n"; });
        } catch (...) { /* Diagnostics must not determine whether the app launches. */ }
    }

    template<typename Write> bool append(Write write) noexcept {
        try {
            if (!stream_.is_open() || !stream_) return false;
            write(stream_);
            stream_.flush();
            return static_cast<bool>(stream_);
        } catch (...) { return false; }
    }

    const fs::path& path() const noexcept { return path_; }
};

static std::string utf8(const std::wstring& text) {
    int length = static_cast<int>(text.size());
    int bytes = WideCharToMultiByte(CP_UTF8, 0, text.data(), length, nullptr, 0, nullptr, nullptr);
    if (!bytes) return {};
    std::string result(bytes, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.data(), length, result.data(), bytes, nullptr, nullptr);
    return result;
}

static int reportFailure(LauncherLog& log, std::wstring message, DWORD exitCode = 1) {
    try {
        std::error_code error;
        if (log.append([&](auto& out) { out << "Error: " << utf8(message) << "\n"; }) &&
            fs::is_regular_file(log.path(), error))
            message += L"\n\nLog: " + log.path().wstring();
    } catch (...) { /* The message is useful even without a log. */ }
    MessageBoxW(nullptr, message.c_str(), L"DynaMaker UV", MB_OK | MB_ICONERROR);
    return static_cast<int>(exitCode);
}

static std::wstring win32Diagnostic(const wchar_t* operation, DWORD error) {
    wchar_t buffer[1024];
    DWORD count = FormatMessageW(FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS,
                                  nullptr, error, 0, buffer, 1024, nullptr);
    std::wstring result = std::wstring(operation) + L" failed (Win32 error " + std::to_wstring(error) + L").";
    while (count && (buffer[count - 1] == L'\r' || buffer[count - 1] == L'\n' || buffer[count - 1] == L' ')) --count;
    if (count) { result += L" "; result.append(buffer, count); }
    return result;
}

static std::wstring quote(const std::wstring& arg) {
    std::wstring result = L"\""; size_t slashes = 0;
    for (wchar_t c : arg) {
        if (c == L'\\') { ++slashes; continue; }
        if (c == L'\"') { result.append(slashes * 2 + 1, L'\\'); result += c; }
        else { result.append(slashes, L'\\'); result += c; }
        slashes = 0;
    }
    result.append(slashes * 2, L'\\'); return result + L"\"";
}
static bool x64Executable(const fs::path& path) {
    std::ifstream f(path, std::ios::binary); IMAGE_DOS_HEADER dos{};
    if (!f.read(reinterpret_cast<char*>(&dos), sizeof(dos)) || dos.e_magic != IMAGE_DOS_SIGNATURE || dos.e_lfanew < 0) return false;
    f.seekg(dos.e_lfanew); DWORD signature{}; IMAGE_FILE_HEADER header{};
    return f.read(reinterpret_cast<char*>(&signature), sizeof(signature)) && signature == IMAGE_NT_SIGNATURE &&
        f.read(reinterpret_cast<char*>(&header), sizeof(header)) && header.Machine == IMAGE_FILE_MACHINE_AMD64;
}
static std::wstring registeredRoot() {
    wchar_t value[32768]; DWORD bytes = sizeof(value);
    if (RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\dotnet\\Setup\\InstalledVersions\\x64",
        L"InstallLocation", RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, nullptr, value, &bytes) == ERROR_SUCCESS) return value;
    return {};
}

struct ProcessResult {
    DWORD exitCode;
    const wchar_t* failedOperation = nullptr;
    DWORD win32Error = ERROR_SUCCESS;
    bool started = true;
};

static ProcessResult launch(const fs::path& exe, const std::vector<std::wstring>& args, const fs::path& cwd,
                            bool probe, bool wait) {
    std::wstring command = quote(exe.wstring());
    for (const auto& arg : args) command += L" " + quote(arg);
    STARTUPINFOW startup{}; startup.cb = sizeof(startup); PROCESS_INFORMATION process{};
    if (!CreateProcessW(exe.c_str(), command.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW,
                        nullptr, cwd.c_str(), &startup, &process)) {
        const DWORD error = GetLastError();
        return {error, L"CreateProcessW", error, false};
    }
    CloseHandle(process.hThread);
    ProcessResult result{0};
    if (wait) {
        DWORD status = WaitForSingleObject(process.hProcess, probe ? 15000 : INFINITE);
        if (status == WAIT_TIMEOUT) {
            TerminateProcess(process.hProcess, 124);
            WaitForSingleObject(process.hProcess, 5000);
            result.exitCode = 124;
        } else if (status != WAIT_OBJECT_0) {
            result = {1, L"WaitForSingleObject", GetLastError()};
        } else if (!GetExitCodeProcess(process.hProcess, &result.exitCode)) {
            result = {1, L"GetExitCodeProcess", GetLastError()};
        }
    }
    CloseHandle(process.hProcess);
    return result;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    LauncherLog log;
    try {
        log.open();
        wchar_t module[32768]; DWORD n = GetModuleFileNameW(nullptr, module, 32768);
        if (!n || n == 32768)
            return reportFailure(log, L"DynaMaker UV could not locate the launcher.\n" +
                win32Diagnostic(L"GetModuleFileNameW", n ? ERROR_INSUFFICIENT_BUFFER : GetLastError()));
        fs::path root = fs::path(module).parent_path(), shell = root / L"shell" / L"DynaMakerUv.Editor.Shell.dll";
        bool bundledOnly = false, checkOnly = false, wait = false;
        int count = 0; LPWSTR* values = CommandLineToArgvW(GetCommandLineW(), &count);
        if (!values)
            return reportFailure(log, L"DynaMaker UV could not read its command line.\n" +
                win32Diagnostic(L"CommandLineToArgvW", GetLastError()));
        std::vector<std::wstring> forwarded;
        for (int i = 1; i < count; ++i) {
            std::wstring arg = values[i];
            if (arg == L"--bundled-runtime") bundledOnly = true;
            else if (arg == L"--launcher-check") checkOnly = true;
            else if (arg == L"--launcher-wait") wait = true;
            else forwarded.push_back(arg);
        }
        LocalFree(values);
        for (const auto& file : {root / L"distribution.json", shell}) {
            std::error_code error;
            if (!fs::is_regular_file(file, error))
                return reportFailure(log, L"The DynaMaker UV installation is incomplete or unreadable. "
                    L"Extract the complete package again.\nRequired file: " + file.wstring());
        }
        // Each probe is a disposable process: incompatible hostfxr cannot contaminate this launcher.
        std::vector<fs::path> candidates;
        if (!bundledOnly) {
            for (auto value : {env(L"DOTNET_ROOT_X64"), env(L"DOTNET_ROOT"), registeredRoot()})
                if (!value.empty()) candidates.emplace_back(value);
            auto programFiles = env(L"ProgramW6432");
            if (programFiles.empty()) programFiles = env(L"ProgramFiles");
            if (!programFiles.empty()) candidates.push_back(fs::path(programFiles) / L"dotnet");
        }
        const auto bundled = root / L"runtime";
        const auto slimShell = root / L"shell-bundled" / L"DynaMakerUv.Editor.Shell.exe";
        const bool slimFallback = fs::is_regular_file(slimShell);
        if (!slimFallback) candidates.push_back(bundled);
        fs::path chosen;
        bool useSlim = false;
        SetEnvironmentVariableW(L"DOTNET_ROLL_FORWARD", L"LatestPatch");
        SetEnvironmentVariableW(L"DOTNET_ROLL_FORWARD_TO_PRERELEASE", L"0");
        SetEnvironmentVariableW(L"DOTNET_MULTILEVEL_LOOKUP", L"0");
        SetEnvironmentVariableW(L"DOTNET_ADDITIONAL_DEPS", nullptr);
        SetEnvironmentVariableW(L"DOTNET_SHARED_STORE", nullptr);
        SetEnvironmentVariableW(L"DOTNET_STARTUP_HOOKS", nullptr);
        std::wstring probeFailure;
        auto probe = [&](const fs::path& exe, const std::vector<std::wstring>& args, bool slim) {
            const auto result = launch(exe, args, root, true, true);
            if (result.failedOperation)
                probeFailure = exe.wstring() + L"\n" + win32Diagnostic(result.failedOperation, result.win32Error);
            log.append([&](auto& out) {
                out << "Probe " << (slim ? "bundled application runtime" : exe.parent_path().u8string())
                    << " exit=" << result.exitCode;
                if (result.failedOperation) out << " (" << utf8(probeFailure) << ")";
                out << "\n";
            });
            return !result.failedOperation && !result.exitCode;
        };
        for (const auto& candidate : candidates) {
            const auto exe = candidate / L"dotnet.exe";
            if (!x64Executable(exe)) continue;
            if (probe(exe, {shell.wstring(), L"--runtime-check"}, false)) { chosen = candidate; break; }
        }
        if (chosen.empty() && slimFallback && x64Executable(slimShell) && probe(slimShell, {L"--runtime-check"}, true)) {
            chosen = slimShell.parent_path(); useSlim = true;
        }
        if (chosen.empty()) {
            std::wstring message = bundledOnly
                ? L"No usable bundled .NET 10 x64 runtime could start DynaMaker UV."
                : L"No usable system or bundled .NET 10 x64 runtime could start DynaMaker UV.";
            if (!probeFailure.empty()) message += L"\n\nRuntime probe failure: " + probeFailure;
            return reportFailure(log, message);
        }
        const bool isBundled = useSlim || chosen == bundled;
        log.append([&](auto& out) {
            out << "Selected " << (isBundled ? "Bundled" : "System") << " " << chosen.u8string() << "\n";
        });
        SetEnvironmentVariableW(L"DYNAMAKER_RUNTIME_SOURCE", isBundled ? L"Bundled" : L"System");
        SetEnvironmentVariableW(L"DOTNET_ROOT", chosen.c_str());
        SetEnvironmentVariableW(L"DOTNET_ROOT_X64", chosen.c_str());
        if (checkOnly) return 0;
        const auto exe = useSlim ? slimShell : chosen / L"dotnet.exe";
        if (!useSlim) forwarded.insert(forwarded.begin(), shell.wstring());
        // Do not retry a real application failure on a second runtime.
        const auto result = launch(exe, forwarded, root, false, wait);
        if (result.failedOperation) {
            const wchar_t* reason = result.started
                ? L"DynaMaker UV could not collect the editor process exit status.\n"
                : L"DynaMaker UV could not start the editor process.\n";
            return reportFailure(log, reason + exe.wstring() + L"\n" +
                win32Diagnostic(result.failedOperation, result.win32Error), result.exitCode);
        }
        return static_cast<int>(result.exitCode);
    } catch (const std::exception& error) {
        log.append([&](auto& out) { out << "Launcher exception: " << error.what() << "\n"; });
        return reportFailure(log, L"DynaMaker UV encountered an unexpected launcher error.");
    }
}
