# Publishing Unity-Box3D

Use the GitHub Release tarball as the distribution unit for both Unity Package Manager and OpenUPM. Git tracks the bindings and build inputs. The three compiled plug-ins exist only after the desktop build, so packing a checkout would leave users with a missing native library.

## 1. Prepare the stable version

For stable releases use exactly **`vMAJOR.MINOR.PATCH`**. The package version has no prefix, leading zeroes, prerelease suffix or build metadata. Keep these values together.

| Location | First stable package version |
| --- | --- |
| [Package manifest](../Packages/com.kwanjoong.box3d/package.json) | `"version": "0.1.0"` |
| [Changelog](../CHANGELOG.md) | `## [0.1.0]` |
| Git tag and GitHub Release tag | `v0.1.0` |
| Release asset | `com.kwanjoong.box3d-0.1.0.tgz` |

Update the examples in both READMEs. From the reviewed `main` commit run the [tests](../CONTRIBUTING.md), then check the documentation and the exact tag against the manifest.

```sh
bash scripts/update-docs.sh --check
python3 scripts/package-release.py v0.1.0 --check
gh run list -R kwan3854/Unity-Box3D --workflow ci.yml --branch main -L 5
```

Confirm that all three Release jobs succeeded for that SHA. The packaging script checks the manifest name, SemVer syntax and tag equality. For example, `v0.1` and `v0.1.0.0` both fail for version `0.1.0`.

## 2. Publish the desktop archive

The release maintainer tags the reviewed commit already on `origin/main` and pushes just that tag.

```sh
git fetch origin main
test "$(git rev-parse HEAD)" = "$(git rev-parse origin/main)" &&
  git tag -a v0.1.0 -m "Unity-Box3D v0.1.0" &&
  git push origin refs/tags/v0.1.0
```

[Publish desktop UPM package](../.github/workflows/release.yml) validates the tag and calls [Desktop native CI](../.github/workflows/ci.yml). Each runner checks out the pinned submodule, builds, tests, benchmarks and uploads its library with Unity importer metadata. [The assembler](../scripts/package-release.py) checks each binary and importer, then creates a tarball rooted at `package/`. Only the release job has write access to publish it.

Download the named asset into an empty directory. GitHub's automatic source archives omit the plug-ins.

```sh
gh release download v0.1.0 -R kwan3854/Unity-Box3D -p 'com.kwanjoong.box3d-0.1.0.tgz'
tar -xOf com.kwanjoong.box3d-0.1.0.tgz package/package.json
tar -tzf com.kwanjoong.box3d-0.1.0.tgz | grep 'Runtime/Plugins/'
```

Under `package/Runtime/Plugins/` expect each path below **and** its matching `.meta` file.

| Host | Library |
| --- | --- |
| macOS arm64 + x86_64 | `macOS/libbox3d_unity.dylib` |
| Linux x86_64 | `Linux/libbox3d_unity.so` |
| Windows x64 | `Windows/box3d_unity.dll` |

Install the archive with **Package Manager → Install package from tarball** in a clean project. Run the [quickstart](../README.md#quickstart) with no local source package or duplicate plug-in under `Assets`. Repeat on Unity 6 and Unity 7 CoreCLR before announcing compatibility.

## 3. Register once with OpenUPM

After the first GitHub Release has its asset, use the [OpenUPM submission form](https://openupm.com/packages/add/) or submit the following file to [openupm/openupm](https://github.com/openupm/openupm) as `data/packages/com.kwanjoong.box3d.yml`. Use the PR title `Create com.kwanjoong.box3d.yml`.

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
minVersion: '0.1.0'
trackingMode: githubRelease
githubReleaseAssetName: 'com.kwanjoong.box3d-'
image: 'https://raw.githubusercontent.com/kwan3854/Unity-Box3D/main/docs/images/box3d-mark.svg'
imageFit: contain
readme: 'main:README.md'
createdAt: 1798312920000
```

## 4. Verify the registry copy

A successful GitHub Release and a published registry version are separate milestones. Check the [OpenUPM package page](https://openupm.com/packages/com.kwanjoong.box3d/) and inspect the exact version before recommending the CLI. Run the following beside the downloaded GitHub asset.

```sh
registry=https://package.openupm.com
package=com.kwanjoong.box3d
url=$(npm view --registry="$registry" "$package@0.1.0" dist.tarball)
curl --fail --location "$url" --output registry.tgz
cmp "$package-0.1.0.tgz" registry.tgz
```

In a second clean Unity project run `openupm add com.kwanjoong.box3d` and repeat the same smoke test. If the registry is still missing the version, check the build history, tag spelling and asset prefix. If it contains bindings alone, check the tracking mode. Keep the GitHub tarball available while investigating. For corrections to an already published package, release a new patch version.
