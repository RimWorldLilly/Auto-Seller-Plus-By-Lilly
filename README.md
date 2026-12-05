# Auto Seller Plus By Lilly

**RimWorld 1.7용 Auto Seller 확장 모드 · 현재 버전 1.2.16**

Auto Seller의 규칙 프리셋 관리, 규칙 행의 판매/구매 기준 표시, 기존 세이브에서 정착지 규칙 UI 복구 및 거래 창 바인딩 호환 처리를 제공합니다.

## 요구 모드 및 빌드

- RimWorld 1.7
- Harmony (Workshop ID: `2009463077`)
- Auto Seller (Workshop ID: `1440321094`)

모드 로드 순서는 Auto Seller와 Harmony 이후입니다. 프로젝트는 `net10.0`을 대상으로 하며 저장소 루트의 `Build.bat`으로 빌드합니다.

```bat
Build.bat
```

빌드 출력은 `1.7/Assemblies/AutoSellerPlusByLilly.dll`입니다. 참조 DLL은 `Source/AutoSellerPlus.csproj`에서 게임/Workshop 폴더 상대 경로로 찾습니다.

## 주요 기능

### 규칙 프리셋

Auto Seller 창에서 현재 선택한 규칙 구성 요소의 규칙을 프리셋으로 저장하고 다시 불러올 수 있습니다.

- 규칙 저장 대화상자에서 새 이름으로 저장하거나 기존 프리셋 덮어쓰기 및 삭제
- 규칙 불러오기 대화상자에서 기존 규칙 교체 또는 기존 규칙 뒤에 추가
- 불러오기 목록은 프리셋 이름과 수정 날짜를 텍스트로 표시하고, 불러오기/삭제를 별도 버튼으로 제공
- 저장/불러오기 대화상자의 창 크기와 프리셋 목록 배치 통일
- 프리셋은 XML/Scribe 형식으로 저장
- 불러오기 중 실패하면 기존 목록을 복원하거나 추가된 항목을 제거하도록 롤백

저장 위치:

```text
GenFilePaths.ConfigFolderPath/
└─ Auto Seller Plus By Lilly/
   └─ Presets/
      └─ <프리셋 이름>.xml
```

프리셋은 저장 당시 선택한 규칙 구성 요소의 `ASRule` 목록을 대상으로 합니다. 다른 유형의 규칙 구성 요소 사이에서 프리셋 호환성을 보장하지 않습니다.

### 규칙 행 표시

규칙 이름 뒤에 판매 수량과 구매 기준을 천 단위 구분 기호로 표시합니다.

예: `규칙 이름 ( 1,000 / 250 )`

### 맵 동작 기본값

모드 옵션의 **맵 동작: 정착지 설정 공유 기본값** 영역에서 Auto Seller의 실제 맵 동작 설정 11개와 정착지 설정 공유 기본값을 지정합니다.

실제 저장 대상은 `RWAutoSell.ASMapComp`가 아니라 `RWAutoSell.ASMapSettingComp`입니다. `ASMapComp.MSettings` 속성이 현재 `ASGameComp.sharedcomp` 상태를 확인해 전역 공유 설정(`Globalsettings`) 또는 해당 지도의 개별 설정(`MapSettings`)을 반환합니다. 모드 옵션은 이 속성을 통해 값을 읽고 씁니다.

| 모드 옵션 | 실제 필드 | 기본값 |
|---|---|---:|
| 스택 단위 판매 동작 개선 | `ASStackBeh` | 켬 |
| AI에 위임 | `ASAITog` | 끔 |
| AI 거래 가치가 0일 때 알림 | `NotifyZeroTrades` | 끔 |
| AI 거래 알림 | `NotifyTrades` | 켬 |
| 개별 거래 허용 | `ASPartTrade` | 켬 |
| 사용 불가 물품 포함 | `IncludeUnavalible` | 끔 |
| 장착 물품 포함 | `IncEquip` | 끔 |
| 소지품 포함 | `IncInv` | 끔 |
| 대체 쇼핑 목록 동작 | `CustomShopping` | 끔 |
| 거래 후 수량 검사 | `FractionCheck` | 끔 |
| 공유 규칙 세트 | `ASGameComp.sharedcomp` | 끔 |
| 반복 횟수 | `Repitition` | 1 |

- 화면 순서는 Auto Seller 원본 거래 동작 창과 동일하게 `거래 후 수량 검사 → 공유 규칙 세트 → 반복 횟수`로 배치합니다. 공유 규칙 세트는 `ASGameComp.sharedcomp` 기본값을 제어합니다.
- 메인 설명은 설정 섹션의 가장 위에 표시합니다.
- 반복 횟수는 Auto Seller 원본 UI와 동일하게 1~5로 제한하는 숫자 입력이며, 나머지는 체크박스로 설정합니다.
- 필드 탐색은 이름 추측이 아니라 `typeof(ASMapSettingComp).GetField(정확한 필드명)`을 사용합니다.
- 설정 화면에서 저장한 기본값은 새로 생성되는 `ASMapComp`의 `MSettings`에 적용됩니다. 공유 모드이면 전역 설정에, 개별 모드이면 지도별 설정에 적용됩니다.
- 기존 세이브에 저장된 값은 Auto Seller의 Scribe 로딩으로 복원되어 모드 옵션 기본값이 덮어쓰지 않아야 합니다.
- `Prefered`, `WardenSet`, `HasPermits`는 협상자 목록의 폰 상태 표시용 라벨이지 `ASMapSettingComp`의 설정 필드가 아닙니다. `SelectedNegogiators`는 폰 ThingID 목록이므로 위 11개 공통 기본값과 분리해 유지합니다.

기준 코드: `RimWorldLilly/AutoSell` 저장소의 `RWAutoSell/ASMapComp.cs`, `ASMapSettingComp.cs`, `ASDialog_Behaviour.cs`.

### 기존 세이브의 규칙 UI 복구

활성 모드 목록 변경 등으로 Auto Seller의 규칙 유형 등록 목록이 저장된 지도 구성 요소와 일치하지 않을 때 다음 복구를 시도합니다.

- Auto Seller의 공용 규칙 유형 목록과 지도 `Map.components`를 함께 확인해 실제 지도에 남아 있는 `IRuleComp`를 찾습니다.
- 선택 정착지에 존재하는 규칙 구성 요소만 탭으로 구성하고, 우선순위가 같아도 안정적으로 정렬합니다.
- 규칙 목록을 상단 버튼보다 먼저 만들어 첫 화면부터 프리셋 버튼이 그려지도록 합니다.
- 규칙 구성 요소를 찾지 못하더라도 정착지 탭, 가상 규칙 탭, 툴바와 빈 목록 영역을 유지합니다.
- 지도에 `ASMapComp`가 없고 규칙 구성 요소도 없다면 기본 `ASMapComp` 생성을 시도하고 `MapGenerated()` 등록 콜백을 실행합니다.
- 컴포넌트 복구에 성공하면 새 규칙 생성, 가져오기, 프리셋 기능을 사용할 수 있도록 규칙 탭을 다시 구성합니다.
- 컴포넌트 생성이 실패해도 새 규칙 버튼은 클릭할 수 있으며, 클릭 시 생성을 다시 시도합니다. 실제 컴포넌트가 없으면 저장/불러오기/가져오기는 사용할 수 없습니다.
- 정착지 설정 창은 `ASDialog_Behaviour(Map)`를 리플렉션으로 찾아 열도록 시도합니다.

**중요한 데이터 주의사항:** 새 `ASMapComp`를 생성했다는 로그가 나오면 해당 지도에 새 빈 규칙 구성 요소를 만든 것입니다. 다른 저장 위치에 남아 있는 과거 규칙 데이터를 자동으로 찾아 이 새 구성 요소로 옮기는 작업은 아닙니다. 이 로그가 발생한 기존 세이브는 별도 백업을 보관하고 규칙 내용을 확인하세요.

### Auto Seller 호환 및 데이터 정리

- Dynamic Trade Interface 창의 중복 일반 바인딩을 차단하고 Auto Seller의 전용 `KnownModbinds` 바인딩은 유지합니다.
- 일반 검색된 거래 창에 선언된 공개 `PostOpen` 재정의가 없으면 해당 `PostOpen` 훅을 비활성화합니다.
- Auto Seller가 `ASBindFail`을 기록할 때 원인 조사용 리플렉션/어셈블리 진단 정보를 추가로 남깁니다.
- Auto Seller 카테고리 선택 UI와 설정 데이터에서 현재 DefDatabase에 없는 오래된 `ThingCategoryDef` 참조를 정리합니다.

## 문제 해결

### 규칙 탭이나 목록이 비어 있음

1. 모드 버전이 `1.2.13`인지, 새 DLL이 `1.7/Assemblies/AutoSellerPlusByLilly.dll`에 복사되었는지 확인합니다.
2. Auto Seller 창에서 `규칙 다시 검색`을 눌러 현재 지도의 규칙 구성 요소를 다시 검색합니다.
3. `Recovered rule component` 로그는 공용 등록 목록에는 없었지만 지도에 실제로 남아 있던 규칙 구성 요소를 찾았다는 뜻입니다.
4. `Created an empty built-in ASMapComp` 로그는 기본 컴포넌트를 새로 만든 것입니다. 이 경우 기존 규칙이 자동 복구되었다고 간주하지 말고 세이브 백업과 규칙 저장 위치를 확인합니다.
5. `Could not create a fallback ASMapComp`가 나오면 새 규칙을 만들 수 있는 컴포넌트 생성 자체가 실패한 것이므로 전체 예외를 확인합니다.

### 확인할 로그

| 로그 문구 | 의미 |
|---|---|
| `Rebuilt Auto Seller rule tabs` | 선택 정착지의 규칙 탭 재구성 결과 |
| `Recovered rule component` | 지도 구성 요소 목록에서 누락된 `IRuleComp`를 발견 |
| `Created an empty built-in ASMapComp` | 기본 규칙 구성 요소를 새로 생성 |
| `Rule-tab rebuild failed` | 규칙 탭 재구성 중 예외 |
| `Auto Seller fallback UI rendering failed` | 복구 UI 그리기 중 예외 |
| `Could not create a fallback ASMapComp` | 기본 규칙 구성 요소 생성 실패 |
| `ASBindFail` | Auto Seller 바인딩 진단 대상 메시지 |

`Compatibility: disabled duplicate generic Auto Seller binding for DynamicTradeInterface...`는 중복 자동 바인딩을 차단했다는 정상 정보 로그입니다. 규칙 목록이 비는 원인을 나타내는 오류 로그가 아닙니다.

## 검증 상태

저장소 문서와 소스는 `1.2.13` 기준으로 맞춰져 있습니다. 이 변경 작업에서는 사용자의 로컬 RimWorld 설치본으로 빌드하거나 게임 안에서 세이브를 실행해 검증하지 않았습니다. 빌드 성공과 런타임 복구 성공은 별도로 확인해야 합니다.

## 개발 문서

- `AI_WORK_GUIDE.md`: 파일 구조, 패치 책임, 복구 절차, 로그 및 테스트 체크리스트
- `CHANGELOG.txt`: 버전별 변경 사항
