#!/usr/bin/env python3
"""Render the transparent Box3D figures and their accessible Markdown data."""
from __future__ import annotations

import argparse
from html import escape
import json
import math
from pathlib import Path
import re
import sys
from urllib.parse import unquote, urlsplit
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
IMAGES = ROOT / "docs/images"
DATA = json.loads((ROOT / "docs/benchmarks.json").read_text(encoding="utf-8"))
# The original light vermilion measures 5.44:1 on white. Keep it inside the
# logo arrow. Its outline and all data use a four-level correction on red.
VERMILION = {"light": "#c82e15", "dark": "#ff5c39"}
THEMES = {
    "light": ("#ffffff", "#111827", "#4b5563", "#c42e15"),
    "dark": ("#0d1117", "#f3f4f6", "#9ca3af", "#ff5c39"),
}
BADGES = {
    "openupm": ("OpenUPM", 78),
    "release": ("GitHub Release", 116),
    "license": ("MIT", 44),
    "unity": ("Unity 6+  |  7 CoreCLR Verified", 196),
    "submodule": ("C17 Submodule", 116),
}


def contrast(a, b):
    def luminance(color):
        channels = [int(color[i:i+2], 16) / 255 for i in (1, 3, 5)]
        linear = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055)**2.4
                  for c in channels]
        return sum(c * weight for c, weight in zip(linear, (0.2126, 0.7152, 0.0722)))

    low, high = sorted((luminance(a), luminance(b)))
    return (high + 0.05) / (low + 0.05)


def validate():
    for mode, (bg, *colors) in THEMES.items():
        ratios = [contrast(bg, color) for color in colors]
        if min(ratios) < 5.6 or ratios[0] < 7 or ratios[1] < 7:
            raise ValueError(f"Low contrast on {bg}: {ratios}")
        if contrast(bg, VERMILION[mode]) < 4.5:
            raise ValueError(f"Low logo fill contrast on {bg}")
        print(f"{mode} on {bg} (ink / secondary / accent and logo outline):",
              " / ".join(f"{ratio:.2f}:1" for ratio in ratios))
    if contrast("#ffffff", "#30363d") < 7:
        raise ValueError("Low badge contrast")

    rows = DATA["step"]["results"]
    if [(r["bodies"], r["workers"]) for r in rows] != [
            (n, w) for n in (64, 160, 512) for w in (1, 4)]:
        raise ValueError("Expected one and four workers per scene, in ascending order")
    for row in rows:
        if not 0 < row["p50_us"] <= row["p95_us"] <= row["p99_us"] < math.inf:
            raise ValueError(f"Invalid percentiles: {row}")
    # The bilingual interpretation below describes this particular crossover.
    if [a["p50_us"] < b["p50_us"] for a, b in zip(rows[::2], rows[1::2])] != [True, True, False]:
        raise ValueError("Worker scaling changed. Revisit the benchmark commentary.")
    hashes = DATA["determinism"]["fnv1a64"]
    if (set(hashes) != {"arm64", "x86_64"} or len(set(hashes.values())) != 1
            or not re.fullmatch("[0-9a-f]{16}", hashes["arm64"])):
        raise ValueError("Review replay results before publishing a determinism claim")


def palette(mode):
    _, ink, secondary, accent = THEMES[mode]
    return (f".ink{{fill:{ink}}}.secondary{{fill:{secondary}}}.accent{{fill:{accent}}}"
            f".frame{{fill:none;stroke:{ink}}}.signal{{fill:none;stroke:{accent}}}"
            f".rule{{fill:none;stroke:{secondary}}}"
            f".axis{{fill:{VERMILION[mode]};stroke:{accent}}}")


def svg(mode, title, height, parts, width=880):
    colors = palette(mode)
    if width == 256:  # The standalone mark responds to the viewer's theme.
        colors += "@media(prefers-color-scheme:dark){" + palette("dark") + "}"
    body = "\n  ".join(parts)
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}" role="img" aria-label="{escape(title)}">
  <title>{escape(title)}</title>
  <style>
    text{{font-family:"Helvetica Neue",Arial,sans-serif}}
    .mono{{font-family:Menlo,Consolas,"Liberation Mono",monospace;font-variant-numeric:tabular-nums}}
    {colors}
  </style>
  {body}
</svg>
'''


def label(x, y, value, size=14, color="ink", *, mono=False, bold=False, anchor="start", spacing=0):
    classes = color + (" mono" if mono else "")
    return (f'<text x="{x}" y="{y}" class="{classes}" font-size="{size}" '
            f'font-weight="{700 if bold else 400}" text-anchor="{anchor}" '
            f'letter-spacing="{spacing}">{escape(str(value))}</text>')


def path(d, kind="rule", weight=1):
    return f'<path class="{kind}" stroke-width="{weight}" d="{d}"/>'


def mark():
    # The missing corner lets the positive axis pass through the frame.
    return [
        path("M105 35.5 64 12 8 44V108L64 140 120 108V61M8 44 64 76V140", "frame", 10),
        path("M78 72.5 120.4 47.6 124.1 54.3 141.5 31.5 112.6 33.9 116.4 40.6 74 65.5Z", "axis", 2),
    ]


# Outlines keep the wordmark's weight, spacing and counters constant without a web font.
WORDMARK = '''<g class="ink" fill-rule="evenodd" transform="translate(181 31)">
    <path d="M0 0H30C46 0 54 7 54 18Q54 29 45 33Q57 37 57 49C57 62 47 70 30 70H0ZM15 13V28H29Q39 28 39 20.5T29 13ZM15 41V57H31Q41 57 41 49T31 41Z"/>
    <path d="M103 -1A36 36 0 1 0 103 71A36 36 0 1 0 103 -1ZM103 13A21 22 0 1 1 103 57A21 22 0 1 1 103 13Z"/>
    <path d="M145 0H163L178 23 193 0H211L187 34 212 70H194L178 46 162 70H144L169 34Z"/>
    <path d="M220 0H271V12L253 29C265 30 274 37 274 49C274 62 263 71 246 71Q228 71 217 58L227 48Q235 58 246 58C254 58 259 54 259 49C259 43 254 40 245 40H237V30L254 13H220Z"/>
    <path d="M287 0H314C336 0 351 14 351 35S336 70 314 70H287ZM302 14V56H314C327 56 336 48 336 35S327 14 314 14Z"/>
  </g>'''


def header(mode):
    return svg(mode, "BOX3D — Native C17 physics bridge for Unity", 168, [
        *mark(), WORDMARK,
        label(182, 128, "NATIVE C17 PHYSICS BRIDGE FOR UNITY", 13.5,
              mono=True, bold=True, spacing=1.65),
        label(874, 74, "macOS  /  Linux  /  Windows", 13, "secondary", mono=True, anchor="end"),
        label(874, 97, "arm64  /  x86_64", 13, "secondary", mono=True, anchor="end"),
        path("M5 161.5H875M5 157V166M222.5 159V164M440 157V166M657.5 159V164"),
        path("M875 156V167", "signal", 3),
    ])


def badge(name, width):
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="23" viewBox="0 0 {width} 23" role="img" aria-label="{name}">
  <rect width="{width}" height="23" fill="#30363d"/>
  <text x="{width/2:g}" y="16" fill="#ffffff" font-family="Arial,sans-serif" font-weight="bold" font-size="12" text-anchor="middle">{name}</text>
</svg>
'''


def architecture(mode):
    # One horizontal pass into the solver, then the same buffer back to Unity.
    parts = [
        path("M6 10.5H266M311 10.5H571M616 10.5H874", "frame", 1.5),
        path("M311 10.5H571", "signal", 3),
        path("M7 63H42V87H7ZM13 57V51H49V80H46M20 46V40H56V72H54", "frame", 2.4),
        path("M16 75H33", "signal", 3),
        path("M312 43H331V85H312M363 43H344V85H363", "frame", 2.6),
        path("M309 64H366L358 56M366 64L358 72", "signal", 3),
        path("M617 64H626L639 43H663L676 64H685M626 64L639 85H663L676 64", "frame", 2.5),
        path("M632 64H670", "signal", 3),
        path("M78 64H284L275 55M284 64L275 73M388 64H589L580 55M589 64L580 73", "frame", 2),
        label(7, 115, "01   UNITY CONTROL PLANE", 13, "secondary", mono=True, bold=True),
        label(312, 115, "02   BATCHED C17 SHIM", 13, "accent", mono=True, bold=True),
        label(617, 115, "03   PINNED SUBMODULE", 13, "secondary", mono=True, bold=True),
        label(6, 145, "Unity", 23, bold=True),
        label(311, 145, "libbox3d_unity", 23, bold=True),
        label(616, 145, "erincatto/box3d", 23, bold=True),
        label(7, 170, "Mono  /  IL2CPP  /  CoreCLR", 15),
        label(312, 170, "Step + read in one P/Invoke", 15),
        label(617, 170, "Multithreaded Soft Step solver", 15),
        label(7, 192, "Fixed timestep, reusable buffer", 14, "secondary"),
        label(312, 192, "Handles, guards, contact ring", 14, "secondary"),
        label(617, 192, f'Upstream @ {DATA["box3d"][:10]}', 14, "secondary", mono=True),
        path("M685 64H874V231H8L17 222M8 231L17 240", "signal", 2),
        label(439, 257, "Body states return in the same call. Contact readers use separate cursors.",
              14, anchor="middle"),
    ]
    return svg(mode, "Unity → C17 shim → Box3D Soft Step → Unity body states", 269, parts)


def state_layout(mode):
    """Byte offsets from the desktop ABI. The replay skips the two outer fields."""
    fields = [("Handle", 8), ("Position", 12), ("Rotation", 16),
              ("Linear velocity", 12), ("Angular velocity", 12), ("Awake", 4)]
    parts = [
        label(6, 29, "One record in the state buffer", 22, bold=True),
        label(874, 27, "B3uBodyState   /   ABI v1   /   64 B", 14,
              "secondary", mono=True, anchor="end"),
    ]
    offset = 0
    for name, size in fields:
        x = 24 + offset * 13
        center = x + size * 6.5
        parts += [
            label(x, 69, offset, 13, "secondary", mono=True, anchor="middle"),
            path(f"M{x} 78V143", "frame", 1.5),
            label(center, 103, name, 12 if size == 4 else 14, bold=True, anchor="middle"),
            label(center, 126, f"{size} B", 13, "secondary", mono=True, anchor="middle"),
        ]
        offset += size
    payload = DATA["determinism"]["bytes_per_body"]
    if payload != offset - 12:
        raise ValueError("T1 payload must span pose and both velocity fields")
    parts += [
        label(856, 69, offset, 13, "secondary", mono=True, anchor="middle"),
        path("M856 78V143M24 82H856M24 139H856", "frame", 1.5),
        path("M128 150V161H804V150M466 161V169", "signal", 2.5),
        label(466, 192, f"T1   /   {payload} bytes per body in the final hash", 15,
              "accent", mono=True, bold=True, anchor="middle"),
    ]
    return svg(mode, "64-byte state. T1 hashes bytes 8 through 59, omitting the handle and awake flag.",
               208, parts)


def benchmark(mode):
    step = DATA["step"]
    rows = step["results"]
    ceiling = 100 * math.ceil(max(row["p50_us"] for row in rows) / 100)
    parts = [
        label(6, 28, "Native step time", 23, bold=True),
        label(874, 26, f'{DATA["hardware"]}   /   {DATA["build"]}', 14,
              "secondary", anchor="end", mono=True),
        label(7, 54, f'{step["hz"]} Hz   ·   {step["substeps"]} substeps   ·   '
              f'sleep {"on" if step["sleep"] else "off"}   ·   {step["warmup"]} warm-up steps   ·   '
              f'{step["samples"]} timed steps per row', 14, "secondary"),
        path("M6 73.5H874", "frame", 1.5),
        label(7, 98, "BODIES", 13, "secondary", mono=True, bold=True),
        label(122, 98, "WORKERS", 13, "secondary", mono=True, bold=True, anchor="middle"),
        label(182, 98, "MEDIAN  /  µs", 13, "secondary", mono=True, bold=True),
    ]
    for i, p in enumerate((50, 95, 99)):
        parts.append(label(652 + 111*i, 98, f"p{p}  /  µs", 13, "secondary",
                           mono=True, bold=True, anchor="end"))
    for i, row in enumerate(rows):
        y = 129 + i * 34 + (i // 2) * 17
        color = "ink" if row["workers"] == 1 else "accent"
        width = 352 * row["p50_us"] / ceiling
        if i % 2 == 0:
            if i:
                parts.append(path(f"M6 {y-25.5}H874"))
            parts.append(label(7, y+24, row["bodies"], 21, bold=True))
        parts.extend([
            label(122, y+5, row["workers"], 16, color, bold=True, mono=True, anchor="middle"),
            f'<rect x="182" y="{y-7}" width="{width:.3f}" height="14" class="{color}"/>',
        ])
        for j, p in enumerate((50, 95, 99)):
            parts.append(label(652 + j*111, y+5, f'{row[f"p{p}_us"]:.3f}', 15.5,
                               color if j == 0 else "ink", mono=True, bold=j == 0, anchor="end"))
    parts.append(path("M182 358.5H534"))
    for i in range(6):
        x = 182 + 352 * i / 5
        parts.append(path(f"M{x:g} 355V362"))
        parts.append(label(x, 380, ceiling*i//5, 12.5, "secondary", mono=True, anchor="middle"))
    return svg(mode, "Native step time in microseconds. Bars show p50. Lower is faster.", 392, parts)


def evidence(korean):
    d, gc, native = DATA["determinism"], DATA["managed"], DATA["native"]
    step = DATA["step"]
    rows = step["results"]
    revision = DATA["revision"]
    source = f'[{revision[:7]}](https://github.com/kwan3854/Unity-Box3D/commit/{revision})'
    ci = "https://github.com/kwan3854/Unity-Box3D/actions/runs/51995503421"
    diff = 100 * (1 - rows[-1]["p50_us"] / rows[-2]["p50_us"])
    if korean:
        summary = ('강체가 64개, 160개일 때는 워커 하나로 돌리는 편이 빨랐습니다. '
                   '512개일 때는 결과가 뒤집혔습니다. 워커를 네 개로 늘리자 스텝 시간의 중앙값이 '
                   f'{rows[-2]["p50_us"]:.3f} µs에서 {rows[-1]["p50_us"]:.3f} µs로 **{diff:.1f}%** 줄었습니다.')
        method = (f'{source} · {DATA["hardware"]} · {DATA["build"]} · {step["hz"]} Hz · '
                  f'서브스텝 {step["substeps"]}회 · 워밍업 {step["warmup"]}회 · 측정 {step["samples"]}회')
        fixture = ('[T1 테스트](native/tests/tests.cpp)는 상자 100개와 용접 조인트로 이은 널빤지 4개를 두고 '
                   '폭발을 세 번 일으킵니다. x86_64 빌드는 Rosetta로 실행했습니다. '
                   f'[데스크톱 CI]({ci})에서도 macOS, Linux, Windows의 최종 해시가 모두 같았습니다.')
        caption = "측정값 전체 보기 (단위 µs)"
        scene = "강체 수 | 워커 수"
        replay = "아키텍처 | 워커 수 | 스텝 수 | 마지막 스텝의 FNV-1a-64"
        memory = f'**워밍업 후 {gc["warmed_calls"]}회 호출 시 관리 힙 할당량**'
        leaks = f'macOS `leaks`에서 확인한 누수는 **{native["leaked_bytes"]} B**입니다.'
    else:
        summary = ('One worker had the lower median at 64 and 160 bodies. At 512, four workers cut '
                   f'the median by **{diff:.1f}%**, from **{rows[-2]["p50_us"]:.3f} µs to '
                   f'{rows[-1]["p50_us"]:.3f} µs**.')
        method = (f'{source} · {DATA["hardware"]} · {DATA["build"]} · {step["hz"]} Hz · '
                  f'{step["substeps"]} substeps · {step["warmup"]} warm-up steps · {step["samples"]} samples')
        fixture = ('The [T1 replay](native/tests/tests.cpp) uses 100 boxes, four welded planks and '
                   'three explosions. The x86_64 run used Rosetta. '
                   f'[Desktop CI]({ci}) also printed the same final digest on macOS, Linux and Windows.')
        caption = "All measurements in µs"
        scene = "Bodies | Workers"
        replay = "Architecture | Workers | Steps | Final FNV-1a-64"
        memory = f'**Managed allocations over {gc["warmed_calls"]} warmed calls**'
        leaks = f'macOS `leaks` reported **{native["leaked_bytes"]} B** leaked.'
    lines = [summary, "", "<details>", f"<summary>{caption}</summary>", "", method, "",
             f"| {scene} | p50 | p95 | p99 |", "| ---: | ---: | ---: | ---: | ---: |"]
    for r in rows:
        lines.append(f'| {r["bodies"]} | {r["workers"]} | {r["p50_us"]:.3f} | '
                     f'{r["p95_us"]:.3f} | {r["p99_us"]:.3f} |')
    lines += ["", "</details>", "", "### 재현성 검증" if korean else "### Determinism",
              "", fixture, "", f"| {replay} |", "| --- | ---: | ---: | --- |"]
    for arch, digest in d["fnv1a64"].items():
        lines.append(f'| {arch} | {d["workers"]} | {d["steps"]} | `{digest}` |')
    count = d["steps"] * d["bodies"]
    if korean:
        lines += ["", f'매 스텝마다 두 월드의 위치·회전·선속도·각속도를 대조했습니다. 총 **{count:,}쌍**이 바이트 단위로 일치했습니다. '
                  f'해시는 마지막 스텝의 강체 {d["bodies"]}개에서 각각 {d["bytes_per_body"]}바이트씩 읽어 계산했습니다. '
                  '핸들과 수면 상태는 제외했습니다.']
    else:
        lines += ["", f'Each run compared two worlds at every step. All **{count:,} pairs** of body records '
                  f'matched byte for byte in pose, linear velocity and angular velocity. The final hash covers {d["bodies"]} records '
                  f'of {d["bytes_per_body"]} bytes each, excluding handles and awake flags.']
    lines += ["", "### 메모리 검사" if korean else "### Memory checks", "", memory, ""]
    for host, size in gc["allocated_bytes"].items():
        lines.append(f"- {host} · **{size} B**")
    asan, ubsan = native["asan_errors"], native["ubsan_errors"]
    checks = (f'네이티브 테스트에서 ASan이 보고한 오류는 {asan}건, UBSan은 {ubsan}건입니다.'
              if korean else f'ASan reported {asan} errors and UBSan reported {ubsan} in the native suite.')
    lines += ["", f"{checks} {leaks}"]
    return "\n".join(lines)


def figures():
    yield "box3d-mark.svg", svg("light", "Box3D", 256, [
        '<g transform="translate(9 3) scale(1.64)">', *mark(), "</g>"], width=256)
    for mode in THEMES:
        yield f"box3d-header-{mode}.svg", header(mode)
        yield f"arch-{mode}.svg", architecture(mode)
        yield f"arch-batch-{mode}.svg", state_layout(mode)
        yield f"bench-step-{mode}.svg", benchmark(mode)
    for key, (name, width) in BADGES.items():
        yield f"badge-{key}.svg", badge(name, width)


def check_images(readme, content):
    # Cover both picture sources (including multiple density candidates) and fallbacks.
    sources = []
    for value in re.findall(r"""(?:srcset|src)\s*=\s*["']([^"']+)["']""", content, re.I):
        sources.extend(part.split()[0] for part in value.split(",") if part.strip())
    sources += re.findall(r"!\[[^\]]*\]\(\s*<?([^\s)>]+)", content)
    for src in sources:
        url = urlsplit(src)
        if url.scheme or url.netloc:
            continue
        image = readme.parent / unquote(url.path)
        if not image.is_file():
            raise ValueError(f"{readme.name}: missing image {src}")
    for stem in ("box3d-header", "arch", "bench-step"):
        for mode in THEMES:
            expected = f"docs/images/{stem}-{mode}.svg"
            if expected not in sources:
                raise ValueError(f"{readme.name}: missing reference to {expected}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="fail on stale output without writing")
    args = parser.parse_args()
    validate()
    stale = []

    def sync(file, content):
        if file.is_file() and file.read_text(encoding="utf-8") == content:
            return
        if args.check:
            stale.append(str(file.relative_to(ROOT)))
        else:
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text(content, encoding="utf-8")

    for filename, content in figures():
        ET.fromstring(content)
        sync(IMAGES / filename, content)
    for name in ("README.md", "README-KR.md"):
        file = ROOT / name
        content = file.read_text(encoding="utf-8")
        start, end = "<!-- benchmarks:start -->", "<!-- benchmarks:end -->"
        if content.count(start) != 1 or content.count(end) != 1 or content.index(start) > content.index(end):
            raise ValueError(f"{name}: expected one pair of benchmark markers")
        before, after = content.split(start)[0], content.split(end)[1]
        updated = f'{before}{start}\n\n{evidence(name == "README-KR.md")}\n\n{end}{after}'
        check_images(file, updated)
        sync(file, updated)
    if stale:
        sys.exit(f"Out of date: {', '.join(stale)}. Run bash scripts/update-docs.sh")
    print("Checked" if args.check else "Updated", "Box3D figures, benchmark tables and README images.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError) as error:
        sys.exit(str(error))
