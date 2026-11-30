# Changelog / 更新履歴

🇬🇧 **English** | 🇯🇵 **日本語**

All notable changes to this project will be documented in this file.
このプロジェクトの注目すべき変更はすべてこのファイルに記録されます。

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
フォーマットは [Keep a Changelog](https://keepachangelog.com/en/1.0.0/) に基づいており、
このプロジェクトは [Semantic Versioning](https://semver.org/spec/v2.0.0.html) に準拠しています。

## [Unreleased]

## [0.5.0-beta.1] - 2026-12-01

### Added

- **Batch Generator: Slot mapping** — When the material slot order differs between the color variants and the new base Prefab, the Batch Generator now detects it and suggests a slot correspondence in the new Slot Mapping section. Apply the suggestion, keep index order (slots with the same number are paired), or adjust it yourself; the setting applies to all color variants. Previously, slots were always paired by index, so a color could silently land on the wrong part
  - Detection compares the color variant's materials (for a Prefab Variant, also its materials before recoloring) with those of the new base Prefab, looking for the same material asset first and then for the same or similar material names (parts shared by the names, such as the outfit or avatar name, are ignored)
  - Color variant slots the correspondence does not use are listed as unmatched in the matching results, so their color is not dropped silently
  - A single warning before generation lists slot order differences awaiting confirmation together with unmatched slots
- **Batch Generator: NDMF preview** — With NDMF installed, the new Preview section below the variant list shows how each generated Variant will look in the scene. Set the target to an instance of the new base Prefab in the scene (you can also pick one from the ▼ list; it does not need to be inside an avatar), then switch between the color variants and the base (no recoloring) with ◀ ▶. The preview is shown only while the section is open and updates as you adjust matching or slot mapping. It works alongside other NDMF previews (Modular Avatar, TexTransTool, Avatar Optimizer, Meshia, etc.) and never modifies the scene or assets

### Improved

- **Batch Generator: Editable matched rows** — Matched rows now have the same target dropdown and Exclude button as unmatched rows, so wrong automatic matches can be fixed
- **Batch Generator: Manual fixes are kept** — Manual assignments and exclusions now survive re-matching (e.g. adding or removing variants). Each variant's Reset button undoes them all, and excluded slots can be restored one by one
- **CV Creator: Clearer options** — The options button next to the Base Prefab field now shows Unity's ⋮ menu icon instead of ▼, and the "Include Transform/component changes" checkbox moved to an "Options:" row laid out like the Batch Generator's

### Fixed

- **Batch Generator: Same-named slots in the target dropdown** — When several target slots had the same display name, picking any of them assigned the last one. Duplicates now show their hierarchy path and are selected correctly, and the list no longer splits into submenus at "/"
- **Batch Generator: Assigning a slot that is already in use** — Two rows could target the same slot, and only one of the overrides was applied. The row that held the slot now becomes unmatched
- **Batch Generator: Manually assigned rows** — Manually assigned rows showed `[? → material] (P0)`; they now show the material currently in the target slot and "Manual"
- **Batch Generator: Expanded sections collapsing** — Sections you expanded in the matching results no longer collapse every time the list refreshes (e.g. after changing an assignment)
- **Batch Generator: Override count** — Slots left empty (None) in the color variant are no longer counted as overrides even when matched, since they are not applied
- **Batch Generator: Renamed variants in the matching results** — Editing a variant name now updates the matching results right away instead of at the next refresh
- **Batch Generator: Missing warning colors in the matching results** — The summary and the variants with unmatched slots were meant to be highlighted in the warning color, but the styles never applied. They now show it, with a ⚠ icon

---

### 追加

- **Batch Generator: スロット対応** — カラーバリアントと新しいベースPrefabでマテリアルスロットの順番が異なる場合、その違いを検出して新しい「スロット対応」セクションで対応付けを提案するように。提案を適用する、インデックス順（同じ番号のスロット同士）のままにする、手動で調整する、のいずれかを選べます。設定はすべてのカラーバリアントに共通で適用されます。従来は常に同じ番号のスロット同士が対応付けられていたため、警告なしに別の部位へ色が割り当てられることがありました
  - 検出時は、カラーバリアントのマテリアル（Prefab Variantの場合は色替え前のマテリアルも含む）と新しいベースPrefabのマテリアルを比較し、まず同一のマテリアルアセットを探し、見つからない場合はマテリアル名が同じか似ているかを手がかりに対応付けます（衣装名やアバター名など、名前に共通して含まれる部分は無視されます）
  - 対応付けで使われないカラーバリアント側のスロットは、色が気づかないうちに失われるのを防ぐため、マッチング結果に未マッチとして表示されます
  - 生成前の警告では、確認待ちのスロット順の違いと未マッチのスロットを1つのダイアログにまとめて表示します
- **Batch Generator: NDMFプレビュー** — NDMFがインストールされている場合、カラーバリアント一覧の直下にある新しい「プレビュー」セクションで、生成されるVariantの見た目をシーン上で確認できるように。表示先には、シーン上にある新しいベースPrefabのインスタンスを指定します（▼の一覧からも選択可能で、アバター配下である必要はありません）。◀ ▶で各カラーバリアントと「ベース」（色替えなし）を切り替えられます。プレビューはセクションを開いている間だけ表示され、マッチングやスロット対応を変更すると自動で更新されます。ほかのNDMFプレビュー（Modular Avatar、TexTransTool、Avatar Optimizer、Meshiaなど）とも併用でき、元のシーンやアセットは変更されません

### 改善

- **Batch Generator: マッチ済み行の編集** — マッチ済みの行にも未マッチ行と同じ割り当て先ドロップダウンと「除外」ボタンを追加。自動マッチングの誤りを修正できるように
- **Batch Generator: 手動修正の保持** — 手動での割り当てと除外が、Variantの追加・削除などで再マッチングしても維持されるように。Variantごとの「リセット」でまとめて取り消せるほか、除外したスロットは「戻す」で個別に戻せます
- **CV Creator: オプションの表示** — ベースPrefabフィールド横のオプションボタンのアイコンを、▼からUnity標準のメニューアイコン（⋮）に変更。「Transform/コンポーネントの変更を含める」のチェックボックスは、Batch Generatorと同じレイアウトの「オプション:」の行に移動しました

### 修正

- **Batch Generator: 割り当て先ドロップダウンの同名スロット** — 表示名が同じスロットが複数あると、どれを選んでも最後のスロットが割り当てられていた問題を修正。重複するスロットは階層パス付きで表示されて正しく選択できるようになり、一覧が「/」でサブメニューに分割されることもなくなりました
- **Batch Generator: 使用中のスロットへの割り当て** — 2つの行が同じスロットを割り当て先にでき、一方のオーバーライドしか適用されなかった問題を修正。先にそのスロットを使っていた行は未マッチに戻ります
- **Batch Generator: 手動で割り当てた行の表示** — 手動で割り当てた行が`[? → マテリアル] (P0)`と表示されていた問題を修正。割り当て先スロットの現在のマテリアルと「手動」が表示されるようになりました
- **Batch Generator: 開いていた項目が閉じる** — マッチング結果で開いていた項目が、割り当ての変更などで一覧が更新されるたびに閉じていた問題を修正
- **Batch Generator: オーバーライド数** — カラーバリアント側でマテリアルが空（None）のスロットは適用されないため、マッチ済みでもオーバーライド数に含めないように
- **Batch Generator: Variant名の変更がマッチング結果に反映されない** — Variant名を編集すると、次の更新を待たず即座にマッチング結果の表示へ反映されるように
- **Batch Generator: マッチング結果の警告色** — 未マッチがある場合のサマリーとVariant見出しに警告色が適用されていなかった問題を修正。⚠アイコンもあわせて表示されます

## [0.4.1] - 2026-09-28

### Fixed

- **Prevent overwriting the base Prefab** — Generation is now refused when the output file would be the base Prefab itself or one of its parent Prefabs (e.g. a naming template without `{VariantName}`). Previously, confirming the "File Exists" dialog rewrote that Prefab in place instead of creating a Variant, which also changed every Variant derived from it

---

### 修正

- **ベースPrefabの上書きを防止** — 出力先がベースPrefab自身またはその親Prefabと同じファイルになる場合（`{VariantName}`を含まない命名規則など）、生成を中止するように修正。従来は「ファイルが存在します」ダイアログで上書きを選ぶと、Variantが作成されずにそのPrefab自体が書き換わり、派生するすべてのVariantにも影響していました

## [0.4.0] - 2026-08-09

### Added

- **Custom naming tokens** — The naming template now accepts user-defined `{token}` placeholders (e.g. `{Avatar}`) in addition to `{BaseName}` / `{VariantName}`. Each custom token gets its own input field below the template. The template and token values are saved for future sessions and shared between CV Creator and the Batch Generator. A reset button (↻) next to the template restores the default

### Improved

- **Batch Generator: Variant name auto-derivation** — Variant names are now derived by removing the parent Prefab's name tokens regardless of their position (previously the parent name had to be a strict prefix). In addition, name parts shared by every source in the list are stripped, so color names are extracted even from regular (non-Variant) Prefab sets following conventions like `Outfit_Avatar_Color`

---

### 追加

- **ユーザー定義の命名トークン** — 命名テンプレートで`{BaseName}` / `{VariantName}`に加えて、`{Avatar}`のような任意の`{トークン}`を使用可能に。トークンごとにテンプレート直下へ入力欄が自動生成されます。テンプレートとトークンの値は次回以降も保存され、CV CreatorとBatch Generatorの間で共有されます。テンプレート欄右のリセットボタン（↻）でデフォルトに戻せます

### 改善

- **Batch Generator: バリアント名の自動導出** — 親Prefab名のトークンを位置を問わず除去して導出するように改善（従来は親名が前方一致する場合のみ対応）。さらにリスト内の全ソースで共通する名前部分も除去されるため、`衣装名_アバター名_色名`のような通常Prefab（Variantでない）の色違いセットからも色名部分を自動抽出できます

## [0.3.0] - 2026-05-10

### Added

- **CV Creator: Standard Mode** — New default mode that preserves GameObject-level changes made to the Hierarchy instance (added/removed GameObjects plus property overrides on existing GameObjects: name, active state, tag, layer, static flags, etc.) and writes them into the generated Prefab Variant alongside material overrides. An optional toggle switches to a "save the Hierarchy instance directly as a Prefab Variant" path that captures every override Unity recognizes (Transform changes, component property changes, components added/removed, etc.). The previous material-only behavior remains available as **Strict Mode** via the Options menu on the Base Prefab field
  - **Added objects in slot UI** — GameObjects added on the Hierarchy instance show up as a dedicated section in both normal and bulk slot views, letting you assign override materials to Renderers that don't exist on the base Prefab
- **CV Creator: Nested Prefab root as Base Prefab** — A Nested Prefab root inside a parent Prefab instance can now be selected as the Base Prefab. The generated Variant is saved as a Variant of that Nested Prefab itself.

### Improved

- **Renderer Matching Algorithm** — Exact name matches work the same as before. When no exact match is found, the algorithm now tries score-based similar-name matching as a last resort, so color variants and numbered duplicates can be matched where possible
  - **Color variants** — `Ribbon_blue` ↔ `Ribbon_red`, `Kutsu kuro` ↔ `Kutsu shiro`, `top-blue` ↔ `top-red`
  - **Numbered/versioned duplicates** — `Body_01` ↔ `Body_02`, `Skirt (1)` ↔ `Skirt (2)`, `Hair.001` ↔ `Hair.002`
  - **Same-name disambiguation** — When multiple objects share the same name (e.g., `Mesh` under `Jacket/`, `Skirt/`, `Boots/`), parent hierarchy similarity is used to match them correctly
- **CV Creator: Preview clear stability** — Improved stability when clearing the preview state and when clearing overrides after generation, especially around interactions with material overrides that existed on the Hierarchy instance before the tool was opened.

### Fixed

- **CV Creator: Clear Overrides button** — Clicking "Clear all material overrides" during active preview is now undoable via Ctrl+Z.

---

### 追加

- **CV Creator: Standard モード** — Hierarchyインスタンス上で行ったGameObjectレベルの変更（GameObjectの追加・削除、および既存GameObject自体のプロパティ変更：rename・active state・Tag・Layer・StaticEditorFlags等）をPrefab Variantに反映する新しいデフォルトモード。オプションを有効にすると「HierarchyインスタンスをそのままPrefab Variantとして保存」する経路に切り替わり、Unityが認識するoverride（Transform変更、コンポーネントのプロパティ変更、コンポーネントの追加・削除など）をすべて取り込みます。従来のマテリアル差し替えのみの挙動は、Base Prefabフィールド横のOptionsメニューから **Strict モード** として引き続き利用可能。販売物の制作時などはマテリアル変更のみが反映されるStrictモードの利用を推奨。
  - **追加オブジェクトのスロットUI** — Hierarchyインスタンス上で追加したGameObjectが、通常モード・一括モードの両方で専用セクションとして表示され、ベースPrefabに存在しないRendererにもオーバーライドマテリアルを割り当て可能
- **CV Creator: Nested PrefabのルートをBase Prefabに指定可能** — 親Prefabインスタンス配下のNested Prefabのルートも、Base Prefabとして指定可能に。生成されるVariantはそのNested Prefab自身に対するVariantとして保存される。

### 改善

- **レンダラーマッチングアルゴリズム** — 名前が完全一致するものは従来通りにマッチング。完全一致が見つからない場合に、最終手段としてスコアリングに基づく類似名マッチングを試みるようになり、色違いや番号違いもなるべく自動的に対応付けされるように改善しました
  - **色違い** — `Ribbon_blue` ↔ `Ribbon_red`、`Kutsu kuro` ↔ `Kutsu shiro`、`top-blue` ↔ `top-red`
  - **番号・バージョン違い** — `Body_01` ↔ `Body_02`、`Skirt (1)` ↔ `Skirt (2)`、`Hair.001` ↔ `Hair.002`
  - **同名オブジェクトの振り分け** — `Jacket/Mesh`・`Skirt/Mesh`・`Boots/Mesh`のように同じ名前のオブジェクトが複数ある場合、親の階層構造の類似度で正しく対応付けるように改善
- **CV Creator: プレビュークリア時の挙動の安定性を向上** — プレビュー解除時や生成後のオーバーライドクリア時の挙動を安定化。とくにツール起動前からHierarchyインスタンス上に存在していたマテリアルオーバーライドとの相互作用周辺を改善

### 修正

- **CV Creator: Clear Overrides ボタン** — プレビュー中に「すべてのマテリアルオーバーライドをクリア」ボタンを押した場合にCtrl+ZでUndoできるように修正

## [0.2.0] - 2026-02-19

### Added

- **CV Creator: Bulk Material Replace** — "Bulk" mode toggle that groups slots by material, letting you replace all slots sharing the same material at once via drag-and-drop. Supports per-group and per-slot clear with single-step Undo
- **Collapsible Renderer Headers** — Renderer groups in normal mode can now be collapsed and expanded to reduce clutter
- **Alt+Click Fold All** — Alt+clicking a collapsible arrow expands or collapses all groups at once (works in both normal and bulk modes)

### Changed

- **CV Creator: Improved Material Highlight** — Increased material highlight duration from 2 seconds to 5 seconds. Clicking a slot row now also highlights the row itself with a blue left border, making it easy to see which slot you selected. Consecutive clicks properly clear the previous highlight before showing the new one

### 追加

- **CV Creator: 一括マテリアル置き換え** — マテリアルごとにスロットをグルーピングする「一括」モードを追加。同じマテリアルを使う全スロットをドラッグ＆ドロップでまとめて置き換え可能。グループ・個別のクリアにも対応し、1回のUndoで元に戻せる
- **Rendererヘッダーの折りたたみ** — 通常モードのRendererグループを折りたたみ・展開して見た目をすっきりに
- **Alt+クリックで全折りたたみ** — 折りたたみ矢印をAlt+クリックすると、全グループを一括展開・折りたたみ（通常モード・一括モード両対応）

### 変更

- **CV Creator: マテリアルハイライトの改善** — マテリアルのハイライト表示時間を2秒から5秒に延長。スロット行をクリックした際にその行自体も青い左ボーダーでハイライト表示されるようになり、どのスロットを選択したか一目でわかるように。連続クリック時は前のハイライトが即座にクリアされる

## [0.1.0] - 2026-02-17

Initial release.

### Added

- **CV Creator** — Create color variants one at a time with real-time Scene preview and full Undo/Redo support
- **Batch Generator** — Generate Prefab Variants in bulk from existing color prefabs. Material differences are detected automatically
- **Material Browser** — Browse materials in a grid or list view, and assign them to slots via drag-and-drop
- **Smart Renderer Matching** — Automatically maps material slots between source and base prefabs using a multi-tier matching algorithm
- **Naming Template** — Customize output file names with `{BaseName}` and `{VariantName}` placeholders. Trailing `_Base` is auto-stripped
- **Localization** — English and Japanese UI (Japanese requires NDMF 1.11.0+)

---

初回リリース。

### 追加

- **CV Creator** — リアルタイムのシーンプレビューとUndo/Redoに対応し、カラーバリアントを1つずつ作成
- **Batch Generator** — 既存のカラーPrefabからPrefab Variantを一括生成。マテリアルの差分は自動検出
- **マテリアルブラウザー** — グリッド・リスト表示でマテリアルを閲覧し、ドラッグ＆ドロップでスロットに割り当て
- **スマートマッチング** — 多段階のマッチングアルゴリズムでソースとベースPrefab間のマテリアルスロットを自動対応付け
- **命名テンプレート** — `{BaseName}`・`{VariantName}` で出力ファイル名をカスタマイズ。末尾の `_Base` は自動除去
- **ローカライズ** — 英語・日本語UIに対応（日本語はNDMF 1.11.0以上が必要）
