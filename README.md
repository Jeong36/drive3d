# Drive3D

뒷좌석에 앉아 창밖을 바라보는 3D 드라이브 프로토타입입니다. 3D 장면을 낮은 해상도로 그린 뒤 정해진 팔레트와 점묘(디더링)로 다시 칠해, 픽셀 아트의 도트 질감과 3D 애니메이션 같은 움직임을 함께 냅니다. 차는 도로를 따라 스스로 달립니다.

| 오프로드 숲길 | 사이버펑크 도심 |
|---|---|
| ![오프로드 숲길](previews/forest.png) | ![사이버펑크 도심](previews/city.png) |

## 실행

필요한 것:

- [Godot 4.7.2 **.NET 버전**](https://godotengine.org/download) (일반 버전은 C#을 실행하지 못합니다)
- .NET SDK 8 이상
- Forward+ 렌더러를 지원하는 GPU

아래에서 `godot`은 Godot .NET 실행 파일입니다. macOS에서는 보통 `/Applications/Godot_mono.app/Contents/MacOS/Godot`입니다.

```sh
git clone https://github.com/Jeong36/drive3d.git
cd drive3d
dotnet build
godot --path . --import --headless   # 처음 한 번, 자산 가져오기
godot --path .
```

자산이 약 375MB라서 복제와 첫 가져오기에 시간이 걸립니다.

### 조작

| 입력 | 동작 |
|---|---|
| `1` / `2` | 오프로드 숲길 / 사이버펑크 도심 |
| `↑` / `↓` | 달리는 속도 조절 |
| 마우스 왼쪽 버튼 드래그 | 둘러보기 (놓으면 정면으로 돌아옴) |
| `H` | 화면 글자 숨기기 |

### 실행 인자

`--` 뒤에 붙입니다. 예: `godot --path . -- --place=2 --start=300`

| 인자 | 뜻 |
|---|---|
| `--place=N` | 시작 장소 (1 숲길, 2 도심) |
| `--start=거리` | 도로 위의 시작 위치 (m) |
| `--raw=1` | 팔레트를 적용하지 않은 화면. 팔레트를 새로 뽑을 때 씁니다 |
| `--log=1` | 속도, 기울기, 눈높이를 프레임마다 출력 |

## 실행 흐름

### 시작과 장소 전환

```mermaid
flowchart TD
    Start([Main._Ready]) --> Screen[바깥 화면과 실내 화면 준비]
    Screen --> Enter[Car.Enter: 차를 장소의 도로에 놓기]
    Enter --> Show[Main.Show]
    Key([1 / 2 키]) --> Enter
    Show --> Built{이미 만든 장소인가?}
    Built -- 아니요 --> Build[Place.Build]
    Build --> Forest[Forest: 지형, 나무, 풀, 바위]
    Build --> City[City: 도로, 건물, 간판, 교통]
    Built -- 예 --> Apply
    Forest --> Apply
    City --> Apply[다른 장소 숨기기, 하늘과 빛과 팔레트 적용]
```

### 매 프레임

```mermaid
flowchart LR
    Track[Track: 위치, 방향, 곡률] --> Car
    Height[Place.HeightAt: 네 바퀴 아래 높이] --> Car[Car: 속도, 서스펜션, 머리 흔들림]
    Car --> Camera[뒷좌석 카메라]
    Car --> Traffic[Traffic: 도심의 다른 차]
    Camera --> World[바깥 뷰포트<br/>세로 약 240도트]
    Camera --> Cabin[실내 뷰포트<br/>세로 약 360도트]
    World --> Post1[윤곽선, 팔레트, 디더링]
    Cabin --> Post2[윤곽선, 팔레트, 디더링]
    Post1 --> Out([겹쳐서 출력])
    Post2 --> Out
```

바깥과 실내는 서로 다른 뷰포트에서 그립니다. 그래서 풍경은 굵은 도트, 가까운 실내는 고운 도트로 보입니다. 무엇을 어느 카메라에 그릴지는 `Layers`의 렌더 레이어로 나눕니다.

## 구성

### `scripts/`: 공통

| 파일 | 역할 |
|---|---|
| `Main.cs` | 진입점. 화면 구성, 키 입력, 장소 전환, 팔레트 적용 |
| `Place.cs` | 장소의 틀. 도로, 땅 높이, 보이는 것, 빛, 팔레트, 주행 속도를 정하는 추상 클래스 |
| `Track.cs` | 닫힌 순환 도로의 중심선. 위치·방향·곡률과, 임의의 점에서 가장 가까운 도로를 계산 |
| `Car.cs` | 도로를 따라가는 자동 주행, 스프링 서스펜션, 뒷좌석 카메라, 전조등 |
| `Cabin.cs` | 차량 내부 모델에 소재를 입히고 핸들과 룸미러를 움직임 |
| `CabinOverlay.cs` | 실내만 따로 그려 바깥 풍경 위에 겹치는 화면 |
| `Layers.cs` | 카메라마다 그릴 대상을 가르는 렌더 레이어 |
| `Instancer.cs` | 같은 메시를 구역별 MultiMesh로 묶는 도우미 |
| `Noise.cs` | 지형과 배치에 쓰는 해시와 값 노이즈 |

### `scripts/`: 장소

| 파일 | 역할 |
|---|---|
| `Forest.cs` | 숲길의 도로 모양, 땅 높이, 하늘과 해 |
| `ForestTerrain.cs` | 도로에 가까울수록 촘촘해지는 지형 메시 |
| `ForestScenery.cs` | 나무, 풀, 고사리, 바위. 먼 나무는 8방향 그림(임포스터)으로 대신함 |
| `City.cs` | 도심의 도로 모양, 밤하늘, 안개, 노면 반사 |
| `CityBuilder.cs` | 필지를 나누어 건물, 간판, 가로등, 옆길, 고가 철도, 나는 차, 홀로그램을 배치 |
| `CityKit.cs` | 도심의 상자 메시, 소품 모델, 재질 모음 |
| `Traffic.cs` | 도심을 오가는 다른 차 |

### `shaders/`

| 파일 | 역할 |
|---|---|
| `pixel_post` | OKLab 색공간에서 가장 가까운 팔레트 색을 골라 Bayer 디더링으로 찍음 |
| `outline` | 깊이와 법선으로 한 도트 굵기의 윤곽선을 그림 |
| `toon.gdshaderinc` | 밝은 면, 중간 면, 그늘로 나뉘는 애니메이션풍 명암 |
| `cabin`, `mirror` | 차량 내부와 룸미러 |
| `forest_ground`, `forest_sky`, `foliage`, `impostor` | 숲의 땅, 하늘, 식물, 먼 나무 |
| `city_facade`, `city_ground`, `city_sky` | 건물의 창과 상점, 젖은 도로, 스모그 낀 밤하늘 |
| `city_sign`, `city_screen`, `city_hologram`, `city_steam` | 네온 간판, 전광판, 비단잉어 홀로그램, 맨홀 김 |
| `city_flyer`, `city_prop` | 나는 차와 고가 열차, 자동차·행인 등의 소품 |
| `city_common.gdshaderinc` | 도심 셰이더가 함께 쓰는 색과 함수 |

### `assets/`

| 폴더 | 내용 |
|---|---|
| `cabin/`, `city/` | Blender 스크립트로 만든 차량 내부와 도심 소품, 간판 글자판, 내장재 텍스처 |
| `foliage/`, `ground/`, `rocks/` | 숲의 식물, 땅 텍스처, 바위와 고사리 |
| `palettes/` | 장소별 팔레트. `<장소>.png`는 바깥, `<장소>_cabin.png`는 실내용 |

### `tools/`

만들어진 자산이 저장소에 들어 있으므로 게임을 실행하는 데는 필요 없습니다. Blender 5.3.1에서 사용했습니다.

| 파일 | 역할 |
|---|---|
| `fetch_assets.py` | Poly Haven 원본을 내려받고 MD5를 확인. `assets/`의 이름과 배치로 옮기는 과정은 포함하지 않음 |
| `bake_foliage.py` | 식물 원본을 glb와 임포스터 그림으로 변환 |
| `build_cabin.py` | 차량 내부를 만들고 주변광 차폐를 구움. `--preview`는 차체의 틈을 검사 |
| `build_city.py` | 간판 글자판, 자동차, 행인, 잉어 모델 생성 |
| `make_palettes.py` | 캡처 화면에서 팔레트를 추출 |

```sh
blender -b --python tools/build_cabin.py -- assets/cabin
blender -b --python tools/build_city.py -- assets/city
blender -b --python tools/make_palettes.py -- 48 캡처1.png 캡처2.png assets/palettes/city.png
```

자산을 다시 만든 뒤에는 `godot --path . --import --headless`를 한 번 실행합니다.

## 새 장소 추가

1. `Place`를 상속한 클래스를 만들어 도로(`Track`), 땅 높이, 빛, `Build`를 구현합니다.
2. `Main.cs`의 `_places` 배열에 추가합니다. 숫자 키는 자동으로 연결됩니다.
3. `--raw=1`로 캡처한 화면에서 `make_palettes.py`로 바깥용과 실내용 팔레트를 뽑아 `assets/palettes/`에 넣습니다.

## 의존 관계

독립 실행형 게임이며, 이 프로젝트를 참조하는 다른 패키지는 없습니다. 외부 의존성은 `Godot.NET.Sdk` 4.7.2뿐입니다.

## 아직 없는 것

- 직접 운전 (지금은 자동 주행만 합니다)
- 속도에 따라 움직이는 계기 바늘
- 교통 신호와 걸어 다니는 행인

## 자산 출처

- 숲의 식물·땅·바위와 내장재 텍스처: [Poly Haven](https://polyhaven.com) (CC0)
- 간판 글자: Blender에 들어 있는 Noto Sans CJK (SIL Open Font License)로 렌더링
- 차량 내부와 도심 소품: 이 저장소의 `tools/` 스크립트로 제작

## 라이선스

[MIT](LICENSE). 단, Poly Haven에서 받은 자산은 원래대로 CC0입니다.
