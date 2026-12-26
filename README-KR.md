<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/box3d-header-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/box3d-header-light.svg" />
  <img src="docs/images/box3d-header-light.svg" alt="BOX3D — Unity용 네이티브 C17 물리 브리지" width="100%" />
</picture>

<p>
  <a href="docs/OPENUPM_RELEASE.md"><img src="docs/images/badge-openupm.svg" alt="OpenUPM" /></a>
  <a href="https://github.com/kwan3854/Unity-Box3D/releases"><img src="docs/images/badge-release.svg" alt="GitHub Release" /></a>
  <a href="LICENSE"><img src="docs/images/badge-license.svg" alt="MIT" /></a>
  <a href="Packages/com.kwanjoong.box3d/Tests/EditMode/NativeTests.cs"><img src="docs/images/badge-unity.svg" alt="Unity 6+ | 7 CoreCLR Verified" /></a>
  <a href="https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708"><img src="docs/images/badge-submodule.svg" alt="C17 Submodule" /></a>
</p>

[English](README.md) · **한국어**　 [설치](#설치) · [빠른 시작](#빠른-시작) · [벤치마크](#벤치마크) · [아키텍처](docs/ARCHITECTURE.md)

**Unity-Box3D**는 [에린 카토의 Box3D](https://github.com/erincatto/box3d)를 데스크톱 Unity에서 쓸 수 있게 해 주는 패키지입니다. 게임에서 직접 물리 월드를 만들고, 원하는 시점에 한 스텝씩 진행합니다. 움직이는 강체부터 잠든 강체까지, 한 번에 C# 버퍼로 읽어 옵니다.

## 브리지를 직접 만든 이유

상자 512개의 위치와 회전을 개별적으로 읽으면 한 틱에 네이티브 함수를 512번 호출해야 합니다. 물리 계산은 어차피 월드 단위로 하는데, 결과를 굳이 상자마다 따로 받아 올 이유가 있을까요?

그래서 한 번 호출하면 계산부터 결과 수집까지 끝나도록 만들었습니다. [Box3D의 C17 소스](https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708)는 Git 서브모듈로 버전을 고정하고 `libbox3d_unity`에 정적으로 링크합니다. 다른 래퍼의 릴리스 일정에 매이지 않고, 알파 버전에서 만난 문제도 브리지에서 처리할 수 있습니다.

- **구면 조인트**가 180° 꺾이면 비틀림 각을 정의할 수 없어 NaN이 생길 수 있습니다. 이때만 비틀림 제한을 잠시 풉니다.
- **잠든 강체**의 타입을 바꿀 때는 먼저 깨우고 비활성화한 뒤 `SetType`을 호출합니다. 다시 활성화한 뒤에는 속도나 목표 자세를 새로 지정하세요.
- **원기둥**은 정십이각기둥 모양의 볼록 껍질을 먼저 만든 뒤 원하는 크기로 조절합니다. 이렇게 하면 납작한 원기둥도 얇은 옆면이 사라지지 않습니다.

## 아키텍처

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/arch-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/arch-light.svg" />
  <img src="docs/images/arch-light.svg" alt="Unity의 Mono, IL2CPP, CoreCLR에서 C17 브리지를 한 번 호출하면 Box3D가 멀티스레드로 계산한 강체 상태를 돌려줍니다." width="100%" />
</picture>

`b3u_world_step_and_read_states`는 **P/Invoke 한 번**으로 월드를 한 스텝 진행하고, 접촉을 기록하고, 정적 강체를 제외한 모든 강체의 상태를 돌려줍니다. 접촉 이벤트는 별도로 모아서 읽습니다. 효과음과 피해 판정에 각각 커서를 두면 한쪽에서 먼저 읽어도 다른 쪽이 같은 충돌을 놓치지 않습니다.

좌표 변환, 핸들 수명, 버퍼 용량, 파손 가능한 조인트, 레이캐스트와 스윕은 [아키텍처 문서](docs/ARCHITECTURE.md)에 정리했습니다.

[0.2.1 API](docs/ARCHITECTURE.md#runtime-controls-and-queries-in-020)에서는 원하는 지점에 힘이나 충격량을 가하고, 실행 중에 질량과 표면 특성을 바꿀 수 있습니다. 힌지 모터와 로프, 겹침 검사, 캐릭터 이동을 위한 충돌 평면 계산도 지원합니다. 특정 강체 쌍의 충돌을 끄거나 센서 이벤트만 따로 읽을 수도 있습니다.

## 설치

**Unity 6(6000.0) 이상**에서 macOS arm64·x86_64, Linux x86_64, Windows x64를 대상으로 합니다. 0.2.1은 **6000.3.30f1**과 **7000.0.0b2**의 참조 어셈블리로 컴파일하고 별도 .NET 프로세스에서 검증했습니다. 에디터 및 플레이어 검증은 [릴리스 체크리스트](docs/OPENUPM_RELEASE.md)를 따릅니다.

**데스크톱 설치** · 0.2.1 배포 파일이 올라오기 전까지는 0.2.1 소스에서 [네이티브 플러그인을 빌드](CONTRIBUTING.md#build-a-local-plug-in)하세요. 패키지 관리자에서 **Install package from disk**를 선택하고 `Packages/com.kwanjoong.box3d/package.json`을 여세요. [GitHub Releases](https://github.com/kwan3854/Unity-Box3D/releases)에 `com.kwanjoong.box3d-0.2.1.tgz`가 올라오면 **Install package from tarball**로 설치할 수 있습니다. 0.1.0 플러그인으로는 새 기능을 사용할 수 없습니다.

**OpenUPM** · [레지스트리에 0.2.1이 등록되면](https://openupm.com/packages/com.kwanjoong.box3d/) Unity 프로젝트 루트에서 실행하세요.

```sh
openupm add com.kwanjoong.box3d@0.2.1
```

**UPM Git URL** · 같은 버전의 네이티브 플러그인을 따로 관리하는 프로젝트라면 **Install package from git URL**에서 릴리스 태그를 지정할 수 있습니다.

```text
https://github.com/kwan3854/Unity-Box3D.git?path=/Packages/com.kwanjoong.box3d#v0.2.1
```

Git에는 빌드한 라이브러리가 들어 있지 않아 URL만 추가하면 솔버를 불러올 수 없습니다. OpenUPM에서 릴리스와 같은 바이너리를 배포하는 방법은 [릴리스 가이드](docs/OPENUPM_RELEASE.md)를 참고하세요.

## 빠른 시작

새 씬에 기본 크기의 Cube를 하나 만들고 `DropBox.cs`를 붙입니다. Unity의 `Rigidbody`는 빼 둡니다. 재생하면 큐브가 3m 높이에서 떨어져 중심이 `y = 0.5` 부근에 멈춥니다. 바닥은 `y = 0`에 있습니다. 화면에는 보이지 않아도 Box3D 월드에는 들어 있습니다. 어셈블리 정의 파일을 쓴다면 `Box3D.Runtime`을 참조하세요.

```csharp
using Box3D;
using UnityEngine;

public sealed class DropBox : MonoBehaviour
{
    Box3DWorld world;
    Box3DTransformSync sync;

    void OnEnable()
    {
        Box3DResult<Box3DWorld> result = Box3DWorld.Create(
            new Box3DWorldDesc { BodyCapacity = 2 });

        if (!result.TryGetValue(out world))
        {
            Debug.LogError(result.Error);
            enabled = false;
            return;
        }

        sync = new Box3DTransformSync(world);
        var floor = world.CreateBody(Box3DBodyDesc.Static(Vector3.down * 0.5f));
        var cube = world.CreateBody(Box3DBodyDesc.Dynamic(Vector3.up * 3f));

        if (!floor.TryGetValue(out var ground) || !cube.TryGetValue(out var body) ||
            world.AddBox(ground, new Vector3(5f, 0.5f, 5f)).IsError ||
            world.AddBox(body, Vector3.one * 0.5f).IsError ||
            sync.Bind(body, transform).IsError)
        {
            Debug.LogError("Box3D scene setup failed.");
            enabled = false;
        }
    }

    void FixedUpdate()
    {
        sync.Capture(world.StepAndReadStates(Time.fixedDeltaTime));
        sync.Apply();
    }

    void OnDisable()
    {
        world?.Dispose();
        world = null;
        sync = null;
    }
}
```

`AddBox`에는 각 변의 **절반 길이**를 넘깁니다. 월드와 `Box3DTransformSync`가 `OnEnable`에서 잡아 둔 버퍼를 재사용하므로 워밍업이 끝나면 `FixedUpdate`에서 **관리 힙에 새로 할당하는 메모리는 0 B**입니다. 큐브를 더 쌓으려면 `BodyCapacity`를 늘리고 움직일 물체마다 `Bind`를 한 번씩 호출하세요. 한 스텝에 Box3D를 호출하는 횟수는 여전히 한 번입니다.

인스펙터로 구성할 때는 부모 오브젝트에 `Box3DWorldRunner`를, 자식에 `Box3DBodyAuthoring`을 붙이세요. 러너가 월드를 직접 진행하므로 같은 월드에서 스크립트로 스텝을 한 번 더 돌릴 필요가 없습니다.

패키지 관리자에서 **Samples → Physics Sandbox → Import**를 선택하면 [예제](Packages/com.kwanjoong.box3d/Samples~/PhysicsSandbox/README.md)를 열 수 있습니다. 모든 모양을 추가한 후에 질량을 재정의하세요. `CollideMover`가 반환한 평면만 사용하고, 256개에 도달하면 일부가 누락될 수 있습니다.

## 벤치마크

아래 수치는 [커밋 `b45377b`](https://github.com/kwan3854/Unity-Box3D/commit/b45377b6f1cc86120439b2714eeca3050d522aeb)에서 측정한 기준값입니다.

Apple M4 Max에서 [네이티브 벤치마크](native/tests/bench.cpp)로 `b3u_world_step` 한 번에 걸린 시간을 쟀습니다. 접촉을 수집하는 시간은 포함했고, C# 호출과 강체 상태 복사, 렌더링 시간은 뺐습니다. 막대는 중앙값입니다. 짧을수록 빠릅니다.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bench-step-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/bench-step-light.svg" />
  <img src="docs/images/bench-step-light.svg" alt="잠들지 않는 상자 64개, 160개, 512개를 워커 1개와 4개로 계산한 시간입니다. 아래 표에서 중앙값과 p95, p99를 볼 수 있습니다." width="100%" />
</picture>

<!-- benchmarks:start -->

강체가 64개, 160개일 때는 워커 하나로 돌리는 편이 빨랐습니다. 512개일 때는 결과가 뒤집혔습니다. 워커를 네 개로 늘리자 스텝 시간의 중앙값이 474.458 µs에서 353.750 µs로 **25.4%** 줄었습니다.

<details>
<summary>측정값 전체 보기 (단위 µs)</summary>

[b45377b](https://github.com/kwan3854/Unity-Box3D/commit/b45377b6f1cc86120439b2714eeca3050d522aeb) · Apple M4 Max · AppleClang 17 Release · 60 Hz · 서브스텝 4회 · 워밍업 120회 · 측정 600회

| 강체 수 | 워커 수 | p50 | p95 | p99 |
| ---: | ---: | ---: | ---: | ---: |
| 64 | 1 | 47.375 | 52.833 | 58.750 |
| 64 | 4 | 69.375 | 99.292 | 117.667 |
| 160 | 1 | 128.541 | 153.709 | 163.875 |
| 160 | 4 | 162.459 | 198.750 | 233.250 |
| 512 | 1 | 474.458 | 531.750 | 554.916 |
| 512 | 4 | 353.750 | 413.000 | 435.417 |

</details>

### 재현성 검증

[T1 테스트](native/tests/tests.cpp)는 상자 100개와 용접 조인트로 이은 널빤지 4개를 두고 폭발을 세 번 일으킵니다. x86_64 빌드는 Rosetta로 실행했습니다. [데스크톱 CI](https://github.com/kwan3854/Unity-Box3D/actions/runs/51995503421)에서도 macOS, Linux, Windows의 최종 해시가 모두 같았습니다.

| 아키텍처 | 워커 수 | 스텝 수 | 마지막 스텝의 FNV-1a-64 |
| --- | ---: | ---: | --- |
| arm64 | 1 | 600 | `80e4316b5470c9a6` |
| x86_64 | 1 | 600 | `80e4316b5470c9a6` |

매 스텝마다 두 월드의 위치·회전·선속도·각속도를 대조했습니다. 총 **62,400쌍**이 바이트 단위로 일치했습니다. 해시는 마지막 스텝의 강체 104개에서 각각 52바이트씩 읽어 계산했습니다. 핸들과 수면 상태는 제외했습니다.

### 메모리 검사

**워밍업 후 120회 호출 시 관리 힙 할당량**

- Unity 6 (6000.3.30f1) · **0 B**
- Unity 7 (7000.0.0b2 CoreCLR) · **0 B**

네이티브 테스트에서 ASan이 보고한 오류는 0건, UBSan은 0건입니다. macOS `leaks`에서 확인한 누수는 **0 B**입니다.

<!-- benchmarks:end -->

[할당량 테스트](https://github.com/kwan3854/Unity-Box3D/blob/b45377b6f1cc86120439b2714eeca3050d522aeb/Packages/com.kwanjoong.box3d/Tests/EditMode/NativeTests.cs)에서는 키네마틱 강체 하나를 시뮬레이션하면서 상태를 읽고, 호출 스레드의 관리 힙 할당량을 쟀습니다. 접촉이나 물리 아일랜드가 늘면 Box3D가 네이티브 메모리를 더 확보할 수 있습니다.

[측정 원본](docs/benchmarks.json) · [테스트 재현 및 기여 방법](CONTRIBUTING.md) · [변경 이력](CHANGELOG.md) · [MIT 라이선스](LICENSE) · [Box3D 저작권 고지](Packages/com.kwanjoong.box3d/Third-Party%20Notices.txt)
