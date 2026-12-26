#!/usr/bin/env bash
# Run the pure managed tests without starting an Editor. Use an SDK matching the reference assemblies.
set -euo pipefail
if [[ $# -lt 3 || $# -gt 4 ]]; then
    echo 'usage: test-managed.sh DOTNET_ROOT UNITY_RESOURCES PLUGIN [V0.1_PLUGIN]' >&2
    exit 2
fi
sdk=$1
resources=$2
plugin=$3
legacy=${4:-}
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
package=Packages/com.kwanjoong.box3d
core="$resources/Scripting/Managed/UnityEngine/UnityEngine.CoreModule.dll"
nunit=("$resources"/PackageManager/BuiltInPackages/com.unity.ext.nunit/*/unity-custom/nunit.framework.dll)
cp "$core" "${nunit[0]}" "$out/"
version=$("$sdk/dotnet" --version)
major=${version%%.*}
refs=()
packs=("$sdk"/packs/Microsoft.NETCore.App.Ref/"$major".*/ref/net"$major".0)
for file in "${packs[0]}"/*.dll; do
    refs+=("-r:$file")
done
"$sdk/dotnet" "$sdk/sdk/$version/Roslyn/bincore/csc.dll" -nologo -nostdlib -unsafe -optimize+ -langversion:9 \
    "${refs[@]}" -r:"$core" -r:"${nunit[0]}" -out:"$out/Smoke.dll" \
    "$package"/Runtime/{Core/*.cs,World/*.cs,Native.cs} \
    "$package"/Tests/EditMode/{Fixture,Box3DV02ExpansionTests,ResultTests,ContactTests,MotionAndQueryTests,JointTests}.cs \
    "$package/Samples~/PhysicsSandbox/SandboxSimulation.cs" scripts/managed-smoke.cs
printf '{"runtimeOptions":{"tfm":"net%s.0","framework":{"name":"Microsoft.NETCore.App","version":"%s.0.0"}}}' \
    "$major" "$major" > "$out/Smoke.runtimeconfig.json"
if [[ -n "$legacy" ]]; then
    "$sdk/dotnet" "$out/Smoke.dll" "$legacy" --v01
fi
"$sdk/dotnet" "$out/Smoke.dll" "$plugin"
