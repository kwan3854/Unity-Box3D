"""Validate a version tag and assemble only the desktop artifacts from this CI run."""
import argparse
import json
import re
import shutil
import tarfile
from pathlib import Path

PACKAGE = Path("Packages/com.kwanjoong.box3d")
BINARIES = {
    "macOS": "libbox3d_unity.dylib",
    "Linux": "libbox3d_unity.so",
    "Windows": "box3d_unity.dll",
}


def version_for(tag):
    manifest = json.loads((PACKAGE / "package.json").read_text())
    number = r"(?:0|[1-9][0-9]*)"
    identifier = rf"(?:{number}|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
    semver = (rf"{number}\.{number}\.{number}"
              rf"(?:-{identifier}(?:\.{identifier})*)?"
              r"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?")
    version = manifest["version"]
    if manifest["name"] != PACKAGE.name or not re.fullmatch(semver, version) or tag != "v" + version:
        raise SystemExit(f"Expected a SemVer tag matching {PACKAGE.name} v{version}, got {tag!r}")
    return version


def assemble(version):
    for platform, binary in BINARIES.items():
        dest = PACKAGE / "Runtime/Plugins" / platform
        dest.mkdir(exist_ok=True)
        for name in (binary, binary + ".meta"):
            src = Path("artifacts") / platform / name
            if not src.is_file() or src.stat().st_size == 0:
                raise SystemExit(f"Missing artifact {src}")
            shutil.copyfile(src, dest / name)
        (dest / binary).chmod(0o755)
        if "PluginImporter:" not in (dest / (binary + ".meta")).read_text():
            raise SystemExit(f"Missing Unity importer for {binary}")

    name = f"{PACKAGE.name}-{version}.tgz"
    with tarfile.open(name, "w:gz") as archive:
        for path in sorted(PACKAGE.rglob("*")):
            if path.is_dir() or path.name.startswith("."):
                continue
            if path.suffix != ".meta" and not Path(str(path) + ".meta").is_file():
                raise SystemExit(f"Missing Unity metadata for {path}")
            archive.add(path, arcname=Path("package") / path.relative_to(PACKAGE))
    print(name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("tag")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    version = version_for(args.tag)
    if not args.check:
        assemble(version)
