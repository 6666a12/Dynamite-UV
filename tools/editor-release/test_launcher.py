"""Run Windows launcher regressions with disposable native stubs, never a runtime bundle."""
from __future__ import annotations

import ctypes
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import time
import unittest


HERE = Path(__file__).resolve().parent
RUN_ARGS = ("--headless", 'chart "with quotes"\\')
HIDDEN = {"creationflags": getattr(subprocess, "CREATE_NO_WINDOW", 0)}


def compile_host(root: Path, output: Path) -> None:
    source = str(HERE / "launcher_test_host.cpp")
    mingw = shutil.which("g++")
    if mingw:
        target = subprocess.run([mingw, "-dumpmachine"], capture_output=True, text=True,
                                timeout=30, **HIDDEN)
        if target.returncode == 0 and target.stdout.strip() == "x86_64-w64-mingw32":
            subprocess.run([mingw, "-std=c++17", "-Wall", "-Wextra", "-Werror", "-municode", "-static",
                            source, "-o", str(output), "-lshell32", "-ladvapi32"],
                           cwd=root, check=True, timeout=120, **HIDDEN)
            return

    env = os.environ.copy()
    if not (env.get("INCLUDE") and env.get("LIB") and shutil.which("cl")):
        vswhere = Path(env.get("ProgramFiles(x86)", r"C:\Program Files (x86)")) / "Microsoft Visual Studio/Installer/vswhere.exe"
        if vswhere.is_file():
            install = subprocess.run([str(vswhere), "-latest", "-products", "*", "-requires",
                                      "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
                                      "-property", "installationPath"], capture_output=True,
                                     encoding="mbcs", check=True, timeout=30, **HIDDEN).stdout.strip()
            if install:
                vcvars = Path(install) / "VC/Auxiliary/Build/vcvars64.bat"
                (root / "vc-env.cmd").write_text(f'@echo off\ncall "{vcvars}" >nul\nif errorlevel 1 exit /b 1\nset\n',
                                                 encoding="mbcs")
                settings = subprocess.run(["cmd.exe", "/d", "/c", "vc-env.cmd"], cwd=root, capture_output=True,
                                          encoding="mbcs", check=True, timeout=60, **HIDDEN).stdout
                env = dict(line.split("=", 1) for line in settings.splitlines() if "=" in line and not line.startswith("="))
                env = {name.upper(): value for name, value in env.items()}
    msvc = shutil.which("cl", path=env.get("PATH")) if env.get("INCLUDE") and env.get("LIB") else None
    if msvc:
        subprocess.run([msvc, "/nologo", "/std:c++17", "/EHsc", "/MT", "/W4", source,
                        "/Fe:" + str(output), "/link", "shell32.lib", "advapi32.lib"],
                       cwd=root, env=env, check=True, timeout=120, **HIDDEN)
        return
    if env.get("CI", "").lower() == "true":
        raise RuntimeError("Native launcher tests require x64 MinGW-w64 or MSVC on Windows CI")
    raise unittest.SkipTest("native launcher tests require x64 MinGW-w64 or MSVC")


@unittest.skipUnless(os.name == "nt", "Windows native launcher")
class LauncherTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        directory = tempfile.TemporaryDirectory(prefix="dynalauncher-native-")
        cls.addClassCleanup(directory.cleanup)
        scratch = Path(directory.name)
        cls.host = scratch / "test-host.exe"
        compile_host(scratch, cls.host)
        # A real x64 PE file header that passes launcher's prefilter, but not the OS loader.
        image = cls.host.read_bytes()
        pe_offset = struct.unpack_from("<I", image, 0x3C)[0]
        cls.bad_pe = image[:pe_offset + 24]

    def setUp(self) -> None:
        directory = tempfile.TemporaryDirectory(prefix="dynalauncher-case-")
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.package = self.root / "Package with spaces"
        self.package.mkdir()
        self.launcher = self.package / "DynaMakerUV.exe"
        shutil.copyfile(self.host, self.launcher)
        self.manifest = self.package / "distribution.json"
        self.manifest.write_text("{}", encoding="utf-8")
        self.shell = self.package / "shell/DynaMakerUv.Editor.Shell.dll"
        self.shell.parent.mkdir()
        self.shell.touch()
        self.local = self.root / "Logs 日誌"
        self.log = self.local / "DynaMakerUV/logs/launcher.log"
        self.trace = self.package / "child-trace.txt"
        self.env = {key: value for key, value in os.environ.items() if
                    not key.startswith(("DOTNET_", "M12_")) and key not in ("PROGRAMW6432", "PROGRAMFILES")}
        self.env.update(LOCALAPPDATA=str(self.local), M12_PACKAGE=str(self.package),
                        DOTNET_ROLL_FORWARD="Major", DOTNET_ROLL_FORWARD_TO_PRERELEASE="1",
                        DOTNET_MULTILEVEL_LOOKUP="1", DOTNET_ADDITIONAL_DEPS="ignore",
                        DOTNET_SHARED_STORE="ignore", DOTNET_STARTUP_HOOKS="ignore")

    def candidate(self, relative: str, *, probe_ok: bool = True, malformed: bool = False) -> Path:
        exe = self.root / relative
        exe.parent.mkdir(parents=True)
        if malformed:
            exe.write_bytes(self.bad_pe)
        else:
            shutil.copyfile(self.host, exe)
        if not probe_ok:
            (exe.parent / "fail-probe").touch()
        return exe

    def invoke(self, *args: str, code: int = 0, diagnostic: str = "", timeout: int = 10) -> str:
        result = subprocess.run([str(self.launcher), *args], cwd=self.root, env=self.env,
                                capture_output=True, timeout=timeout, **HIDDEN)
        message = result.stderr.decode("utf-16-le")
        self.assertEqual(result.returncode, code, message)
        self.assertEqual(result.stdout, b"")
        if diagnostic:
            self.assertIn(diagnostic, message)
        else:
            self.assertEqual(message, "")
        return message

    def expect_children(self, *children: str) -> None:
        self.assertEqual(self.trace.read_text().splitlines() if self.trace.is_file() else [], list(children))

    def test_no_log_location_or_failed_file_ops_do_not_block_launch(self) -> None:
        self.candidate("Package with spaces/runtime/dotnet.exe")
        # Missing environment, mkdir failure, file open failure, and an actual Win32 byte-range lock
        # with the file otherwise shareable. Test both launch and the dialog when a required file is absent.
        import msvcrt

        def run_pair() -> None:
            self.invoke("--bundled-runtime", "--launcher-wait", *RUN_ARGS, code=37)
            self.expect_children("runtime probe", "runtime real")
            self.trace.unlink()
            self.shell.unlink()
            message = self.invoke("--bundled-runtime", "--launcher-check", code=1, diagnostic="incomplete or unreadable")
            self.assertIn(str(self.shell), message)
            self.assertNotIn("launcher.log", message)
            self.expect_children()
            self.shell.touch()

        with self.subTest("missing LOCALAPPDATA"):
            del self.env["LOCALAPPDATA"]
            run_pair()
        self.env["LOCALAPPDATA"] = str(self.local)
        with self.subTest("mkdir fails"):
            self.local.touch()
            run_pair()
            self.local.unlink()
        with self.subTest("open fails"):
            self.log.mkdir(parents=True)
            run_pair()
            self.log.rmdir()
        with self.subTest("write to locked range fails"):
            self.log.write_bytes(b"older log\n")
            with self.log.open("r+b") as stream:
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 4096)
                run_pair()
            self.assertEqual(self.log.read_bytes(), b"older log\n")

    def test_system_probe_order_and_shared_fallback(self) -> None:
        for override, path in [("DOTNET_ROOT_X64", "env-x64"), ("DOTNET_ROOT", "env-default"),
                               ("M12_REGISTRY_ROOT", "registry")]:
            self.env[override] = str(self.candidate(f"{path}/dotnet.exe", probe_ok=False).parent)
        self.env["PROGRAMW6432"] = str(self.root / "Program Files x64")
        self.env["PROGRAMFILES"] = str(self.root / "Ignored Program Files")
        self.candidate("Program Files x64/dotnet/dotnet.exe", probe_ok=False)
        self.candidate("Package with spaces/runtime/dotnet.exe")
        self.invoke("--launcher-check", "--launcher-wait", *RUN_ARGS)
        self.expect_children("env-x64 probe", "env-default probe", "registry probe", "dotnet probe", "runtime probe")
        self.assertIn(f"Selected Bundled {self.package / 'runtime'}", self.log.read_text(encoding="utf-8"))

    def test_system_child_nonzero_is_propagated_without_retry(self) -> None:
        system = self.candidate("env-x64/dotnet.exe")
        self.env["DOTNET_ROOT_X64"] = str(system.parent)
        self.candidate("Package with spaces/shell-bundled/DynaMakerUv.Editor.Shell.exe")
        self.invoke("--launcher-wait", *RUN_ARGS, code=37)
        self.expect_children("env-x64 probe", "env-x64 real")
        self.assertIn(f"Selected System {system.parent}", self.log.read_text(encoding="utf-8"))

    def test_trimmed_forced_and_nonwait_dispatch(self) -> None:
        self.env["DOTNET_ROOT_X64"] = str(self.candidate("env-x64/dotnet.exe").parent)
        self.candidate("Package with spaces/runtime/dotnet.exe")
        slim = self.candidate("Package with spaces/shell-bundled/DynaMakerUv.Editor.Shell.exe")
        self.env["M12_ASYNC"] = "1"
        # The stub cannot finish until the test writes the release marker. Its nonzero exit
        # must not be returned by a normal async dispatch.
        self.invoke("--bundled-runtime", *RUN_ARGS, timeout=5)
        finished = self.package / "child-finished"
        self.assertFalse(finished.exists())
        (self.package / "release-child").touch()
        deadline = time.monotonic() + 5
        while not finished.exists() and time.monotonic() < deadline:
            time.sleep(0.01)
        self.assertTrue(finished.exists())
        self.expect_children("shell-bundled probe", "shell-bundled real")
        self.assertIn(f"Selected Bundled {slim.parent}", self.log.read_text(encoding="utf-8"))

    def test_distinct_no_runtime_with_probe_exit_and_real_loader_error(self) -> None:
        exe = self.candidate("Package with spaces/runtime/dotnet.exe", probe_ok=False)
        message = self.invoke("--bundled-runtime", "--launcher-check", code=1, diagnostic="No usable bundled .NET 10 x64")
        self.assertNotIn("CreateProcessW", message)
        self.assertIn(f"Log: {self.log}", message)
        self.expect_children("runtime probe")
        self.assertIn("exit=65", self.log.read_text(encoding="utf-8"))
        exe.write_bytes(self.bad_pe)
        # Windows versions may reject this image with different loader codes. Compare
        # against what the OS actually returns for the exact same malformed fixture.
        with self.assertRaises(OSError) as caught:
            subprocess.run([str(exe)], cwd=self.package, timeout=5, **HIDDEN)
        win32_error = caught.exception.winerror
        self.assertIsNotNone(win32_error)
        message = self.invoke("--bundled-runtime", "--launcher-check", code=1, diagnostic="No usable bundled .NET 10 x64")
        self.assertIn("Runtime probe failure", message)
        self.assertIn(f"CreateProcessW failed (Win32 error {win32_error})", message)
        # Both the launcher and Win32 FormatMessage use the OS's message language.
        self.assertIn(ctypes.FormatError(win32_error).strip(), message)
        self.expect_children("runtime probe")

    def test_actual_create_process_error_after_probe_has_own_diagnostic(self) -> None:
        system = self.candidate("env-x64/dotnet.exe")
        self.env["DOTNET_ROOT_X64"] = str(system.parent)
        self.env["M12_DELETE_BEFORE_REAL_START"] = "1"
        self.candidate("Package with spaces/runtime/dotnet.exe")
        message = self.invoke(*RUN_ARGS, code=2, diagnostic="could not start the editor process")
        self.assertIn(str(system), message)
        self.assertIn("CreateProcessW failed (Win32 error 2)", message)
        self.assertIn(ctypes.FormatError(2).strip(), message)
        self.assertIn(f"Log: {self.log}", message)
        self.expect_children("env-x64 probe")
        self.assertIn("CreateProcessW failed (Win32 error 2)", self.log.read_text(encoding="utf-8"))
