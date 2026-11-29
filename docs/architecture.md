# アーキテクチャ

Color Variant Prefab Generatorのコードアーキテクチャ。データモデルやメソッドの詳細はソースコードのXMLコメントを参照。

プロダクトレベルの機能説明とUI仕様は [specification.md](specification.md) を参照。

---

## レイヤー概要

```
UI層 (CreatorWindow, BatchGeneratorWindow)
  ↓
Core層 (PrefabScanner, RendererMatcher, SlotMappingAnalyzer, PrefabVariantGenerator, PrefabModificationHelper, VariantAnalyzer)
  ↓
Localization層 (Localization.cs — #if CVG_HAS_NDMF で条件分岐)
```

`PrefabModificationHelper`はStandardモードで構造変更の解析と、Hierarchyインスタンスから新規Variantインスタンスへの修正転写を担当する。

Batch GeneratorのNDMFプレビューは`Editor/Preview/`にあり、UI層から`BatchPreview`経由で呼び出す（詳細は「NDMFプレビュー（Batch Generator）」を参照）。

※ `PrefabVariantGenerator`（Core）が`EditorUIUtility`（UI）のユーティリティ関数（`IsValidOutputPath`, `ResolveOutputFilePath`）を使用している。これらはUI非依存の関数だが、コード配置上はUI層に属する。`ResolveOutputFilePath`が内部で呼ぶ`ResolveFileName`はユーザー定義トークン（`{Avatar}`等）の解決にEditorPrefsを参照する。

---

## レンダラーマッチングアルゴリズム

`RendererMatcher.TryMatch()`が実装する5段階の優先度システム。P1-P4では`slotIndex` + `rendererType`がハードフィルターとして適用される。P5は同じ型を優先しつつ、見つからない場合は型違いにもフォールバックする（cross-type fallback）:

| 優先度 | 条件 | 説明 |
|---|---|---|
| **P1** | `rendererPath`完全一致 + `objectName`一致 | 完全パス一致 — 同じ位置のRenderer |
| **P2** | `hierarchyDepth`一致 + `objectName`一致 | 同じ深さ・同名 — 親パスが異なる場合もPathSegmentScoreでランキング |
| **P3** | `objectName`一致（深さ不問） | 名前のみで照合、もっとも近い深さを優先 |
| **P4** | `objectName`大文字小文字無視一致 | 大文字小文字を無視したフォールバック |
| **P5** | 類似名 | `NormalizeName`一致または共通ベース名のトークン一致。名前スコア + 階層パス類似度の複合スコアでランキング |

各段階は順番に試行される。P1でマッチが見つかればP2–P5はスキップ。

`NormalizeName`は末尾の構造的サフィックス（数字`_01`、括弧`(1)`、Blender`.001`、バージョン`_v2`、コピー`_copy`）を繰り返し除去する。色名や方向は除去しない。

`HasCommonBaseName`はトークン分割（セパレーター: `_`, `-`, `.`, 空白）の先頭トークン一致のみで判定する。P5の適格性判定では先頭トークン3文字以上を要求し、PathSegmentScore内のランキングでは1文字以上で使用する。

### タイブレーク

**P1–P4** (`SelectBestCandidate`): 同一優先度で候補が複数ある場合の絞り込み:

1. **ベースマテリアル名の一致** — ソースのベースマテリアル名と一致する候補を優先
2. **階層パスの類似度**（`PathSegmentScore`）— 末端側から親オブジェクトを比較、完全一致（100）> NormalizeName一致（75）> 共通ベース名（50）
3. **階層深度の近さ** — 深度差がもっとも小さい候補を優先
4. **レーベンシュタイン距離** — パス全体の編集距離が近い候補を優先

**P5** (`SelectBestFuzzyCandidate`): 名前スコア（NormalizeName一致=100, 共通ベース名=60）+ 階層パス類似度の合計で降順ソート。タイブレークはP1–P4と同じ順序。

マッチ済みターゲットキーの`HashSet`により、重複マッチを防止する。

設計方針、代表的なテストケース、ツール間差分、既知の制限については [matching-algorithm-design.md](matching-algorithm-design.md) を参照。

### スロット対応表（Batch Generator）

`slotIndex`のハードフィルターにより、アバター版ごとにスロット順が異なるメッシュでは別の部位同士が対応付けられる。Batch Generatorはこれをスロット対応表で補正する。

- `CompareRenderers`は省略可能な`slotMappings`（`SlotMappingKey` → ベースのスロットごとのソーススロット番号、`-1`はベースのまま）を受け取る。省略時の結果は従来と同じで、CV Creatorのインポートは対応表を使わない
- 処理は、`MatchSlots`（各ソーススロットの`TryMatch`）→ `BuildRendererPairs` → `ApplySlotMappings` → 差分チェックの順。差分チェックより前に組み直すので、対応表で正しく組み合わせたスロットのうちマテリアルが同じものは結果に含まれない
- **Rendererペア**: ソースRendererごとに、もっとも多くのスロットがマッチしたベースRendererを相手とする（同数なら先に現れた方）。1つのベースRendererには、もっとも多くのスロットを持つソースRendererだけが残る。SkinnedMeshRenderer / MeshRendererで両方にメッシュがある場合のみ。`rendererPairs`引数で対応表適用前のペアを呼び出し側に返す
- **`SlotMappingKey`**: ベースRendererとソースの`sharedMesh`の組み合わせ。スロット順はメッシュのサブメッシュ順で決まるため、同じメッシュを使うすべてのVariantで1つの対応表を共有する
- **`ApplySlotMappings`**: 対応表のあるペアは、ベースRendererのスキャン済みスロットを順にたどって指定のソーススロットと組み直す（範囲外の番号はスキップ。同じメッシュでもVariantごとにマテリアル数が異なりうるため）。ほかのソースRendererからそのベースRendererへのマッチは未マッチになる。対応表が引き継いだ（未マッチ、またはそのベースRendererにマッチしていた）ソーススロットのうち、対応表で使われないものも未マッチとして残す（マテリアルを黙って落とさず、ほかへの割り当てや除外をできるようにするため）。組み直した結果は`isFromSlotMapping`、番号が変わったものは`isSlotRemapped`を持つ
- **`SlotMappingAnalyzer`**: ペアごとに対応を提案する。比較するソース側マテリアルは、`GetCorrespondingObjectFromSource`で得る元のRendererのマテリアル（色替え前）と、ソース自身のマテリアルの強い方。手がかりは`SameAsset` ＞ `SameName`（完全一致・`NormalizeName`一致・共通の前後トークンを`StripCommonAffixTokens`で除いた名前の一致）＞ `SimilarName`（除去後の`HasCommonBaseName`）。手がかりの強い組から貪欲に割り当て（同点は同じ番号を優先）、残りは同じ番号で埋め、スロット数が同じ場合のみ順列を補完する。インデックス順より合計スコアが高い場合だけ`differsFromIndexOrder`となる。同じメッシュを使うペアは解析しない

---

## データフロー

### CV Creator（Strictモード）

```
Hierarchyインスタンス
    │
    ▼
PrefabScanner.ScanRenderers()
    │
    ▼
ユーザーがマテリアルを差し替え  ──→  ApplyPreviewMaterial()（Sceneプレビュー）
    │
    ▼
「Generate」ボタン
    │
    ▼
PrefabVariantGenerator.GenerateVariant()
    │
    ▼
Prefab Variantファイル (.prefab)
```

### CV Creator（Standardモード）

```
Hierarchyインスタンス
    │
    ├─→ PrefabScanner.ScanRenderers()   → 追加オブジェクト配下のRendererもスロットUIに含める
    │
    └─→ PrefabModificationHelper.AnalyzeStructuralChanges()   → StructuralChangeSummary
    │
    ▼
ユーザーがマテリアルを差し替え ＋ Hierarchyで構造変更（追加/削除/リネーム/アクティブ切替）
    │
    ▼
「Generate」ボタン
    │
    ▼
PrefabVariantGenerator.GenerateStandardVariant(StandardGenerationRequest)
    │
    ▼
GenerateStandardVariantInternal()
    ├─ Step 1: DuplicateInstancePreservingPrefabConnection()
    │            → Unsupported.DuplicateGameObjectsUsingPasteboard()
    │            → Ctrl+D と同じ経路でPrefab接続を維持したまま複製
    │              （Object.InstantiateだとPrefab接続が切れ、保存結果が
    │               Variantではなく通常のPrefabになるため不可。nested Prefab
    │               配下の構造override（追加・削除component / 追加・削除child）も
    │               この複製で再帰的に保持される）
    ├─ Step 2: includePropertyChanges == false のみ
    │            → PrefabModificationHelper.RevertNonStructuralOverrides(duplicate)
    │              ├─ RevertAddedComponent      既存GO上の追加componentを除去
    │              ├─ RemovedComponent.Revert   既存GOから削除されたcomponentを再追加
    │              ├─ RevertObjectOverride      既存GO上のTransform/Componentの
    │                                            プロパティoverrideを一掃
    │              └─ no-op GameObject mod の trim
    │                                            既存GO上の「変更→ベース値に戻し」で残る
    │                                            no-op PropertyModificationを除去
    │              ※追加subtreeはRevert対象外。GameObject自体のoverride
    │               （m_Name / m_IsActive / m_TagString / m_Layer /
    │                m_StaticEditorFlags 等）はベース値と異なる場合のみ保持される
    ├─ Step 3: PrefabUtility.SaveAsPrefabAsset(duplicate, path)
    │            → Unityが認識するoverride（Step 2でRevertされなかった分）を保存
    ├─ Step 4: PrefabUtility.LoadPrefabContents(path)
    ├─ Step 5: マテリアルオーバーライド適用（contents上）
    ├─ Step 6: PrefabUtility.SaveAsPrefabAsset(contents, path)
    ├─ Step 7: PrefabUtility.UnloadPrefabContents(contents)
    └─ Step 8: Object.DestroyImmediate(duplicate)
    │
    ▼
Prefab Variantファイル (.prefab)
```

Standardモードは常にHierarchyインスタンスを複製してから保存する。`PrefabUtility.SaveAsPrefabAsset` は引数のGameObjectのPrefab接続を新アセット側へ張り替える副作用があり、シーン上のユーザー操作対象を直接渡すと元のbase Prefabへの接続が失われるため。複製には`Unsupported.DuplicateGameObjectsUsingPasteboard()`を使う — `Object.Instantiate`はPrefabインスタンス上でPrefab接続を失うため、保存結果がVariantではなく通常のPrefabになってしまう。この関数はCtrl+Dと同じEditor内部経路でPrefab接続を保ったまま複製し、nested Prefab内部の構造overrideまで再帰的に維持する。

`includePropertyChanges = false` のときの「Transform/Componentプロパティ変更とcomponent追加・削除を除外する」挙動は、複製後にcomponent単位で `PrefabUtility.RevertObjectOverride` を呼ぶことで実現する。GameObject単位のRevertは使わない（`m_Name` / `m_IsActive` / `m_TagString` / `m_Layer` / `m_StaticEditorFlags` 等を一括で消してしまうため）。`m_Materials` overrideもこのRevertでいったん消えるが、後続のStep 5でユーザー指定のマテリアルoverrideがcontents経由で書き直されるので最終`.prefab`には反映される。

### CV Creator — Prefabからのインポート

```
ソースPrefab (B)                ベースインスタンス（スキャン済み）
    │                                  │
    ▼                                  ▼
PrefabScanner.ScanRenderers()       _scannedSlots
    │                                  │
    └──────────┬───────────────────────┘
               ▼
RendererMatcher.CompareRenderers(sourceSlots, baseSlots)
               │
               ▼
         差分のみの結果 → _overrides → Sceneプレビュー
```

### Batch Generator

```
ソースPrefab (B₁, B₂, B₃...)       新ベースPrefab (A)
    │                                      │
    ▼                                      ▼
PrefabScanner.ScanRenderers()       PrefabScanner.ScanRenderers()
    │                                      │
    └──────────────┬───────────────────────┘
                   ▼
    RendererMatcher.CompareRenderers(sourceSlots, baseSlots, slotMappings, rendererPairs)
                   │                              │
                   ▼                              ▼
    RendererMatchResult[]（マテリアル差分のみ）   新しいRendererペア → SlotMappingAnalyzer.Suggest()
                   │                              → スロット対応セクション（確認待ち）
                   ▼
    MatchDecisionSet.Apply()（手動修正の再適用）
                   │
                   ▼
    ユーザーがスロット対応・未マッチを確認/修正（変更すると再マッチング）
                   │
                   ▼
    「Generate All」ボタン
                   │
                   ▼
    PrefabVariantGenerator.GenerateVariantsBatch()
                   │
                   ▼
    AのPrefab Variantファイル群 (.prefab)
```

---

## NDMFプレビュー（Batch Generator）

```
BatchGeneratorWindow（Preview.cs）
  Previewセクションが開いている ＋ 対象（ベースPrefabのシーン上のインスタンス）が有効
  選択中のVariant（またはBase）の結果 → BuildPreviewMaterials()（ベースRendererごとの全スロット分のマテリアル配列）
                                   │
                                   ▼
BatchPreview.Show(materials, target)（同じ内容なら再発行しない） → ColorVariantPreviewFilter.Publish()
                                   │  PublishedValue<ColorVariantPreviewRequest>（NDMFが監視）
                                   ▼
ColorVariantPreviewFilter: GetTargetGroups → Node.Refresh → Node.OnFrame（代理Rendererに設定）
```

- **ラッパー**: `BatchPreview`がNDMF呼び出しをすべてラップし、UIコードは`#if CVG_HAS_NDMF`を直接使わない。NDMFがない場合は`IsAvailable == false`で、呼び出しはすべて何もしない
- **登録**: `ColorVariantPreviewPlugin`が`ExportsPlugin`でNDMFに登録する。NDMFはビルドパスに付けたフィルターしか受け付けないため、Resolvingフェーズに何もしないインラインパスを置き、`PreviewingWith`でフィルターを付ける。ビルド時の処理はない
- **適用順**: NDMFのプレビューはビルドのパス順に適用される。Resolvingは、Modular Avatar、TexTransTool、Meshia、Avatar Optimizerがプレビューを登録するTransforming・Optimizingより前のフェーズなので（Resolvingより前にあるのは、NDMFのバージョンによって存在するFirstChanceとPlatformInitだけ）、それらより上流になり、それらはVariantのマテリアルを起点に処理する（実際にVariantを置いた場合と同じ）
- **有効になる条件**: Previewセクション（Foldout、既定は閉）が開いていて、対象が有効な間だけ発行する。シーン上のものを自動で対象にはしない（どこに表示されるかを利用者が把握できるようにするため）。セクションを閉じる、対象が無効になる、ウィンドウを閉じるのいずれかでプレビューを消す
- **対象の検証**（`IsValidPreviewTarget`）: シーン上のオブジェクトで、`PrefabUtility.GetNearestPrefabInstanceRoot(target) == target`（Prefabインスタンスのルート。Nested Prefab rootも可）であり、`GetPrefabAssetPathOfNearestInstanceRoot`で得たアセットの祖先チェーンにベースPrefabが含まれること（`PrefabVariantGenerator.IsPrefabOrAncestorPath`を流用）。これにより、ベースから派生したVariantのインスタンスや、アバターPrefabにネストされたインスタンスも対象にできる。CV CreatorのBase Prefab検証と同じく、`GetCorrespondingObjectFromSource`ではなくpathで比較する。ベースPrefabの変更時に検証し直し、無効なら対象を外す。対象欄はTrickleDownでDragUpdated / DragPerformを受け、検証を通らないオブジェクトのドラッグを拒否する（ObjectField自身のドロップ処理より先に止める）。⊙のオブジェクト選択は止められないため、値の変更時にも検証して警告ボックスで知らせる
- **対象の選択**: ▼ボタンで`SceneInstancePickerWindow`（Kanameliser Editor PlusのAO Bounds Setterの`TransformSelectorWindow`と同じ出し方のポップアップ。検索なし）を開き、読み込み済みシーンの中で`IsValidPreviewTarget`を満たすオブジェクトを一覧表示する。ポップアップの高さは表示後の中身に合わせて縮め、階層パスが同じ候補には番号を付ける
- **切り替え**: 選択肢は「Base」（色替え前）と、Prefabと結果を持つVariant。選択は`_previewEntry`（参照）と`_previewBaseSelected`（Baseを明示的に選んだか）で持ち、`GetPreviewSelection`で解決する。Baseを選ぶまでは先頭のVariantを表示するので、対象を指定した時点で違いが見える。参照で保持するため、Variantの追加・削除後も同じVariantを指し続け、消えた場合は先頭のVariantに戻る
- **フィルター側の対象**: `ColorVariantPreviewRequest.Target`配下のRenderer（`GetComponentsInChildren`）だけを候補にする。対象が削除された場合は何も返さない。Batch Generatorは衣装専用ではないため、アバタールート配下かどうかは問わない（NDMFのプレビューはフィルターが返したRendererならアバター外でも適用される）。候補のうち、Prefabの参照元（`GetCorrespondingObjectFromSource`）をたどるとベースPrefabのRendererに行き着き、かつ現在のマテリアルと表示するマテリアルが異なるものを返す。MeshRenderer / SkinnedMeshRendererのみ返す（ほかの型が混ざるとNDMFはそのフィルターのグループをすべて捨てる）。同じRendererを複数のグループに入れても同様に捨てられるため重複を除く。参照元の解決は代理ではなく元のRendererで行う
- **全スロット分の配列**: オーバーライドのあるスロットだけでなく、ベースのマテリアルで埋めた配列を渡す。以前に生成したVariantのインスタンスなど、シーン側にほかのマテリアル変更があっても、生成されるVariantと同じ見た目にするため
- **代理Rendererへの適用**: `Refresh`で表示するマテリアルを求め（変化がなければ`WhatChanged = 0`にして下流のメッシュ処理を再計算させない）、`OnFrame`で代理Rendererの`sharedMaterials`に設定する。NDMFは毎フレーム元のRendererから代理へコピーするため、Modular AvatarのMaterial Setterプレビューと同じく`OnFrame`で毎回設定する。Materialは生成せず、元のRendererには書き込まない
- **ObjectRegistryには登録しない**: Variantのマテリアルはビルド時の置き換えではない。登録すると、TexTransToolなどがVariantのマテリアルをベースのマテリアルと同一視し、実際にVariantをビルドした場合と結果が変わる
- **NDMF 1.11互換**: `RenderGroup.WithData`（等価比較付きは1.13以降）は使わず、`PublishedValue`の監視と、元のRendererをキーにした解決で状態を受け渡す。`TogglablePreviewNode`は、NDMFがプラグインを解決するたびにフィルターを作り直すため、staticに持つ。フィルターは`Configure`のたびに新しく作る（1.13未満は同じインスタンスの重複登録を拒否しない）
- ウィンドウの`OnDisable`（閉じたとき、ドメインリロード時）でプレビューを消す

## 設計上の注意点

- **Prefab Variant生成時、プレビューインスタンスは使用しない**: StrictモードとCV Creator/Batch Generatorのマテリアルのみ生成では `PrefabUtility.InstantiatePrefab()` で新規インスタンスを生成してマテリアルオーバーライドを適用して保存する。プレビュー中にHierarchy上で意図せず変更された他のプロパティ（Transform位置など）がVariantに混入することを防ぐため。Standardモードでは構造変更とプロパティoverrideをHierarchyインスタンスから取り込む必要があるため、`Unsupported.DuplicateGameObjectsUsingPasteboard()` で複製した上で必要に応じてoverrideをRevertする方式を採用する（プレビューインスタンス自体を `SaveAsPrefabAsset` に渡さない点は同じ）。
- **Standard / Strictモード**: `CreatorMode`列挙型で管理。`EditorPrefs`に永続化。Strictモードは従来の挙動（マテリアルオーバーライドのみ）を維持するための退避ルート。Standardモードは常にHierarchyインスタンスを複製した上で `StandardModeOptions.includePropertyChanges` に応じてRevertの有無が変わる:
  - **OFF（デフォルト）**: 複製後に `PrefabModificationHelper.RevertNonStructuralOverrides` で「既存GameObject上のTransform/Componentプロパティoverride」「既存GameObject上の追加・削除component」をRevert。「GameObjectの追加・削除」「既存GameObject自体のプロパティ変更（`m_Name` / `m_IsActive` / `m_Layer` / `m_TagString` / `m_StaticEditorFlags` 等）」「追加subtree内部の構造override（nested Prefab配下の追加・削除component / 追加・削除childを含む）」は保持される
  - **ON**: 複製後にRevertを行わず、Unityが認識するoverride全部（Transform・コンポーネントのプロパティ・コンポーネント追加削除など）をそのまま保存する
  - 複製には `Unsupported.DuplicateGameObjectsUsingPasteboard()` を使う（Ctrl+Dと同じ内部経路）。`Object.Instantiate` はPrefabインスタンスに対してPrefab接続を失うため、保存結果がVariantではなく通常のPrefabになってしまい不可。Hierarchyインスタンスを直接 `SaveAsPrefabAsset` に渡すと元のbase Prefabへの接続が新Variantへ張り替えられてしまうため、複製ステップは必須。マテリアルoverrideは `PrefabUtility.LoadPrefabContents` で再オープンして上から適用する
- **GameObject単位のRevertは使わない**: `RevertNonStructuralOverrides` のStep 3（既存オブジェクト上のプロパティoverrideのRevert）はcomponent単位で `PrefabUtility.RevertObjectOverride` を呼ぶ。GameObject単位で呼ぶと `m_Name` / `m_IsActive` / `m_TagString` / `m_Layer` / `m_StaticEditorFlags` といった保持したいoverrideまで一括で消えてしまうため。component単位のRevertは `m_Materials` も含めてそのcomponentに乗る全プロパティを一掃するが、後続のマテリアルoverride適用フェーズでcontents上で書き直されるので最終的な `.prefab` には影響しない。
- **追加subtreeはRevert対象外**: `BuildAddedInstanceIds` で `PrefabUtility.GetAddedGameObjects` 配下のinstance IDを集め、`IsAddedObject` で「追加subtreeに属するか」を判定して、追加subtree配下のcomponentは `RevertObjectOverride` / `RevertAddedComponent` の対象から除外する。これによりnested Prefabの内部構造を含む追加subtreeはoverrideがそのまま保存される。
- **`ValueDiffersFromBase` は `mod.value` 文字列とベースを比較**: `PropertyModification.target` はベースアセット側を指すので、`SerializedObject(mod.target)` を読んでもユーザーのoverride値は得られない。ユーザーの値は `mod.value` 文字列にしか存在しないため、ベースアセットの現在値と文字列を型ごとに比較して「リバート済みのno-op override」を `AnalyzeStructuralChanges` のサマリから除外する。
- **`CompareRenderers`は差分のみ返す**: マテリアルが同じスロットは結果に含まれない。未マッチのソーススロットは`targetSlot = null`で含まれる（ただしベースマテリアルが`null`のスロットは除外）。
- **入力の拒否はインラインの警告ボックスで知らせる**: 受け付けない操作は、モーダルダイアログではなく、該当箇所に置いた警告ボックス（`CreateWarningBox`。CV CreatorのBase Prefab警告と同じ、`Common.uss`の`.warning-box`）で知らせる。拒否はフィールドの変更コールバック（D&Dやポップアップメニュー）の中で起きるため、そこでモーダルを開くと操作が中途半端に残りうるうえ、作業の流れを止めてしまうため。警告は次に受け付けられた操作で消える
- **スロット対応表とマッチング結果の手動修正の優先順位**: 対応表のあるベースRendererのスロットは対応表で決まる。対応表から作った行はマッチング結果のドロップダウンを無効にし、除外だけを受け付ける（対応表は1つのソーススロットを複数のベーススロットに使えるため、除外はソーススロットとベーススロットの組で記録する）。ほかの行からの割り当てでも、対応表で埋まったスロットは奪えない。対応表を変更すると、その変更で行がなくなる、または上書きされる手動修正だけを破棄する（`MatchDecisionSet.RemoveInvalidatedBySlotMapping`。対応が変わったベーススロットへの割り当てと対応表の行の除外、新たに対応表で使うソーススロットの修正）。対応が変わらなければ何も破棄しない。対応表の行の除外を戻すと、そのスロットへの割り当ては破棄する（対応表が優先されるため）。「インデックス順のまま」は恒等の対応表ではなく「対応表なし」として扱うため、そのペアの結果は自動マッチングとまったく同じになる
- **Batch Generatorの手動修正は再マッチングのたびに再適用**: マッチング結果行での割り当て変更・除外は、結果オブジェクトを直接書き換えずに`MatchDecisionSet`（`BatchMatchDecisions.cs`、Variantごと）へ記録し、`RunAllMatching`で`CompareRenderers`の結果に毎回適用する。Variantの追加・削除で結果が作り直されても手動修正が消えないようにするため。判定はソーススロットの`MaterialSlotIdentifier`（Renderer参照ベース）で行い、使用中のターゲットスロットへの割り当ては元の行を未マッチに戻す（同じスロットへの二重オーバーライドを防ぐ）。ベースPrefabまたはそのVariantのソースPrefabが変わると、参照先のスロットが無効になるため破棄する。
- **`MatchRenderers()`と`AnalyzeVariant()`**: 公開APIとして存在するが、組み込みUIからは`CompareRenderers`と直接比較方式に移行済み。
- **CV Creatorのマテリアルbaselineは二重管理**: `_originalMaterials`（UI差分計算とPrefab asset側baseline表示用）と`_previewOriginalMaterials`（scene復元用）の2つを持つ。pre-existing overrideがあるslotではこの2つが異なる値を持ち、前者はPrefab asset側のmaterial、後者はscan時点のHierarchy instance materialとなる。`SetRendererMaterial(slot, null)`（個別 × / Bulk Clear / no-op回避）は前者を使い「UI上のoverrideをbaseに戻す」操作として動く。`ResetPreview` / `RestoreOriginalMaterials` は後者を使い「scan時点のscene状態へ戻す」操作として動く。Clear All（`OnClearOverrides`）は後者で復元したあとに `SyncOverridesFromRenderers` を呼んで pre-existing override を `_overrides` に再登録し、UIと実体を一致させる。
- **rescan時のbaseline carry-overは既存slot優先**: `ScanMaterialSlotsInternal(preserveOverrides: true)` でのrescan時、既存slotの `_originalMaterials` / `_previewOriginalMaterials` は前回scanから引き継ぎ、追加された新規slotのみ発見時点のmaterialをbaselineにする。Material BrowserのrefreshやHierarchy構造変更でrescanが走っても、既存slotに対する外部編集（Inspector / Scene drag-drop）はbaselineへ吸収せず、`SyncOverridesFromRenderers` によりoverride差分として扱う。一方、`isToolMadeOverride` 判定は `wasPreviewActive` でガードし、preview非アクティブ時にSync経由で `_overrides` に入った外部編集をtool-madeと誤分類してSelective Revertの対象にしてしまうことを防ぐ。
- **Base Prefab fieldの検証はnearest instance root**: `PrefabUtility.GetNearestPrefabInstanceRoot(_baseInstance) == _baseInstance` で「選択がPrefab instance rootか」を判定する。`IsOutermostPrefabInstanceRoot` ではNested Prefab rootが拒否されてしまうため使わない。`_basePrefabAsset` も `GetCorrespondingObjectFromSource` ではなく `LoadAssetAtPath(GetPrefabAssetPathOfNearestInstanceRoot(_baseInstance))` で導出し、Nested Prefab rootを起点とした場合はNested Prefab assetを親とするVariant生成になる。
- **出力先がベースPrefab・祖先と一致する場合は生成を拒否**: `SaveAsPrefabAsset` に渡したインスタンスの由来Prefab（またはその祖先）のpathへ保存すると、Variantは作られずそのPrefab自体が書き換わる（通常Prefabのまま、マテリアル等の変更が焼き込まれる）。これを防ぐため `PrefabVariantGenerator.IsPrefabOrAncestorPath` で `GetCorrespondingObjectFromSource` を辿った祖先チェーンの各pathと出力pathを比較する。Core側（`GenerateVariant` / `GenerateStandardVariant`）は親Prefabのチェーンで最終防衛し、UI側は上書き確認ダイアログより前に `EditorUIUtility.ValidateOutputDoesNotOverwriteBase` で検証する。CV CreatorのUI検証は `effectiveParent` ではなく `_basePrefabAsset` のチェーンを使うため、祖先をVariant Parentに選んだ場合の直接親（読み込み中のBase Prefab）も対象になる。同じ親を持つ既存Variantの上書きは、fileIDが維持され派生Variant・ネスト先・シーンインスタンスのoverrideが保たれることを確認済みのため許可している
- **Standardモードのancestor retarget検証はpath比較**: `PrefabVariantGenerator.GenerateStandardVariant` 内の親一致チェックは `GetPrefabAssetPathOfNearestInstanceRoot(hierarchyInstance)` と `AssetDatabase.GetAssetPath(basePrefabAsset)` のpath比較で行う。UI側の`_basePrefabAsset`取得方法と同じ概念に揃え、Nested Prefab rootを起点とした正常generationが`GetCorrespondingObjectFromSource`の戻り値差で誤拒否されないようにする。
