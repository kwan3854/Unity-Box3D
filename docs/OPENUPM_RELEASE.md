# Publishing Unity-Box3D

Use the GitHub Release tarball as the distribution unit for both Unity Package Manager and OpenUPM. Git tracks the bindings and build inputs. The three compiled plug-ins exist only after the desktop build, so packing a checkout would leave users with a missing native library.

## 1. Prepare the stable version

The 0.2.1 release uses tag `v0.2.1` and archive `com.kwanjoong.box3d-0.2.1.tgz`. Use exactly **`vMAJOR.MINOR.PATCH`** without leading zeroes, prerelease suffixes or build metadata. Update the package manifest, native CMake version, changelog and both READMEs together. Run the [tests](../CONTRIBUTING.md) on the reviewed commit. Keep the same Bash shell for all steps below.

```bash
set -euo pipefail
pkg=com.kwanjoong.box3d
v=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["version"])' "Packages/$pkg/package.json")
tag="v$v"
asset="$pkg-$v.tgz"
repo=kwan3854/Unity-Box3D
bash scripts/update-docs.sh --check
python3 scripts/package-release.py "$tag" --check
gh run list -R "$repo" --workflow ci.yml --branch main -L 5
```

Confirm all three native jobs succeeded for the same reviewed SHA.

## 2. Publish the desktop archive

The release maintainer tags the reviewed commit already on `origin/main` and pushes just that tag.

```sh
git fetch origin main
test "$(git rev-parse HEAD)" = "$(git rev-parse origin/main)"
git tag -a "$tag" -m "Unity-Box3D $tag"
git push origin "refs/tags/$tag"
```

[Publish desktop UPM package](../.github/workflows/release.yml) validates the tag and calls [Desktop native CI](../.github/workflows/ci.yml). Each runner checks out the pinned submodule, builds, tests, benchmarks and uploads its library with Unity importer metadata. [The assembler](../scripts/package-release.py) checks each binary and importer, then creates a tarball rooted at `package/`. Only the release job has write access to publish it.

If a hosted macOS job never acquires a runner, check the run annotations first. A longer execution timeout cannot reserve queue capacity. For an unpublished tag, rerun the full workflow or dispatch the same reviewed tag on the [hosted Intel pool](https://docs.github.com/en/actions/reference/runners/github-hosted-runners). The dispatch rebuilds all three artifacts and publishes on success. Never move a tag or replace an existing release.

```bash
gh workflow run release.yml -R "$repo" --ref "$tag" -f intel_macos=true
```

After publication, download the named asset into an empty directory. GitHub's automatic source archives omit the plug-ins. Run from the matching tag checkout with LLVM tools on PATH. The validator checks the tracked file list and content, CPU and OS importers, GUIDs, scene reference and exact 50 exports per target. Inspect the logged dependencies for unexpected runtime requirements.

```bash
tmp=$(mktemp -d)
gh release download "$tag" -R "$repo" -p "$asset" -D "$tmp"
digest=$(gh api "repos/$repo/releases/tags/$tag" --jq ".assets[] | select(.name == \"$asset\") | .digest")
test "$digest" = "sha256:$(shasum -a 256 "$tmp/$asset" | cut -d ' ' -f 1)"
python3 scripts/package-release.py "$tag" --verify "$tmp/$asset"
```

Under `package/Runtime/Plugins/` expect each path below **and** its matching `.meta` file.

| Host | Library |
| --- | --- |
| macOS arm64 + x86_64 | `macOS/libbox3d_unity.dylib` |
| Linux x86_64 | `Linux/libbox3d_unity.so` |
| Windows x64 | `Windows/box3d_unity.dll` |

Install the archive with **Package Manager → Install package from tarball** in a clean project. Run the [quickstart](../README.md#quickstart) with no local source package or duplicate plug-in under `Assets`. Repeat on Unity 6 and Unity 7 CoreCLR. Import **Samples → Physics Sandbox** in a legacy-only project and another with the Input System enabled. Run EditMode and PlayMode, then smoke-test a stripped player with each supported backend, including IL2CPP. Check mouse input, labels, materials, lamp, sound, disable/re-enable and scene teardown. Verify built-in and URP, signed macOS players on both CPU families, Windows runtime dependencies and the oldest supported Linux image before announcing compatibility.

## 3. Register once with OpenUPM

After verifying the corrected archive and clean installs, use the [OpenUPM submission form](https://openupm.com/packages/add/) or submit the following file to [openupm/openupm](https://github.com/openupm/openupm) as `data/packages/com.kwanjoong.box3d.yml`. Use the PR title `Create com.kwanjoong.box3d.yml`.

Keep **`trackingMode: githubRelease`**. OpenUPM discovers the version from the tag and selects the asset on the identically tagged release. The filename prefix matches future versions too. Keep a single matching archive on each release. See [OpenUPM’s release asset rules](https://openupm.com/docs/adding-upm-package#publishing-from-a-github-release-asset).

```yaml
name: com.kwanjoong.box3d
aliases: []
displayName: Unity-Box3D
description: Native Box3D physics for Unity with batched body states, contact events and desktop plug-ins.
repoUrl: 'https://github.com/kwan3854/Unity-Box3D'
parentRepoUrl: null
licenseSpdxId: MIT
licenseName: MIT License
topics:
  - physics
hunter: kwan3854
gitTagPrefix: 'v'
gitTagIgnore: ''
minVersion: '0.2.1'
trackingMode: githubRelease
githubReleaseAssetName: 'com.kwanjoong.box3d-'
image: 'https://raw.githubusercontent.com/kwan3854/Unity-Box3D/main/docs/images/box3d-mark.svg'
imageFit: contain
readme: 'main:README.md'
createdAt: REPLACE_WITH_UNIX_MILLISECONDS
```

Replace `createdAt` at submission with the integer from `node -p "Date.now()"`. Keep 0.2.1 as the first eligible release after verification. Later patch releases do not require changing this floor.

## 4. Verify the registry copy

A successful GitHub Release and a published registry version are separate milestones. Check the [OpenUPM package page](https://openupm.com/packages/com.kwanjoong.box3d/) and inspect the exact version before recommending the CLI. Run the following beside the downloaded GitHub asset.

```sh
registry=https://package.openupm.com
url=$(npm view --registry="$registry" "$pkg@$v" dist.tarball)
test -n "$url"
curl --fail --location "$url" --output "$tmp/registry.tgz"
cmp "$tmp/$asset" "$tmp/registry.tgz"
```

In a second clean Unity project run `openupm add "$pkg@$v"` and repeat the same smoke test. If the registry is still missing the version, check the build history, tag spelling and asset prefix. If it contains bindings alone, check the tracking mode. Keep the GitHub tarball available while investigating. For corrections to an already published package, release a new patch version.
