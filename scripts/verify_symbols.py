"""Check the native ABI without loading or running the plug-in."""
import re
import shutil
import subprocess
import sys
from pathlib import Path

PACKAGE = Path("Packages/com.kwanjoong.box3d")
BINARIES = {
    "macOS": "libbox3d_unity.dylib",
    "Linux": "libbox3d_unity.so",
    "Windows": "box3d_unity.dll",
}


def expected_symbols():
    def declarations(path):
        return re.findall(r"\b(b3u_\w+)\s*\(", path.read_text(encoding="utf-8"))

    names = declarations(Path("native/bridge/include/box3d_unity.h"))
    imports = declarations(PACKAGE / "Runtime/Native.cs")
    if len(set(names)) != 50 or len(names) != 50 or sorted(names) != sorted(imports):
        raise SystemExit("Expected 50 distinct matching C declarations and C# imports")
    return set(names)


def llvm(tool, *args):
    exe = shutil.which(tool)
    if not exe:
        # Ubuntu also installs version-suffixed executables. Windows ships LLVM in Program Files.
        candidates = sorted(Path("/usr/bin").glob(tool + "-[0-9]*"))
        candidates.append(Path("C:/Program Files/LLVM/bin", tool + ".exe"))
        exe = next((p for p in candidates if p.is_file()), None)
    if not exe:
        raise SystemExit(f"Install LLVM and put {tool} on PATH")
    return subprocess.check_output([exe, *args], text=True)


def verify(binary):
    expected = expected_symbols()

    def check(label, output):
        found = set(re.findall(r"(?:^|\s)_?(b3u_\w+)$", output, re.MULTILINE))
        if found != expected:
            raise SystemExit(f"{label} missing {sorted(expected - found)}, unexpected {sorted(found - expected)}")
        print(f"{label} exports all {len(found)} bridge functions")

    if binary.name == BINARIES["macOS"]:
        for arch in ("arm64", "x86_64"):
            if sys.platform == "darwin":
                output = subprocess.check_output(["nm", "-arch", arch, "-gU", binary], text=True)
            else:
                output = llvm("llvm-nm", "--arch=" + arch, "--extern-only", "--defined-only", binary)
            check("macOS " + arch, output)
        return

    info = llvm("llvm-readobj", "--needed-libs", binary)
    print(info)
    if binary.name == BINARIES["Windows"] and "Format: COFF-x86-64" in info:
        check("Windows x64", llvm("llvm-readobj", "--coff-exports", binary))
    elif binary.name == BINARIES["Linux"] and "Format: elf64-x86-64" in info:
        check("Linux x64", llvm("llvm-nm", "--dynamic", "--extern-only", "--defined-only", binary))
    else:
        raise SystemExit(f"Unexpected library or architecture: {binary}")


if __name__ == "__main__":
    for arg in sys.argv[1:]:
        verify(Path(arg))
    if len(sys.argv) == 1:
        raise SystemExit("usage: verify_symbols.py PLUGIN [...]")
