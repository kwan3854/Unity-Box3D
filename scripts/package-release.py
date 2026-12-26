"""Validate a stable tag, then assemble or verify a desktop UPM release."""
import argparse
import gzip
import io
import json
import re
import subprocess
import tarfile
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path, PurePosixPath

from verify_symbols import BINARIES, PACKAGE, expected_symbols, verify

PLUGINS = {f"Runtime/Plugins/{host}/{name}": host for host, name in BINARIES.items()}
SAMPLE = "Samples~/PhysicsSandbox"
TARGETS = {"macOS": ("OSX", "OSXUniversal", "AnyCPU"), "Windows": ("Windows", "Win64", "x86_64"),
           "Linux": ("Linux", "Linux64", "x86_64")}


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def version_for(tag):
    manifest = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8"))
    version = manifest["version"]
    number = r"(?:0|[1-9][0-9]*)"
    require(manifest["name"] == PACKAGE.name and re.fullmatch(rf"{number}\.{number}\.{number}", version)
            and tag == "v" + version, f"Expected stable tag v{version} for {PACKAGE.name}, got {tag!r}")
    require(manifest["samples"][0]["path"] == SAMPLE, "Incorrect sample path")
    require(f"project(box3d_unity VERSION {version} " in Path("native/CMakeLists.txt").read_text(),
            "Update the native project version")
    require(f"## [{version}]" in Path("CHANGELOG.md").read_text(encoding="utf-8"), "Update the changelog")
    for name in ("README.md", "README-KR.md"):
        text = Path(name).read_text(encoding="utf-8")
        for token in (f"{PACKAGE.name}-{version}.tgz", f"{PACKAGE.name}#{tag}", f"{PACKAGE.name}@{version}"):
            require(token in text, f"{name} must include {token}")
    expected_symbols()
    return version


def package_files():
    # No generated project files, hidden ancestors or local plug-ins from earlier builds.
    files = subprocess.check_output(["git", "ls-files", "-z", "--", PACKAGE]).decode().split("\0")
    result = {}
    for file in filter(None, files):
        path = Path(file)
        rel = path.relative_to(PACKAGE)
        if any(part.startswith(".") for part in rel.parts):
            continue
        require(path.is_file() and not path.is_symlink(), f"Invalid source file {file}")
        require(path.suffix.lower() not in {".so", ".dll", ".dylib", ".bundle", ".exe"},
                f"Unexpected binary {file}")
        result[rel.as_posix()] = path
    for rel, host in PLUGINS.items():
        result[rel] = Path("artifacts", host, BINARIES[host])
        result[rel + ".meta"] = Path(str(result[rel]) + ".meta")
    return result


def importer(rel, host):
    if host == "macOS":
        return PACKAGE / (rel + ".meta")
    return Path("scripts/plugin-meta", BINARIES[host] + ".meta")


def validate_metadata(data):
    folders = {str(p) for key in data for p in PurePosixPath(key).parents if str(p) != "."}
    assets = {key for key in data if not key.endswith(".meta")} | (folders - {"Samples~", SAMPLE})
    metadata = {key[:-5] for key in data if key.endswith(".meta")}
    require(assets == metadata, f"Missing or orphaned Unity metadata: {sorted(assets ^ metadata)}")
    guids = {}
    for key in sorted(metadata):
        text = data[key + ".meta"].decode()
        match = re.findall(r"^guid: ([0-9a-f]{32})$", text, re.M)
        require(len(match) == 1 and match[0] not in guids.values(), f"Invalid or duplicate GUID for {key}")
        require(("folderAsset: yes" in text) == (key in folders), f"Incorrect folder metadata for {key}")
        guids[key] = match[0]
    scene = data[SAMPLE + "/PhysicsSandbox.unity"].decode()
    require("guid: " + guids[SAMPLE + "/Box3DSandboxDemo.cs"] in scene, "Sample controller GUID mismatch")
    base = json.loads(data[SAMPLE + "/Box3D.Samples.PhysicsSandbox.asmdef"])
    adapter = json.loads(data[SAMPLE + "/InputSystem/Box3D.Samples.PhysicsSandbox.InputSystem.asmdef"])
    require("Unity.InputSystem" not in base["references"] and base["name"] in adapter["references"]
            and "Unity.InputSystem" in adapter["references"]
            and {"ENABLE_INPUT_SYSTEM", "BOX3D_SAMPLE_INPUT_SYSTEM"} <= set(adapter["defineConstraints"])
            and any(d["name"] == "com.unity.inputsystem" and d["define"] == "BOX3D_SAMPLE_INPUT_SYSTEM"
                    for d in adapter["versionDefines"]), "Sample input adapter must be optional")
    linker = ET.fromstring(data[SAMPLE + "/link.xml"])
    preserved = {t.get("fullname") for t in linker.findall("./assembly[@fullname='UnityEngine.PhysicsModule']/type")
                 if t.get("preserve") == "all"}
    require({"UnityEngine.BoxCollider", "UnityEngine.SphereCollider"} <= preserved, "Missing sample linker rules")
    for rel, host in PLUGINS.items():
        meta = data[rel + ".meta"]
        source = importer(rel, host)
        os_name, target, cpu = TARGETS[host]
        text = meta.decode()
        require(meta == source.read_bytes() and "PluginImporter:" in text and "Editor: Editor" in text
                and f"OS: {os_name}" in text
                and f"Standalone: {target}" in text and text.count(f"CPU: {cpu}") == 2
                and text.count("enabled: 1") == 2 and "Any:\n    second:\n      enabled: 0" in text,
                f"Wrong importer for {host}")
    print(f"Validated {len(guids)} unique Unity GUIDs and all three desktop importers")


def validate_archive(path, sources):
    with tarfile.open(path, "r:gz") as archive:
        members = archive.getmembers()
        require(len(members) == len(sources) and {m.name for m in members} == {"package/" + p for p in sources}
                and all(m.isfile() for m in members), "Unexpected, duplicate or missing archive files")
        data = {m.name[len("package/"):]: archive.extractfile(m).read() for m in members}
    for rel, src in sources.items():
        if src.is_relative_to(PACKAGE):
            require(data[rel] == src.read_bytes(), f"Archive differs from checkout at {rel}")
    validate_metadata(data)
    with tempfile.TemporaryDirectory() as tmp:
        for rel, host in PLUGINS.items():
            binary = Path(tmp, BINARIES[host])
            binary.write_bytes(data[rel])
            verify(binary)
    print(f"Verified {path} ({len(data)} files)")


def assemble(path, sources):
    # Canonical gzip header, tar metadata, file order and modes for identical input bytes.
    with path.open("wb") as dest, gzip.GzipFile(filename="", fileobj=dest, mode="wb", mtime=0) as gz:
        with tarfile.open(fileobj=gz, mode="w") as archive:
            for rel, source in sorted(sources.items()):
                require(source.is_file() and not source.is_symlink(), f"Missing or invalid file {source}")
                data = source.read_bytes()
                entry = tarfile.TarInfo("package/" + rel)
                entry.size = len(data)
                entry.mode = 0o755 if rel in PLUGINS else 0o644
                archive.addfile(entry, io.BytesIO(data))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("tag")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--check", action="store_true")
    group.add_argument("--verify", type=Path, metavar="ARCHIVE")
    args = parser.parse_args()
    version = version_for(args.tag)
    sources = package_files()
    if args.check:
        data = {key: src.read_bytes() for key, src in sources.items() if src.is_relative_to(PACKAGE)}
        for rel, host in PLUGINS.items():
            data[rel] = b""
            data[rel + ".meta"] = importer(rel, host).read_bytes()
        validate_metadata(data)
    else:
        path = args.verify or Path(f"{PACKAGE.name}-{version}.tgz")
        if not args.verify:
            assemble(path, sources)
        validate_archive(path, sources)
