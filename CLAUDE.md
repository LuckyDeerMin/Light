# CLAUDE.md

이 파일은 이 저장소에서 작업할 때 Claude Code에 제공되는 가이드입니다.

## 프로젝트 환경

- **엔진**: Unity 6.3 LTS (`6000.3.17f1`)
- **렌더 파이프라인**: Universal Render Pipeline (URP) `17.3.0`
- **입력**: Unity Input System `1.19.0` (구 Input Manager 사용 안 함)
- **플랫폼 프로파일**: PC / Mobile 두 가지 RP Asset + Renderer 구성
  - `Assets/Settings/PC_RPAsset.asset`, `PC_Renderer.asset`
  - `Assets/Settings/Mobile_RPAsset.asset`, `Mobile_Renderer.asset`

## 게임 컨셉

3D 쿼터뷰 "빛 위만 걷는다" 게임. 핵심 규칙은 **"빛 영역 = 실재"** — 빛이 닿은 바닥만 밟을 수 있고, 빛을 벗어나면 바닥을 뚫고 추락한다. (전작 `Closure`의 2D 마스크 규칙을 3D로 옮긴 것.)

조명 문제는 **바닥 평면 위 2D 문제로 눌러서** 푼다. 화면만 3D로 그리고, "밟을 수 있나" 판정은 바닥(XZ) 평면의 2D 빛 마스크로 결정한다.

## 핵심 아키텍처: 빛 마스크 = 단일 진실 소스

> 진실 소스는 하나(광원 집합), 소비자는 둘. 둘이 같은 수식으로 같은 파라미터를 평가하니 경계가 절대 어긋나지 않는다.

- **단일 진실 소스**: 등록된 `LightSource2D`들의 집합. 텍스처 베이크 없음(아날리틱).
- **CPU 소비자(게임플레이)**: `LightField.IsLit(worldPos)` / `Coverage(worldPos)` 가 광원들을 직접 max 합산해 밟힘/추락 판정.
- **GPU 소비자(비주얼)**: `LightField`가 광원 파라미터(A,B 배열)를 셰이더 글로벌로 넘기고, 바닥 셰이더가 **동일한 `CoverageOf` 수식**으로 픽셀마다 평가.

원칙:
1. **게임플레이용 빛과 비주얼용 빛을 분리한다.** GPU 렌더 결과를 readback해서 판정하지 않는다(한 프레임 지연·비동기 어긋남·디버깅 지옥). 권위 있는 빛 필드로 판정하고, 셰이더는 그걸 시각적으로 일치시키기만 한다.
2. **커버리지 수식은 한 벌만.** `LightSource2D.Coverage`(C#)와 `CoverageOf`(HLSL)가 **반드시 동일**해야 한다. 광원은 통일 파라미터 A,B(각 vec4)로 표현: `A.xy=위치, A.z=반경/사거리, A.w=거리soft / B.xy=빔방향, B.z=cosLimit(omni는 -2=전방향), B.w=각도soft`. 새 수식/타입 추가 시 두 곳을 같이 고친다.
3. **콜라이더로 빛 모양을 흉내내지 않는다.** 컨트롤러가 마스크 주도(mask-driven): 발밑을 `IsLit()`로 샘플해 Grounded/Falling 전환.
4. **아날리틱이라 베이크/재계산 없음.** 광원이 움직여도 매 프레임 `LightField.LateUpdate`가 globals만 갱신(거의 공짜). 해상도/광원 수와 무관하게 가볍고 경계도 픽셀 단위로 매끈. 셰이더 광원 배열 상한 `LightField.MaxLights=32`(HLSL `LF_MAX_LIGHTS`와 일치 유지).

## 코드 구조 (`Assets/_Light/`)

- `Scripts/Core/LightField.cs` — 광원 집합 관리 + 양 소비자 연결. `LateUpdate`에서 활성 광원 파라미터를 `_LFLightA/_LFLightB/_LFLightCount/_LitThreshold` 글로벌로 push. CPU `IsLit/Coverage`는 광원 직접 합산. 베이크 없음. (네임스페이스 `LightWalk.Core`)
- `Scripts/Core/LightSource2D.cs` — 광원 베이스. `GetParams(out A,out B)`만 파생이 구현하고, 커버리지 수식(`Coverage`)은 베이스가 단일 구현(HLSL `CoverageOf`와 동일).
- `Scripts/Core/OmniLight2D.cs` — 구슬형 원형 광원(radius, softness). B=(0,0,-2,1) 전방향.
- `Scripts/Core/SearchLight2D.cs` — 부채꼴 빔(range, coneAngle). Y축 회전으로 빔 방향 제어. B에 dir/cosLimit/edge 인코딩.
- `Scripts/Gameplay/PlayerMaskController.cs` — 3D 발판 플레이어. 입력 방향으로 회전(`Facing` 노출, `turnSpeed`). 발밑 스피어캐스트(`groundMask`=Ground 레이어)로 발판 표면에 착지. **빛=실재 게이트**: 착지 지점 XZ가 `LightField.IsLit()`(빛 기둥) 안일 때만 밟힘 — 빛 밖이면 발판 통과/추락. 점프(스페이스)+추락을 하나의 공중 상태로 통합. 마리오 느낌: 가변 점프 높이(스페이스 홀드)+빠른 낙하(`fallGravityMult`)+코요테 타임+점프 버퍼. 달리기(Shift)는 최대 속도↑, 이동은 가속도 기반(관성). 추락 시 **마지막 안전(빛 받는 발판) 지점**으로 부활. 벽 충돌은 `obstacleMask` 레이어에만 캡슐 캐스트(collide-and-slide). (네임스페이스 `LightWalk.Gameplay`)
- `Scripts/Gameplay/CameraFollow.cs` — 쿼터뷰 추적 카메라(오프셋 유지, `ignoreTargetY`로 점프 시 출렁임 방지).
- `Scripts/Gameplay/Enemy.cs` — 적. **빛/그림자 무관**하게 Rigidbody 물리로 발판 위를 돌아다님(이동은 빛 게이트 없음). `detectRange` 안→추격, `startleRange` 안→`PlayerCarry.ForceDrop`(놀라 구슬 떨어뜨림), `contactRange`+몸 겹침→`PlayerMaskController.Die()`(게임오버=씬 리로드). 플레이어가 위에서 하강해 닿으면→적 파괴+`StompBounce()`. 플레이어에 콜라이더가 없어 **판정은 거리 기반**. 플레이어보다 작게(0.8). **은신**: `hideInDark`면 빛 밖일 때 모든 Renderer를 꺼 안 보이게(판정은 계속). 적은 발판 끝에선 void로 떨어질 수 있음(ledge 회피·respawn 없음).
- `Scripts/Gameplay/RestartButton.cs` — UGUI 버튼에 붙여 클릭 시 씬 리로드(onClick 코드 연결). 씬 UI: `UICanvas`(Overlay) + `EventSystem`(**InputSystemUIInputModule** 필수, 구 모듈은 Input System에서 클릭 안 됨) + `RestartButton`.
- `Scripts/Gameplay/Carryable.cs` / `PlayerCarry.cs` — 구슬 물리 들기/놓기/던지기. F/B로 들기 토글. 들고 **R1·마우스 좌클릭 홀드** → 조준 모드(플레이어 정지=`SuppressMovement`, 이동키로 방향만 회전). 타겟 = **플레이어 앞방향(`PlayerMaskController.Facing`) × `throwDistance`** → 앞쪽으로 던짐. 포물선 점선(런타임 dot 풀) 미리보기, 버튼 떼면 `Release(v)`로 발사. 발사 속도는 `throwArcTime` 후 타겟 도달하도록 역산(`disp/T - 0.5*g*T`). 구슬이 `respawnY` 아래로 떨어지면 마지막 안착 지점으로 복구.
- `Shaders/FloorLightMask.shader` — `LightWalk/FloorLightMask`. 광원 글로벌을 받아 `CoverageOf`로 픽셀마다 평가 → `clip()`으로 어둠 폐기(void) → 경계 emissive 림. 텍스처 샘플 없음.

### 광원 추가 규칙
- 새 광원 타입은 `LightSource2D`를 상속하고 `GetParams(out A, out B)`만 구현한다(통일 파라미터). 커버리지 수식은 베이스 공통.
- A,B로 표현 못 하는 새 모양이 필요하면 C# `Coverage`와 HLSL `CoverageOf`를 **둘 다** 같이 확장한다(단일 진실 소스 유지).
- 광원은 **게임플레이용**(빛 판정에 기여)이다. `UnityEngine.Light`(비주얼 조명)와 혼동 금지.

### 레이어 / 발판 규칙
- **밟는 발판은 `Ground` 레이어(슬롯 9)**에 둔다(바닥·모든 발판 포함). 플레이어 `groundMask`가 이 레이어만 아래로 캐스트해 접지.
- **벽 등 막는 장애물은 `Obstacle` 레이어(슬롯 8)**. 플레이어 `obstacleMask`가 이 레이어만 수평 캐스트(collide-and-slide).
- Ground와 Obstacle는 분리한다. 한 오브젝트가 둘 다면 안 됨(밟기 vs 막기 역할 구분).
- **빛=실재는 발판에도 적용**: 발판이 빛 기둥(XZ) 안일 때만 밟힘. 새 발판은 Ground 레이어 + 빛 받는 위치에 둔다. 비주얼은 `FloorLightMask` 머티리얼을 쓰면 게임플레이 게이트와 자동 일치.
- **빛 기둥 모델(현재 단순화)**: 빛 판정은 2D(XZ)라, 같은 XZ 위 모든 높이의 발판이 함께 빛 받음(수직 무한 기둥). 추후 진짜 3D 라이트가 필요하면 발판별 라이트 판정으로 교체.

> 네임스페이스는 `UnityEngine.Light` 와 충돌을 피하려 `Light`가 아닌 `LightWalk` 사용.

## 로드맵

- **1주차 프로토(현재)**: 고정 광원 1개 + 바닥 2D 빛 마스크 + 빛 위만 걷고 벗어나면 추락. 쿼터뷰 한 화면, 회전·적 없음. "빛 위만 걷는다"가 손맛으로 재밌는지 검증.
- 이후: 무빙 라이트, 2D 오클루더(장애물 풋프린트 그림자), 멀티 라이트, 툰 셰이딩/하드 터미네이터 강화, 풀스크린 void 렌더 피처.

## 작업 규칙

- 차근차근 단계적으로 진행한다. 큰 변경은 한 번에 하지 말고 합의 후 적용한다.
- 코드/씬을 수정하기 전에 관련 파일을 먼저 읽고 기존 구조를 이해한다.
