# AI_WORK_GUIDE — Auto Seller Plus By Lilly

이 문서는 다른 개발자 또는 AI가 현재 저장소를 이어받아 수정할 때 사용하는 기술 인수인계 문서입니다. 설명은 저장소 소스 기준이며, 로컬 게임에서 실행 검증하지 않은 동작은 검증 완료로 취급하지 않습니다.

## 1. 프로젝트 정보

- 저장소: `RimWorldLilly/Auto-Seller-Plus-By-Lilly`
- 게임: RimWorld 1.7
- 현재 모드 버전: `1.2.17`
- 표시 이름: `Auto Seller Plus By Lilly`
- Package ID: `lilly.autosellerplus`
- 어셈블리: `AutoSellerPlusByLilly.dll`
- 루트 네임스페이스: `AutoSellerPlusByLilly`
- Target Framework: `net10.0`
- Harmony ID: `lilly.autosellerplus`
- 주요 의존성: Harmony(`brrainz.harmony`), Auto Seller(`Supes.AutoSeller.Core`, Workshop ID `1440321094`)

## 2. 빌드와 참조 경로

저장소 루트에서 다음 명령을 실행합니다.

```bat
Build.bat
```

- 프로젝트: `Source/AutoSellerPlus.csproj`
- 출력: `1.7/Assemblies/AutoSellerPlusByLilly.dll`
- TargetFramework: `net10.0`
- GameRoot: `$(MSBuildThisFileDirectory)..\..\..\`
- WorkshopRoot: `$(GameRoot)..\..\workshop\content\294100\`

참조:

| 어셈블리 | 경로 |
|---|---|
| `Assembly-CSharp.dll` | 게임 루트 |
| `UnityStubs.dll` | 게임 루트 |
| `0Harmony.dll` | Workshop `2009463077/1.7/Assemblies/` |
| `RWAutoSell.dll` | Workshop `1440321094/1.7/Assemblies/` |
| `RWASFilterLib.dll` | Workshop `1440321094/1.7/Assemblies/` |
| `RWASWidgets.dll` | Workshop `1440321094/1.7/Assemblies/` |

경로 규칙:

- 사용자 PC의 드라이브 문자나 절대 경로를 소스 및 빌드 스크립트에 추가하지 않습니다.
- RimWorld 1.7의 `Assembly-CSharp.dll`은 게임 루트에 있습니다. `RimWorldWin64_Data/Managed` 경로를 사용하지 않습니다.
- 이 프로젝트에는 `UnityEngine.CoreModule.dll` 참조를 추가하지 않습니다.
- 새 API를 사용하기 전에 실제 게임/Workshop DLL 또는 `RimWorldLib` 소스를 확인합니다.
- 소스에서 컴파일 가능해 보이는 것과 실제 로컬 빌드 성공을 구분합니다.

## 3. 파일 구조와 역할

| 파일 | 역할 |
|---|---|
| `Source/AutoSellerPlus.cs` | Mod 진입점, Harmony 등록, 프리셋 저장/불러오기, 규칙 행 라벨 Transpiler |
| `Source/AutoSellerPlusRecovery.cs` | 모드 설정 저장/표시, Auto Seller 창 및 규칙 탭 복구, fallback `ASMapComp`, 설정/가져오기 대화상자 리플렉션 |
| `Source/AutoSellerPlusDynamicTradeBindingFix.cs` | Dynamic Trade Interface 중복 일반 바인딩 차단 및 `PostOpen` 훅 방어 |
| `Source/AutoSellerPlusDiagnostics.cs` | Auto Seller `ASBindFail` 발생 시 리플렉션 및 어셈블리 진단 |
| `Source/RWAutoSellCategoryCleanup.cs` | Auto Seller 카테고리 선택 UI/설정의 오래된 `ThingCategoryDef` 참조 정리 |
| `Source/AutoSellerPlus.csproj` | .NET 타깃과 RimWorld/Workshop 참조 |
| `Build.bat` | 상대 경로 기반 빌드 진입점 |
| `About/About.xml` | 패키지 메타데이터와 모드 버전 |
| `CHANGELOG.txt` | 버전별 변경 사항 |
| `README.md` | 사용자용 기능/설치/문제 해결 문서 |

번역은 `Languages/English/Keyed/AutoSellerPlus.xml`, `Languages/Korean/Keyed/AutoSellerPlus.xml` 및 `1.7/Languages/` 아래의 동일 파일을 함께 유지합니다.

## 4. 기능 세부 사항

### 4.1 프리셋 저장 형식과 트랜잭션

- 타입: `RulePreset : IExposable`
- Scribe 루트: `AutoSellerPlusPreset`
- 객체 키: `preset`
- 규칙 컬렉션 키: `rules`
- 저장 경로: `GenFilePaths.ConfigFolderPath/Auto Seller Plus By Lilly/Presets/<name>.xml`
- `TryGetPresetPath`는 빈 이름, `.`/`..`, 파일명 금지 문자 및 경로 구분자를 차단합니다.
- 저장은 임시 `.tmp` 파일에 Scribe로 쓴 뒤 최종 파일로 이동합니다.
- 불러오기는 대상 `IRuleComp`의 기존 규칙을 스냅샷으로 저장합니다. 교체 모드에서 오류가 나면 기존 규칙을 복원하고, 추가 모드에서 오류가 나면 추가된 항목만 제거합니다.
- 불러오기 성공 후 `ASLibMod.GuiRefresh = true`로 UI를 갱신합니다.
- 프리셋은 특정 `IRuleComp`에 붙어 있는 `ASRule` 컬렉션이므로 규칙 구성 요소 종류 간 호환성을 보장하지 않습니다.
- 저장/불러오기 대화상자는 모두 `680×560`을 초기 크기로 사용합니다. 이름 입력/교체 옵션 행은 `y=32`, `저장된 프리셋` 제목은 `y=72`, 목록은 `y=102`부터 시작하며 목록 높이는 `inRect.height - 150`입니다.
- 두 창의 목록 행 높이는 `42px`입니다. 프리셋 이름과 `yyyy-MM-dd HH:mm` 형식의 수정 날짜는 텍스트로 표시합니다. 저장 창은 덮어쓰기/삭제 버튼, 불러오기 창은 불러오기/삭제 버튼을 각각 행 오른쪽에 둡니다.
- 불러오기 창의 삭제는 확인 대화상자를 거친 뒤 파일을 제거하고 목록을 다시 읽습니다. 불러오기 버튼만 규칙을 적용하며 성공한 경우 창을 닫습니다. 기존 규칙 교체/추가 체크박스와 하단 취소 버튼은 유지합니다.
- `RulePresetLoadDialog.DoWindowContents()` 안에는 화면 렌더링만 두고, `RefreshPresetFiles()`와 `DeletePreset()`은 반드시 메서드 종료 중괄호 뒤의 클래스 멤버로 선언합니다. 메서드 선언이 렌더링 메서드 내부에 들어가지 않도록 주의합니다.

### 4.2 11개 맵 동작 기본값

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
| 공유 규칙 세트 | `ASGameComp.sharedcomp` | 모드 옵션 기본값 |
| 반복 횟수 | `Repitition` | 1 |

- 표시 순서는 원본 `ASDialog_Behaviour.DoWindowContents` 기준입니다. `PostFractionCheck` 다음에 `ASGameComp.sharedcomp`의 공유 규칙 세트를 표시하고, 그 다음에 `Repitition`을 표시합니다.
- 메인 설명은 설정 섹션 가장 위에 배치합니다.
- 반복 횟수는 Auto Seller 원본 UI와 동일하게 1~5로 제한하는 숫자 입력이며, 나머지는 체크박스로 설정합니다.
- 필드 탐색은 이름 추측이 아니라 `typeof(ASMapSettingComp).GetField(정확한 필드명)`을 사용합니다.
- 설정 화면에서 저장한 기본값은 새로 생성되는 `ASMapComp`의 `MSettings`에 적용됩니다. 공유 모드이면 전역 설정에, 개별 모드이면 지도별 설정에 적용됩니다.
- 기존 세이브에 저장된 값은 Auto Seller의 Scribe 로딩으로 복원되어 모드 옵션 기본값이 덮어쓰지 않아야 합니다.
- `Prefered`, `WardenSet`, `HasPermits`는 협상자 목록의 폰 상태 표시용 라벨이지 `ASMapSettingComp`의 설정 필드가 아닙니다. `SelectedNegogiators`는 폰 ThingID 목록이므로 위 11개 공통 기본값과 분리해 유지합니다.

기준 코드: `RimWorldLilly/AutoSell` 저장소의 `RWAutoSell/ASMapComp.cs`, `ASMapSettingComp.cs`, `ASDialog_Behaviour.cs`.

### 4.3 규칙 행 라벨

`AutoSellerPlusRuleRowLabelPatch`는 `RuleRowUI.DrawRow`의 `object.ToString()` 호출을 `GetRuleDisplayLabel`로 바꿉니다. 대상이 `ASRule`이면 원래 이름 뒤에 `SellCount`와 `BuyPoint`를 `N0`/InvariantCulture 형식으로 추가합니다.

### 4.4 정착지 설정 공유 기본값

`AutoSellerPlusSettings.DefaultShareSettlementSettings`는 모드 설정에 저장됩니다. `AutoSellerPlusSettlementSettingsDefaultPatch`가 `ASGameComp(Game)` 생성자 뒤에 이 기본값을 적용합니다. 의도는 저장 데이터가 없는 새 컴포넌트의 기본값을 제공하는 것입니다. 기존 세이브에서 Scribe가 읽어온 `sharedcomp`가 이 기본값보다 우선하는지 런타임 회귀 테스트를 유지해야 합니다.

1.2.12 UI 배치:

- `AutoSellerPlusSettings.Draw(Rect inRect)`는 `AutoSellerPlusMapBehaviourDefaults.Draw`에 렌더링을 위임합니다.
- 스크롤 영역은 전달된 `inRect.y + 42f`에서 시작해 창 제목 아래에 배치됩니다.
- 내용 높이는 11개 항목과 설명을 포함하도록 계산합니다.
- 반복 횟수는 숫자 입력칸, 나머지 맵 동작 항목은 체크박스로 표시합니다.
- 실제 옵션 창에서 긴 목록의 스크롤과 제목 겹침 여부를 확인해야 합니다.

### 4.5 카테고리 데이터 정리

`RWAutoSellCategoryCleanupPatch`는 Auto Seller 어셈블리의 특정 `ExposeData` 경로 및 `ASCatListBox` 메서드 전후에서 정리 함수를 실행합니다. 이름이 카테고리 관련이고 요소 형식이 `ThingCategoryDef` 또는 문자열인 리스트만 검사합니다. 모든 `ASRule`, 일반 필터 또는 프리셋 규칙을 삭제하는 코드가 아닙니다. 탐색은 Auto Seller 소유 객체를 제한된 깊이로 진행해야 하며 게임 Def DB 전체를 순회하도록 확장하지 않습니다.

## 5. Auto Seller 창 복구 아키텍처

대상 원본 타입은 `RWAutoSell.MainTabWindow_AutoSell`입니다. 관련 원본 메서드는 `InitDia`, `RefreshCurrent`, `ChangeList`, `TopButtonBar`, `DoWindowContents`, `DoTab`입니다.

### 5.1 등록 유형 목록 계산

`AutoSellerPlusWindowAccess.GetRuleTypes(Map map)`는 다음 순서로 규칙 유형을 만듭니다.

1. `ASLibMod.GetSingleton?.GetBaseRules`에서 유형을 가져와 중복 제거합니다.
2. RimWorld 1.7의 공개 `map.components`를 `OfType<IRuleComp>()`로 열거합니다.
3. 공용 목록에 없는 실제 컴포넌트 구현 유형을 추가하고, 정착지/유형별로 한 번 경고를 남깁니다.
4. `ASMapComp`가 지도에 있지만 목록에서 빠졌으면 마지막 fallback으로 추가합니다.

중요: 탭의 `ASTab.Index`와 규칙 유형 목록의 인덱스는 같은 정규화된 `GetRuleTypes(map)` 결과를 기준으로 해야 합니다. 이 중 한 경로만 다른 목록을 사용하면 잘못된 구성 요소를 선택할 수 있습니다.

### 5.2 정착지 탭 및 규칙 탭 초기화

- `AutoSellerPlusSafeAutoSellInitializationPatch`는 원본 `InitDia`를 대체해 정착지 탭을 구성하고 현재 지도/첫 정착지를 선택합니다.
- 정착지 탭 선택 이벤트는 `RefreshCurrent`에 연결됩니다.
- `AutoSellerPlusSettlementRuleTabsPatch`의 Prefix는 `Rebuild(instance)`를 직접 실행합니다.
- `Rebuild`는 선택한 정착지의 `Map`을 찾고 `GetRuleTypes(map)`의 각 타입에서 실제 `IRuleComp`를 가져옵니다.
- 탭은 `Priority` 다음 원본 인덱스로 정렬합니다. `SortedList.Add`처럼 중복 우선순위가 예외를 일으키는 구조를 사용하지 않습니다.
- 탭이 만들어지면 가장 앞 탭을 선택하고 `ASMainTabList`도 바로 구성합니다.

### 5.3 재검색 동작과 이전 인수 오류

수동 `규칙 다시 검색` 버튼은 `AutoSellerPlusWindowAccess.RequestRuleTabRebuild(instance)`를 실행하고 이는 `AutoSellerPlusSettlementRuleTabsPatch.Rebuild(instance)`를 직접 호출합니다.

**원본 `RefreshCurrent`를 `MethodInfo.Invoke(instance, null)`로 호출하지 않습니다.** 이전 구현은 원본 메서드의 실제 인수 시그니처와 빈 인수 배열이 맞지 않아 `TargetParameterCountException`을 발생시켰습니다. 수동 재검색은 언제나 내부 `Rebuild` 함수를 직접 호출해야 합니다.

### 5.4 `ASMapComp` 복구 생성

지도에 쓸 수 있는 `IRuleComp`가 하나도 없으면 `Rebuild`가 `EnsureDefaultRuleComponent(map)`를 실행합니다.

1. `map.GetComponent<ASMapComp>()`를 먼저 확인합니다.
2. 존재하지 않으면 리플렉션으로 `ASMapComp`의 `Map` 인수 하나를 받는 생성자를 검색합니다.
3. 생성자에 현재 `Map`을 전달해 인스턴스를 생성합니다.
4. `map.components`에 추가합니다(이미 들어 있으면 중복 추가하지 않음).
5. 원래 지도 생성 시 호출되는 `ASMapComp.MapGenerated()`를 리플렉션으로 실행해 Auto Seller의 지도 컴포넌트 등록 콜백을 시도합니다.
6. 컴포넌트를 다시 검색해 탭과 목록을 재구성합니다.

이 로직은 누락된 `ASMapComp` 대신 새 빈 컴포넌트를 만드는 복구입니다. **다른 저장 위치의 과거 규칙 데이터를 자동 검색·이전하지 않습니다.** `Created an empty built-in ASMapComp` 로그가 발생하면 원본 규칙 데이터가 이 새 컴포넌트에 복원되었다고 가정하지 말고 백업 세이브와 실제 규칙 저장 위치를 확인해야 합니다.

생성자 검색 실패나 생성 예외는 정착지별로 중복 로그를 제한합니다. 생성이 실패하면 null을 반환하고 UI fallback 경로를 유지합니다.

### 5.5 도구 모음과 빈 목록 fallback

`AutoSellerPlusSafeTopButtonBarPatch`는 선택된 컴포넌트가 있을 때 Auto Seller 원본 버튼을 직접 그립니다.

- 규칙 생성: `ASRuleNodesDialog(map, ruleComp, false)`
- 추가 창: `ruleComp.AdditionalWindow()`
- 설정 창: `ruleComp.OptionsWindow()`
- 가져오기: 내부 `ASDialog_Import` 타입/생성자를 리플렉션으로 검색해 생성
- 체인: 내부 `ASTextures.Chain` 텍스처를 리플렉션으로 읽고, 허용 시 체인 대화상자 열기
- 프리셋 저장/불러오기: `AutoSellerPlusButtonPatch` Postfix가 `MainList.RootComp`를 확인해 추가

선택할 컴포넌트가 없으면 fallback 툴바를 그립니다.

- 새 규칙 버튼은 활성 상태이며 클릭할 때 `EnsureDefaultRuleComponent`를 다시 시도합니다. 성공하면 탭 재구성 후 `ASRuleNodesDialog`를 엽니다.
- 설정 버튼은 `ASDialog_Behaviour(Map)`를 리플렉션으로 생성합니다.
- 재검색 버튼은 `RequestRuleTabRebuild`를 호출합니다.
- 저장/불러오기/가져오기 버튼은 대상 규칙 구성 요소가 없으므로 비활성으로 그립니다.
- 컴포넌트 생성이 성공하면 일반 규칙 컴포넌트 경로로 들어가 프리셋 Postfix도 활성화됩니다.

`AutoSellerPlusSafeWindowContentsPatch`는 `waitinit` 값을 false로 내리고, Auto Seller 초기화 플래그가 아직 준비되지 않았더라도 자체 경로에서 정착지 탭, 규칙 탭, 툴바, 목록 영역을 렌더링합니다. 실제 `ASMainTabList`가 없으면 목록 영역은 빈 상태로 남깁니다. 예외 시 `[Auto Seller Plus] Auto Seller fallback UI rendering failed`를 기록하고 툴바/구분선의 비상 렌더링을 시도합니다.

`AutoSellerPlusSafeDoTabPatch`는 `MainList`가 없는 상황에서 원본 Draw 호출을 차단합니다. 빈 영역을 보여 주며 오래된 규칙을 임의로 삭제하지 않습니다.

### 5.6 모드 옵션 제목 겹침 수정

1.2.11에서 `AutoSellerPlusSettings.Draw`는 `inRect`의 x/y/width를 기준으로 렌더링하고, 제목 아래 42px 여백 후 체크박스와 설명을 배치합니다. `new Rect(0, 0, ...)`처럼 옵션 창의 절대 원점에 컨트롤을 고정하지 않습니다.

## 6. Dynamic Trade Interface 바인딩

`AutoSellerPlusDynamicTradeBindingFix`는 `WindowFieldContainer(Type, FieldInfo, bool)` 생성자를 패치합니다.

- Auto Seller의 `KnownModbinds`에 등록된 Dynamic Trade Interface 전용 엔트리는 유지합니다. 해당 엔트리는 `FieldInfo == null`입니다.
- 일반 검색이 `Window_DynamicTrade`의 `List<Tradeable>` 필드를 중복 발견한 경우 그 일반 엔트리의 `WhiteListed`만 false로 설정합니다.
- 같은 필드에 대해서는 `Log.Message` 호환성 안내를 한 번만 남깁니다. 이 안내는 오류나 규칙 목록 복구 실패 원인이 아닙니다.
- 다른 자동 검색 창에서 선언된 공개 `PostOpen` override가 없으면 `dopostopen`을 false로 설정해 null Harmony 타깃을 피합니다.

예상 정보 로그:

```text
[Auto Seller Plus] Compatibility: disabled duplicate generic Auto Seller binding for DynamicTradeInterface.UserInterface.Window_DynamicTrade._tradeables; the dedicated KnownModbinds entry remains responsible for this window.
```

## 7. ASBindFail 진단

`AutoSellerPlusASBindFailDiagnostics`는 Auto Seller/RWAS 필터 라이브러리가 `ASBindFail`을 메시지로 기록할 때 진단 보고서를 출력합니다. 보고서에는 호출 스택/틱/스레드, `ASMod` 상태, 바인딩 템플릿, whitelist, RWAS 관련 필드와 메서드, 로드된 거래 창 및 `List<Tradeable>` 필드, 어셈블리 타입 로더 예외가 포함됩니다.

`ASBindFail`은 라이브러리 내부의 일반 실패 표시일 수 있으므로, 이 문구 하나만으로 규칙 저장 데이터나 정착지 컴포넌트 문제를 확정하지 않습니다.

## 8. 로그 판독

| 로그 | 의미/다음 확인 |
|---|---|
| `Rebuilt Auto Seller rule tabs` | 선택 지도에 생성된 규칙 탭 수와 유형 확인 |
| `Recovered rule component` | 공유 등록 목록 밖에서 지도 컴포넌트를 발견 |
| `Restored the built-in ASMapComp rule tab` | 지도에 이미 있던 기본 컴포넌트를 탭 목록에 추가 |
| `Created an empty built-in ASMapComp` | 새 빈 기본 컴포넌트 생성. 기존 저장 규칙이 옮겨졌다고 간주하지 말 것 |
| `Could not create a fallback ASMapComp` | 생성자 탐색/생성 실패. 예외 전문 확인 |
| `Rule-tab rebuild failed` | 탭 재구성 중 예외. 전체 로그 확인 |
| `Auto Seller fallback UI rendering failed` | 복구 렌더러에서 예외. 전체 로그 확인 |
| `Compatibility: disabled duplicate generic Auto Seller binding` | 정상적인 중복 바인딩 차단 정보 |
| `ASBindFail` | 상세 바인딩 진단 보고서 확인 |

이전 버전의 `Initialising` 메시지는 1.2.9에서 초기화 상태에 따른 원본 렌더링 조기 종료를 제거한 뒤 더 이상 현재 UI 흐름의 정상 대기 안내로 사용하지 않습니다.

## 9. 검증 체크리스트

### 빌드

- [ ] 저장소 루트에서 `Build.bat` 실행
- [ ] `net10.0` Release 빌드 오류/경고 확인
- [ ] `1.7/Assemblies/AutoSellerPlusByLilly.dll`의 생성 시각과 크기 확인
- [ ] 게임이 실제로 해당 DLL을 로드했는지 `Player.log` 또는 로딩 로그로 확인

### 기존 세이브 및 새 규칙

- [ ] 모드 목록 변경 전 만들어진 세이브를 복사본으로 로드
- [ ] Auto Seller 창에서 정착지 탭이 보이는지 확인
- [ ] `규칙 다시 검색` 클릭 시 `TargetParameterCountException`이 발생하지 않는지 확인
- [ ] 기존 `ASMapComp`가 있으면 기존 규칙 목록이 표시되는지 확인
- [ ] 공용 규칙 등록 목록에 없는 실제 `IRuleComp`도 탭에 복구되는지 확인
- [ ] 컴포넌트가 없을 때 새 규칙 버튼이 클릭 가능하고 편집 창이 열리는지 확인
- [ ] `Created an empty built-in ASMapComp` 발생 시 기존 규칙이 자동 복구되었다고 오인하지 않는지 확인
- [ ] 재검색 이후 저장/불러오기/가져오기 버튼이 대상 컴포넌트 유무에 맞게 동작하는지 확인
- [ ] 정착지 전환 시 다른 지도 전용 규칙이 섞이지 않는지 확인
- [ ] 설정 버튼이 해당 정착지의 설정 창을 여는지 확인
- [ ] 규칙이 없을 때 툴바와 빈 목록 영역이 계속 표시되는지 확인

### 프리셋

- [ ] 프리셋 새 이름 저장
- [ ] 기존 프리셋 덮어쓰기
- [ ] 프리셋 삭제
- [ ] 기존 규칙 뒤에 추가
- [ ] 기존 규칙 전체 교체
- [ ] 잘못된 XML/호환되지 않는 규칙으로 실패했을 때 기존 규칙이 유지되는지 확인

### 모드 옵션과 호환성

- [ ] 모드 옵션 제목이 체크박스/설명과 겹치지 않는지 확인
- [ ] 체크박스 변경이 저장되고 새 `ASGameComp` 기본값으로 적용되는지 확인
- [ ] 기존 세이브의 저장된 `sharedcomp` 값이 기본값보다 우선하는지 확인
- [ ] Dynamic Trade Interface 전용 바인딩이 남고 일반 중복만 차단되는지 확인
- [ ] `ASBindFail` 진단 보고서가 관련 정보를 포함하는지 확인
- [ ] 오래된 카테고리 Def 정리 후 정상 카테고리가 과도하게 삭제되지 않는지 확인

## 10. 현재 검증 상태

- 저장소의 `About/About.xml`, `CHANGELOG.txt`, `README.md`, `AI_WORK_GUIDE.md`는 현재 버전 `1.2.12`을 기준으로 관리합니다.
- 1.2.12 설정 배치 수정은 소스에서 42px 상단 여백으로 구현된 것을 확인했습니다.
- 현재 작업에서 GitHub 소스와 문서를 대조했지만 사용자의 로컬 RimWorld 설치본으로 빌드/런타임 테스트를 실행하지 않았습니다. 성공했다고 기록하지 않습니다.

## 11. 작업 규칙

- 변경 전 저장소의 실제 소스와 호출 흐름을 확인하고, 추정만으로 원본 API 시그니처를 단정하지 않습니다.
- Auto Seller 비공개 타입은 외부 모드에서 직접 참조하지 말고 필요하면 검증된 리플렉션 접근을 사용합니다.
- `RefreshCurrent`처럼 이벤트 콜백 시그니처가 있는 메서드를 임의의 빈 인수 배열로 `Invoke`하지 않습니다. 복구 경로는 내부 `Rebuild` 메서드를 직접 호출합니다.
- 규칙 구성 요소가 없는 경우 신규 컴포넌트를 추가하면 빈 상태가 생성됩니다. 기존 세이브의 저장 규칙이 다른 위치에 있을 가능성을 확인하기 전에는 규칙 데이터가 복구됐다고 표현하지 않습니다.
- 사용자별 절대 경로를 추가하지 않고 프로젝트의 상대 경로 체계를 유지합니다.
- 소스 변경이 컴파일되었다고 확인하기 전에는 빌드 성공을 주장하지 않습니다.
- 모드 버전 변경 시 `About/About.xml`, `CHANGELOG.txt`, `README.md`, `AI_WORK_GUIDE.md`의 버전/기능 설명을 함께 동기화합니다.
- 새 번역 키는 `Languages/`와 `1.7/Languages/`의 영어/한국어 파일을 모두 갱신합니다.
