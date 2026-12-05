# Auto Seller Plus By Lilly

**RimWorld 1.7용 Auto Seller 확장 모드**

Auto Seller의 자동 판매 규칙을 프리셋으로 저장·불러오고, 기존 세이브와 정착지 구성 변경에 따른 창 초기화 문제를 보완합니다.

## 요구 모드

- RimWorld 1.7
- Harmony
- Auto Seller (Workshop ID: `1440321094`)

모드 로드 순서는 Auto Seller와 Harmony 뒤에 오도록 설정되어 있습니다.

## 기능

### 규칙 프리셋

Auto Seller 창의 규칙 탭에서 다음 기능을 사용할 수 있습니다.

- **규칙 저장**: 현재 선택된 규칙 구성 요소의 규칙을 이름 있는 XML 프리셋으로 저장합니다.
- **규칙 불러오기**: 저장된 프리셋을 선택해 현재 규칙 목록에 적용합니다.
- **덮어쓰기 / 추가**: 불러오기 창의 옵션을 켜면 기존 규칙을 교체하고, 끄면 기존 규칙 뒤에 규칙을 추가합니다.
- **프리셋 관리**: 저장 창에서 기존 프리셋을 덮어쓰거나 삭제할 수 있습니다.

프리셋은 다음 경로에 저장됩니다.

```text
RimWorld by Ludeon Studios/
└─ Config/
   └─ Auto Seller Plus By Lilly/
      └─ Presets/
         └─ <프리셋 이름>.xml
```

프리셋은 현재 선택한 규칙 구성 요소의 규칙을 대상으로 합니다. 다른 종류의 규칙 구성 요소에 만든 프리셋을 무조건 호환되는 것으로 간주하지 않습니다.

### 규칙 표시

- 규칙 이름 옆에 판매 수량과 구매 기준을 표시합니다.
- 판매 수량과 구매 기준에는 천 단위 구분 기호를 사용합니다.

표시 예시: `규칙 이름 ( 1,000 / 250 )`

### 정착지 설정 공유 기본값

모드 설정의 **맵 동작: 정착지 설정 공유 기본값**으로 새 게임의 기본값을 정할 수 있습니다.

- 기본값은 체크 해제입니다.
- 세이브에 이미 저장된 공유 설정은 기존 저장값이 우선합니다.
- 저장된 값이 없는 경우에만 이 모드 설정값을 초기 기본값으로 사용합니다.

### 기존 세이브 및 카테고리 데이터 보완

- 활성 모드 목록이 바뀐 세이브에서 Auto Seller 창을 다시 초기화하고, 선택한 정착지에 실제 존재하는 규칙 구성 요소만 표시합니다.
- 일부 규칙 구성 요소가 누락되어도 남아 있는 규칙 목록은 계속 표시합니다.
- 기본 거래 규칙을 보유하는 `ASMapComp`가 지도에 존재하지만 공용 규칙 유형 목록에서 빠진 경우 해당 탭을 복구합니다.
- 공용 규칙 유형 목록에서 빠진 `IRuleComp`가 지도에 실제로 남아 있으면 지도 컴포넌트 목록을 직접 조사해 탭과 기존 규칙 목록을 복구합니다.
- 사용할 수 있는 규칙 구성 요소가 하나도 없더라도 정착지 탭, 가상 규칙 탭, 툴바 및 빈 목록 영역을 유지합니다.
- 규칙 구성 요소가 전혀 없다면 기본 `ASMapComp`를 지도에 복구 생성하고 Auto Seller의 `MapGenerated` 등록 콜백을 실행해 새 규칙 작성, 가져오기, 프리셋 기능을 사용할 수 있도록 합니다. 복구가 실패해도 새 규칙 버튼은 비활성화하지 않고 클릭할 때 컴포넌트 생성을 다시 시도합니다. 저장/불러오기/가져오기는 실제 컴포넌트가 만들어지기 전까지 비활성화됩니다.
- 설정 버튼은 Auto Seller의 `ASDialog_Behaviour(Map)`를 리플렉션으로 열어 기본 `ASMapComp`가 누락된 경우에도 접근을 시도합니다.
- 사용 가능한 규칙 탭이 있으면 규칙 목록을 먼저 생성한 뒤 상단의 생성/가져오기/설정/프리셋 버튼을 그립니다.
- 누락된 규칙 구성 요소나 중복 우선순위로 인해 창 전체가 비정상 상태가 되는 상황을 방어합니다.
- Auto Seller 카테고리 선택 데이터에 남은 오래된 `ThingCategoryDef` 참조를 정리합니다.
- Auto Seller의 창 바인딩 과정에서 발생하는 `ASBindFail`에 추가 진단 로그를 남깁니다.
- Dynamic Trade Interface의 중복 창 바인딩과 선언되지 않은 `PostOpen` 훅을 방어합니다.

## 창이 비어 있거나 규칙이 표시되지 않을 때

1. 모드 버전이 1.2.10인지 확인합니다.
2. 기존 세이브에서 Auto Seller 창을 다시 열어 봅니다.
3. 화면에 `Initialising`이 표시되면 Auto Seller 필터 라이브러리의 초기화가 끝나지 않은 상태입니다.
4. 1.2.9에서는 규칙 구성 요소가 없어도 상단 툴바와 빈 목록 영역이 표시되어야 합니다. `규칙 다시 검색`을 눌러도 목록이 복구되지 않으면 `No usable rule components for settlement` 경고의 등록 유형 목록과 `ASMapComp present` 값을 확인합니다.
5. 창 그리기 오류 안내가 표시되면 `Player.log`에서 아래 로그를 확인합니다.

주요 로그 문자열:

- `[Auto Seller Plus] Auto Seller is still initializing`
- `[Auto Seller Plus] Rebuilt Auto Seller rule tabs`
- `[Auto Seller Plus] Could not rebuild rule tabs`
- `[Auto Seller Plus] Auto Seller window rendering failed`
- `ASBindFail`

다음 정보 로그는 Dynamic Trade Interface에 대한 중복 자동 바인딩을 차단했다는 뜻이며, 그 자체로 오류를 의미하지 않습니다. 같은 필드에 대해서는 한 번만 기록됩니다.

`Compatibility: disabled duplicate generic Auto Seller binding for DynamicTradeInterface...`

## 빌드

저장소 루트의 `Build.bat`를 실행합니다.

```bat
Build.bat
```

프로젝트는 `.NET 10` 타깃(`net10.0`)입니다. 빌드 결과 DLL은 다음 경로에 생성됩니다.

```text
1.7/Assemblies/AutoSellerPlusByLilly.dll
```

참조 경로는 `Source/AutoSellerPlus.csproj`에서 모드 폴더 위치를 기준으로 계산합니다. 게임 루트의 `Assembly-CSharp.dll`과 `UnityStubs.dll`, Harmony 및 Auto Seller Workshop 어셈블리를 참조합니다.

빌드 환경에 필요한 게임 및 Workshop 모드가 설치되어 있어야 합니다.

## 검증 상태

1.2.10에는 재검색 호출 인수 오류 수정과 기본 `ASMapComp` 복구 생성이 추가되어, 규칙 목록이 없어도 새 규칙을 작성할 수 있게 했습니다. 1.2.9의 빈 목록 fallback UI도 유지합니다. 다만 실제 게임에서의 빌드와 기존 세이브 실행 검증은 별도로 확인해야 합니다.
