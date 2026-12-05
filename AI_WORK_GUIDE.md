# AI_WORK_GUIDE — Auto Seller Plus By Lilly

이 문서는 다른 개발자 또는 AI가 현재 저장소 상태를 이어받을 때 사용하는 작업 가이드입니다.

## 1. 프로젝트 개요

- 저장소: `RimWorldLilly/Auto-Seller-Plus-By-Lilly`
- 게임 버전: RimWorld 1.7
- 모드 표시 이름: Auto Seller Plus By Lilly
- Package ID: `lilly.autosellerplus`
- 어셈블리: `AutoSellerPlusByLilly.dll`
- 루트 네임스페이스: `AutoSellerPlusByLilly`
- 현재 모드 버전: `1.2.11`
- 대상 프레임워크: `net10.0`
- Harmony ID: `lilly.autosellerplus`

필수 의존성은 Auto Seller(`Supes.AutoSeller.Core`)와 Harmony(`brrainz.harmony`)입니다.

## 2. 빌드 환경 및 경로 규칙

빌드 진입점은 저장소 루트의 `Build.bat`입니다.

```bat
Build.bat
```

프로젝트 파일은 `Source/AutoSellerPlus.csproj`이며 현재 설정은 다음과 같습니다.

- `TargetFramework`: `net10.0`
- 빌드 출력: `1.7/Assemblies/AutoSellerPlusByLilly.dll`
- 게임 루트: `$(MSBuildThisFileDirectory)..\..\..\`
- Workshop 루트: `$(GameRoot)..\..\workshop\content\294100\`

참조 어셈블리:

| 어셈블리 | 경로 기준 |
|---|---|
| Assembly-CSharp | 게임 루트의 `Assembly-CSharp.dll` |
| UnityStubs | 게임 루트의 `UnityStubs.dll` |
| 0Harmony | Workshop `2009463077/1.7/Assemblies/0Harmony.dll` |
| RWAutoSell | Workshop `1440321094/1.7/Assemblies/RWAutoSell.dll` |
| RWASFilterLib | Workshop `1440321094/1.7/Assemblies/RWASFilterLib.dll` |
| RWASWidgets | Workshop `1440321094/1.7/Assemblies/RWASWidgets.dll` |

**경로 관련 주의 사항**

- 드라이브 문자나 사용자 PC의 절대 경로를 소스와 빌드 스크립트에 하드코딩하지 않습니다.
- RimWorld 1.7의 `Assembly-CSharp.dll`은 게임 루트에 있습니다. `RimWorldWin64_Data/Managed`를 기준으로 참조하지 않습니다.
- 이 프로젝트는 `UnityEngine.CoreModule.dll`을 참조하지 않습니다.
- 새 참조가 필요하면 실제 RimWorld 1.7 또는 의존 모드의 설치 파일을 확인하고 추가합니다.
- 빌드 성공 여부를 확인하지 않았다면 성공했다고 기록하지 않습니다.

## 3. 현재 파일 구성 및 책임

| 파일 | 역할 |
|---|---|
| `Source/AutoSellerPlus.cs` | 모드 진입점, Harmony 패치 등록, 규칙 프리셋 저장/불러오기 UI, 규칙 이름 및 수량 표시 |
| `Source/AutoSellerPlusRecovery.cs` | 설정 저장/표시, Auto Seller 정착지/규칙 탭 복구, 창 그리기 안전 처리 |
| `Source/AutoSellerPlusDiagnostics.cs` | Auto Seller가 `ASBindFail`을 기록할 때 상세 리플렉션/어셈블리 진단 |
| `Source/AutoSellerPlusDynamicTradeBindingFix.cs` | Dynamic Trade Interface 중복 창 바인딩 및 누락된 PostOpen 타깃 방어 |
| `Source/RWAutoSellCategoryCleanup.cs` | 저장 데이터와 카테고리 선택 UI의 오래된 ThingCategoryDef 참조 정리 |
| `Source/AutoSellerPlus.csproj` | .NET 타깃 및 RimWorld/Workshop 참조 |
| `Build.bat` | 상대 경로 기반 빌드 실행 |
| `About/About.xml` | 패키지 메타데이터 및 모드 버전 |
| `CHANGELOG.txt` | 버전별 변경 내역 |

언어 파일은 `Languages/`와 `1.7/Languages/`에 각각 있으며, 영어와 한국어 번역을 함께 유지합니다.

## 4. 기능 동작

### 4.1 규칙 프리셋

- 저장 데이터 형식은 RimWorld Scribe XML입니다.
- 프리셋 루트 노드는 `AutoSellerPlusPreset`입니다.
- 내부 `preset` 객체의 `rules` 컬렉션에 `ASRule` 항목을 저장합니다.
- 저장 위치는 `GenFilePaths.ConfigFolderPath/Auto Seller Plus By Lilly/Presets`입니다.
- 프리셋 파일은 `.xml` 확장자를 사용합니다.
- 불러올 때 기존 규칙을 교체하거나 추가할 수 있습니다.
- 교체/추가 중 예외가 발생하면 기존 규칙을 복원하거나 새로 추가된 항목을 제거하도록 처리합니다.
- 규칙을 불러온 뒤 `ASLibMod.GuiRefresh`를 `true`로 설정하여 UI가 갱신되도록 합니다.

### 4.2 규칙 행 표시

`AutoSellerPlusRuleRowLabelPatch`가 `RuleRowUI.DrawRow`의 `object.ToString()` 호출을 표시용 메서드로 바꿉니다. `ASRule`인 경우 기존 문자열 뒤에 판매 수량과 구매 기준을 천 단위 구분 기호와 함께 표시합니다.

### 4.3 정착지 설정 공유 기본값

`AutoSellerPlusSettings.DefaultShareSettlementSettings`는 모드 설정에 저장됩니다. `ASGameComp(Game)` 생성 후 기본값을 적용합니다. 기존 세이브의 `sharedcomp` 저장값은 Auto Seller의 Scribe 로딩으로 읽혀야 하므로 기본값은 저장값이 없는 경우를 위한 fallback입니다.

### 4.4 카테고리 정리

`RWAutoSellCategoryCleanupPatch`는 Auto Seller 어셈블리 내 특정 설정/선택 UI 경로를 대상으로 오래된 카테고리 참조를 정리합니다. 모든 Auto Seller 규칙이나 프리셋을 임의로 삭제하는 패치가 아닙니다. `ThingCategoryDef` 컬렉션 또는 카테고리 이름 컬렉션 중 이름과 요소 형식이 조건에 맞는 목록만 검사합니다.

## 5. 기존 세이브의 Auto Seller 창 복구

이번 빈 창 문제의 핵심 대상은 `RWAutoSell.MainTabWindow_AutoSell`입니다.

원본 구현의 동작:

- `InitDia()`에서 정착지 탭과 규칙 유형 탭을 생성합니다.
- 원본은 `Find.CurrentMap`에서 모든 기본 규칙 유형의 구성 요소를 바로 가져오며, 구성 요소가 누락되거나 우선순위가 중복된 경우 실패할 수 있습니다.
- `RefreshCurrent()`는 선택 정착지 변경 시 목록을 갱신합니다.
- `ChangeList()`는 현재 정착지와 현재 규칙 유형으로 `ASMainTabList`를 생성합니다.
- `DoWindowContents()`는 정착지/규칙 탭, 상단 버튼, 규칙 목록을 그립니다.

Auto Seller Plus의 복구 패치:

| 패치 클래스 | 대상 | 책임 |
|---|---|---|
| `AutoSellerPlusSafeAutoSellInitializationPatch` | `InitDia` | 정착지 탭을 안전하게 만들고 선택 정착지를 설정 |
| `AutoSellerPlusSettlementRuleTabsPatch` | `RefreshCurrent` | 선택한 정착지에 실제 존재하는 규칙 구성 요소만 탭으로 생성 |
| `AutoSellerPlusSafeChangeListPatch` | `ChangeList` | 현재 선택 지도 기준 규칙 유형 목록으로 목록을 만들고 누락된 구성 요소를 생성자에 전달하지 않음 |
| `AutoSellerPlusSafeTopButtonBarPatch` | `TopButtonBar` | 복구된 규칙 유형 목록으로 생성/가져오기/설정/추가 창 버튼을 안전하게 표시 |
| `AutoSellerPlusSafeWindowContentsPatch` | `DoWindowContents` | 사용 가능한 탭을 그리고 목록을 상단 버튼보다 먼저 생성; 예외 시 안내와 로그 표시 |
| `AutoSellerPlusSafeDoTabPatch` | `DoTab` | null 목록을 그리지 않도록 방어 |

규칙 탭의 `ASTab.Index`는 `AutoSellerPlusWindowAccess.GetRuleTypes(map)`가 반환하는 정규화된 유형 목록의 인덱스입니다. 이 목록은 `ASLibMod.GetBaseRules`를 중복 제거한 뒤, RimWorld 1.7의 공개 `Map.components` 목록을 `OfType<IRuleComp>()`로 직접 열거해 실제 지도에 남아 있는 모든 규칙 구성 요소 유형을 추가합니다. 이로써 공유 규칙 등록 목록이 비어 있거나 일부 항목이 빠져도 실제 지도 구성 요소에 연결된 규칙 탭을 복구합니다. 이후에도 `ASMapComp`가 존재하지만 누락된 경우 마지막 fallback으로 추가합니다. 탭 정렬은 `Priority`와 정규화된 목록 인덱스를 사용하므로 우선순위가 중복되어도 정렬 목록 키 충돌이 발생하지 않습니다.

`ASMapComp`는 Auto Seller 기본 정착지 거래 규칙과 맵 동작 설정(`OptionName`, `OptionsWindow`)을 제공하는 지도 구성 요소입니다. 따라서 일부 확장 규칙 구성 요소가 사라져도 `ASMapComp`가 있으면 기본 거래 탭과 설정 버튼을 유지해야 합니다.

정착지를 바꾸면 해당 정착지의 구성 요소를 다시 검색합니다. 다른 정착지에만 있는 규칙 유형은 현재 정착지 탭에 표시하지 않지만, 현재 지도에 남아 있는 다른 규칙 유형은 계속 표시합니다.

창 그리기 예외는 다음 로그 접두어로 확인합니다.

`[Auto Seller Plus] Auto Seller window rendering failed:`

초기화가 끝나지 않았으면 다음 경고가 한 번 기록되고 화면에 `Initialising`이 표시됩니다.

`[Auto Seller Plus] Auto Seller is still initializing.`

특정 정착지에 구성 요소가 없으면 다음 로그를 확인합니다.

`[Auto Seller Plus] Rebuilt Auto Seller rule tabs for settlement tile ...: <count>/<total> available registered components. Types: ...`

탭 개수가 0이면 로그에 출력된 등록 유형과 `ASMapComp present` 값을 함께 확인합니다. 기존 규칙이 저장된 세이브에서 `ASMapComp present: true`인데 탭 수가 0이면 복구 코드가 놓친 유형/인덱스 문제가 있는 것이므로, 저장된 규칙을 초기화하거나 삭제하지 말고 로그와 `Map.GetComponent` 결과를 먼저 조사합니다. `ASMapComp present: false`라면 선택 지도의 맵 구성 요소 또는 세이브 로딩 상태를 조사합니다.

### 5.1 규칙 구성 요소가 전혀 없는 정착지의 fallback UI (1.2.9)

1.2.8까지는 규칙 탭을 하나도 만들지 못했을 때 빈 `RuleTypeBar`를 만들고, `DoWindowContents`가 `CurrentIndex == -1`을 확인하면 바로 종료했습니다. 그 결과 정착지 설정/상단 버튼/목록 영역까지 함께 사라져 '현재 정착지에 사용할 수 있는 자동 규칙이 없습니다.'만 표시됐습니다.

1.2.9에서는 이 조기 종료 흐름을 제거했습니다. 1.2.10에서는 수동 재검색이 `RefreshCurrent`를 인수 없이 리플렉션 호출해 발생하던 `TargetParameterCountException`을 제거하고, 복구 함수 `AutoSellerPlusSettlementRuleTabsPatch.Rebuild`를 직접 호출하도록 변경했습니다.

- `CreateFallbackRuleTypeBar()`가 예약 값 `int.MaxValue`를 사용하는 가상 규칙 탭을 생성하고 선택합니다.
- `DoWindowContents`는 Auto Seller 초기화 플래그와 `waitinit`에 관계없이 정착지 탭, 규칙 탭, 툴바, 목록 영역을 계속 렌더링합니다.
- 활성 `IRuleComp`가 없으면 `ASMapComp`를 자동 생성합니다. 생성에 성공하면 규칙 생성/저장/불러오기/가져오기 버튼을 정상 활성화합니다. 생성이 실패해도 새 규칙 버튼은 클릭 가능하며 컴포넌트 생성 및 편집 창 열기를 다시 시도합니다. 저장/불러오기/가져오기는 대상 컴포넌트가 없는 경우에만 비활성화됩니다.
- 정착지 설정 버튼은 `ASDialog_Behaviour(Map)`를 리플렉션으로 생성하여 열도록 시도합니다.
- `규칙 다시 검색` 버튼은 원본 `RefreshCurrent`를 리플렉션으로 호출하지 않고 `AutoSellerPlusSettlementRuleTabsPatch.Rebuild`를 직접 호출합니다.
- 지도에 `ASMapComp`가 없고 다른 `IRuleComp`도 없으면 `EnsureDefaultRuleComponent`가 `ASMapComp(Map)` 생성자를 리플렉션으로 호출해 인스턴스를 `map.components`에 추가하고, `MapGenerated()` 콜백을 실행합니다. 이후 규칙 생성/가져오기/프리셋 버튼은 생성된 컴포넌트를 대상으로 활성화됩니다.
- 규칙 구성 요소가 없으면 목록 영역은 안내 문구로 덮지 않고 빈 영역으로 남습니다.
- 복구 실패 로그 접두어는 `[Auto Seller Plus] Auto Seller fallback UI rendering failed`입니다.

중요: 이 UI 복구는 존재하지 않는 규칙 구성 요소나 저장 데이터를 임의로 생성하지 않습니다. 기존 저장 규칙이 실제로 어느 Scribe 노드에 저장되었는지는 런타임 컴포넌트/세이브 구조를 별도로 진단해야 합니다.

## 6. Auto Seller 창 바인딩 및 Dynamic Trade Interface

Auto Seller는 거래 창을 리플렉션으로 검색하여 `WindowFieldContainer` 항목을 생성합니다. Dynamic Trade Interface 창은 Auto Seller의 `KnownModbinds()`에서도 별도로 등록됩니다.

따라서 `Window_DynamicTrade`의 `List<Tradeable>` 필드를 일반 자동 검색이 발견하면 일반 등록과 전용 등록이 중복될 수 있습니다.

`AutoSellerPlusDynamicTradeBindingFix`는 필드가 실제로 검출된 일반 등록 항목의 `WhiteListed`를 비활성화합니다. `FieldInfo == null`인 Auto Seller의 전용 등록 항목은 변경하지 않습니다. 그 외 일반 검출 창에 선언된 공개 `PostOpen` 재정의가 없으면 `dopostopen` 훅을 끕니다.

다음 정보 로그는 의도된 중복 차단 동작을 알립니다. 같은 필드에 대해서는 한 번만 기록되며, 규칙 목록 복구 여부와는 관계가 없습니다.

`Compatibility: disabled duplicate generic Auto Seller binding for DynamicTradeInterface...`

## 7. ASBindFail 진단

Auto Seller 필터 라이브러리가 `Log.Message("ASBindFail")`을 기록할 때 `AutoSellerPlusASBindFailDiagnostics`가 한 번 상세 로그를 남깁니다.

보고서에는 다음 정보가 포함됩니다.

- 게임 틱, 스레드 ID, 런타임 버전 및 호출 스택
- Auto Seller의 `ASMod.loaded`, 바인딩 템플릿, 활성 whitelist
- RWASFilterLib의 필드와 Thread/Bind 관련 메서드
- 로드된 거래 창 후보와 `List<Tradeable>` 필드
- 어셈블리의 ReflectionTypeLoadException 로더 오류

이 진단 코드는 원래 라이브러리에서 감춰진 원인을 찾기 위한 보조 정보입니다. `ASBindFail` 메시지만으로 실제 실패 원인을 확정하지 않습니다.

## 8. 현재 알려진 상태

- 현재 메타데이터 버전은 1.2.9입니다.
- 1.2.7에는 선택 정착지별 규칙 탭 재구성, 그리기 중 목록 복구, 렌더링 예외 안내 및 초기화 상태 로그가 포함됩니다.
- 1.2.8에는 `ASMapComp` 기본 거래 탭 fallback, 부분 규칙 누락 시 남은 목록/상단 버튼 유지, 목록 생성 후 상단 버튼 그리기, 등록 유형 진단이 포함됩니다.
- 1.2.9에는 규칙 구성 요소가 전혀 없을 때도 정착지/가상 규칙 탭, 툴바, 빈 목록 영역, 설정 열기 시도 및 수동 재검색 버튼을 유지하는 fallback UI가 포함됩니다.
- 1.2.10에는 재검색 매개변수 오류 수정과 기본 `ASMapComp` 생성/등록, 새 규칙 작성 버튼 활성화가 포함됩니다.
- Dynamic Trade Interface의 중복 일반 등록을 차단하는 경고가 기록된 것은 수정 코드가 해당 일반 등록 항목을 발견했다는 뜻입니다. Auto Seller 초기화 전체 성공을 증명하지는 않습니다.
- 이 저장소 변경 내용은 실제 사용자의 로컬 RimWorld 환경에서 빌드·실행 검증되었다고 확인되지 않았습니다. 다음 작업자는 반드시 빌드와 런타임 테스트 결과를 따로 기록해야 합니다.

## 9. 검증 체크리스트

### 빌드

- [ ] 저장소 루트에서 `Build.bat` 실행
- [ ] 빌드 오류가 없는지 확인
- [ ] `1.7/Assemblies/AutoSellerPlusByLilly.dll` 생성 및 갱신 확인

### 기존 세이브의 창 표시

- [ ] 모드 목록을 변경하기 전 생성한 세이브 로드
- [ ] Auto Seller 창 열기
- [ ] 정착지 탭이 표시되는지 확인
- [ ] 선택 정착지의 실제 규칙 유형만 표시되는지 확인
- [ ] 규칙 행과 상단 버튼이 나타나는지 확인
- [ ] 정착지를 여러 개 선택하며 탭/목록이 매번 교체되는지 확인
- [ ] 다른 정착지에만 있는 구성 요소가 현재 정착지 탭에 잘못 남지 않는지 확인

### 프리셋과 설정

- [ ] 현재 규칙 프리셋 저장
- [ ] 저장된 프리셋 덮어쓰기 및 삭제
- [ ] 기존 규칙 추가 모드로 불러오기
- [ ] 기존 규칙 교체 모드로 불러오기
- [ ] 정착지 설정 공유 기본값 저장 및 새 게임 적용 확인
- [ ] 기존 세이브에 저장된 공유 값이 모드 설정 기본값보다 우선하는지 확인

### 호환성 및 데이터 정리

- [ ] Dynamic Trade Interface 사용 시 Auto Seller 바인딩 초기화 확인
- [ ] `ASBindFail` 발생 여부 및 상세 진단 로그 확인
- [ ] 제거된 모드가 제공하던 카테고리 참조가 카테고리 선택 UI에서 정리되는지 확인

## 10. 작업 규칙

- 변경 전에 해당 코드와 호출 흐름을 실제 저장소 소스에서 확인합니다.
- Auto Seller의 리플렉션 대상 멤버명 또는 시그니처를 바꾸지 말고, 의존 모드의 실제 어셈블리/소스를 확인한 뒤 호환 패치를 수정합니다.
- 사용자가 제공하지 않은 게임 빌드 결과나 런타임 테스트 성공을 주장하지 않습니다.
- 모드 버전 변경 시 `About/About.xml`, `CHANGELOG.txt`, 이 문서와 사용자 문서의 버전 표기를 함께 확인합니다.
- 한국어와 영어 번역은 `Languages/`와 `1.7/Languages/` 양쪽에 동기화합니다.
- 경로는 상대 경로를 유지하며 사용자별 절대 경로를 추가하지 않습니다.
