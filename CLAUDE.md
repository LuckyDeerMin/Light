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

> 마스크는 하나, 소비자는 둘. 둘이 같은 데이터를 읽으니 경계가 절대 어긋나지 않는다.

- **CPU 소비자(게임플레이)**: `LightField.IsLit(worldPos)` / `Coverage(worldPos)` 로 밟힘/추락 판정.
- **GPU 소비자(비주얼)**: 바닥 셰이더가 같은 마스크 텍스처를 샘플해 그린다.

원칙:
1. **게임플레이용 빛과 비주얼용 빛을 분리한다.** GPU 렌더 결과를 readback해서 판정하지 않는다(한 프레임 지연·비동기 어긋남·디버깅 지옥). 권위 있는 빛 필드로 판정하고, 셰이더는 그걸 시각적으로 일치시키기만 한다.
2. **좌표 글루는 한 곳에만.** `world ↔ UV ↔ texel` 매핑을 `LightField` 한 곳에 박고, 셰이더도 정확히 같은 식을 쓴다: `uv = (worldXZ - floorMin) / floorSize`.
3. **콜라이더로 빛 모양을 흉내내지 않는다.** 컨트롤러가 마스크 주도(mask-driven): 발밑을 `IsLit()`로 샘플해 Grounded/Falling 전환.
4. **고정 광원이면 마스크를 런타임에 재계산하지 않는다.** 한 번만 Build.

## 코드 구조 (`Assets/_Light/`)

- `Scripts/Core/LightField.cs` — 마스크 집계기. 등록된 `LightSource2D`들의 커버리지를 max로 합쳐 CPU 배열 + GPU 텍스처 + 셰이더 글로벌을 채운다. 좌표 매핑 캡슐화. 광원이 움직이면 `MarkDirty()` → `LateUpdate`에서 Build 1회(정적이면 안 굽음). (네임스페이스 `LightWalk.Core`)
- `Scripts/Core/LightSource2D.cs` — 광원 베이스. Transform 변화 감지 → `MarkDirty`. 파생은 `Coverage(worldXZ)`만 구현.
- `Scripts/Core/OmniLight2D.cs` — 구슬형 원형 광원(radius, softness).
- `Scripts/Core/SearchLight2D.cs` — 부채꼴 빔(range, coneAngle). Y축 회전으로 빔 방향 제어.
- `Scripts/Gameplay/PlayerMaskController.cs` — 마스크 주도 플레이어. (네임스페이스 `LightWalk.Gameplay`)
- `Scripts/Gameplay/LightPickup.cs` — 마우스 우클릭으로 광원(구슬) 들기/놓기. 든 동안 커서를 바닥 평면에 투영해 따라옴. 픽업 레이용 Collider 필요.
- `Shaders/FloorLightMask.shader` — `LightWalk/FloorLightMask`. 마스크 샘플 → `clip()`으로 어둠 폐기(void) → 경계 emissive 림.

### 광원 추가 규칙
- 새 광원 타입은 `LightSource2D`를 상속하고 `Coverage(Vector2 worldXZ)`(0~1)만 구현한다. 베이스가 자동 등록·dirty 처리.
- 광원은 여전히 **게임플레이용**(마스크에 기여)이다. `UnityEngine.Light`(비주얼)와 혼동 금지.

> 네임스페이스는 `UnityEngine.Light` 와 충돌을 피하려 `Light`가 아닌 `LightWalk` 사용.

## 로드맵

- **1주차 프로토(현재)**: 고정 광원 1개 + 바닥 2D 빛 마스크 + 빛 위만 걷고 벗어나면 추락. 쿼터뷰 한 화면, 회전·적 없음. "빛 위만 걷는다"가 손맛으로 재밌는지 검증.
- 이후: 무빙 라이트, 2D 오클루더(장애물 풋프린트 그림자), 멀티 라이트, 툰 셰이딩/하드 터미네이터 강화, 풀스크린 void 렌더 피처.

## 작업 규칙

- 차근차근 단계적으로 진행한다. 큰 변경은 한 번에 하지 말고 합의 후 적용한다.
- 코드/씬을 수정하기 전에 관련 파일을 먼저 읽고 기존 구조를 이해한다.
