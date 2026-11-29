# CLAUDE.md

このファイルはClaude Code (claude.ai/code) がこのリポジトリで作業する際のガイダンスを提供します。

## 言語ルール

- **コーディング**: 英語で行う（コード、コメント、変数名、XMLドキュメント等すべて英語）
- **作業・会話**: ユーザーとのやり取りや作業説明は日本語で行う
- **コミットメッセージ**: 英語でConventional Commits形式に従う（例: `feat:`, `fix:`, `refactor:`）

## プロジェクト概要

**Color Variant Prefab Generator** — VRChat衣装のカラーバリエーション用Prefab Variantをマテリアル差し替えで一括生成するUnity Editorパッケージ（`net.kanameliser.color-variant-generator`）。Editor専用、ランタイムコードなし。

- **Unity**: 2022.3以上
- **言語**: C#
- **UIフレームワーク**: UIToolkit（VisualElement + USS）
- **名前空間**: `Kanameliser.ColorVariantGenerator`
- **アセンブリ**: `Kanameliser.ColorVariantGenerator.Editor`（Editorプラットフォーム限定）
- **オプション依存**: NDMF 1.11.0+（日本語ローカライズ用、`CVG_HAS_NDMF`コンパイルシンボルで検出）

## ビルド・開発

外部ビルドシステムなし — Unity Editorで直接開発する。

- **メニューパス**: `Tools/Color Variant Prefab Generator/Creator` および `Batch Generator`
- **テスト** — `Editor/Tests/`にEditModeテスト（Unity Test Runner、`UNITY_INCLUDE_TESTS`時のみコンパイル）。Core層のマッチング・スロット対応の提案と、Batch Generatorの手動修正の適用ロジックが対象。UIは手動検証。テストはリリースパッケージから除外される
- **手動確認用のテストPrefab** — `Tools/Color Variant Prefab Generator/Dev/Test Fixtures`（`Editor/Tests/Fixtures/`、テストアセンブリ内）で、正常系・異常系のケースごとのPrefabを`Assets/CVGTestFixtures/`に生成する。ケースごとにBatch Generatorへの読み込み（`BatchGeneratorWindow.OpenWith`）と、NDMFアバタールート付きのテスト用アバターのシーン配置ができ、期待する結果も表示される
- **ログ接頭辞**: `[Color Variant Generator]`

### リリースパッケージ

GitHub Actionsワークフロー（`.github/workflows/release.yml`）で `vpm-packager` を使用してzip/unitypackageを生成。vpm-packagerは`.github/`と`~`末尾のみ自動除外し、`.npmignore`等は非対応のため、ワークフロー内でビルド前に開発用ファイルを削除している。開発用ファイルを追加した場合はワークフローの除外リストも更新すること。

## アーキテクチャ

3層構成、依存方向は一方向:

```
UI層 (CreatorWindow, BatchGeneratorWindow)
  ↓
Core層 (PrefabScanner, RendererMatcher, SlotMappingAnalyzer, PrefabVariantGenerator, VariantAnalyzer)
  ↓
Localization層 (Localization.cs — #if CVG_HAS_NDMF で条件分岐)
```

### Core層 (`Editor/Core/`)

すべてstatic class、UI非依存:

- **ColorVariantData.cs** — 共通データモデル（`MaterialSlotIdentifier`, `MaterialOverride`, `ScannedMaterialSlot`, `RendererMatchResult`, `GenerationResult`等）
- **PrefabScanner** — Prefab/Hierarchyインスタンスから全Rendererとマテリアルスロットをスキャン
- **RendererMatcher** — 5段階優先度マッチングアルゴリズム（P1: 完全パス一致、P2: 同深度+同名、P3: 同名（深度不問）、P4: 大文字小文字無視、P5: 類似名）。P1-P4で`slotIndex`+`rendererType`のハードフィルター。P5は同型優先＋cross-type fallback。タイブレーク: マテリアル名一致 → 階層パス類似度 → 深度近接 → レーベンシュタイン距離。`CompareRenderers`は省略可能なスロット対応表を受け取り、Rendererペア単位でスロットを組み直してから差分を取る（省略時は従来どおり）。設計詳細は [docs/matching-algorithm-design.md](docs/matching-algorithm-design.md) を参照
- **SlotMappingAnalyzer** — Rendererペアのスロット順の違いを検出し、対応を提案（マテリアルアセット一致 → 名前一致 → 類似名。辞書は使わない）
- **PrefabVariantGenerator** — マテリアルのみのオーバーライドでPrefab Variantを生成。常に新規インスタンスから生成（プレビューからは生成しない）
- **VariantAnalyzer** — 既存Prefab Variantを解析し、ベース名のトークンを除去してバリアント名を導出（`DeriveVariantName` / `StripCommonAffixTokens`）

### UI層 (`Editor/UI/`)

両ウィンドウとも**partial class**でUIセクションごとに分割:

- **CreatorWindow** (`Creator/`) — 5ファイル: メインライフサイクル、BasePrefab、MaterialSlots、Preview、Output
- **BatchGeneratorWindow** (`BatchGenerator/`) — 6ファイル: メインライフサイクル、VariantList、SlotMapping、Matching、Preview、Output。プレビュー対象の選択ポップアップは`SceneInstancePickerWindow.cs`。マッチング結果の手動修正は`BatchMatchDecisions.cs`の`MatchDecisionSet`で保持し、再マッチングのたびに再適用する
- **MaterialBrowserPanel** (`Creator/`) — グリッド/リスト切替のマテリアルブラウザー（非同期サムネイル読み込み）
- **EditorUIUtility** — 共有定数・ユーティリティ（命名テンプレート、重複名解決、パスユーティリティ等）

### NDMFプレビュー (`Editor/Preview/`)

- **BatchPreview** — Batch GeneratorのNDMFプレビューの入口。NDMF呼び出しをすべてラップし（UIコードは`#if CVG_HAS_NDMF`を直接使わない）、NDMFがない場合は何もしない
- **ColorVariantPreviewFilter / ColorVariantPreviewPlugin** — `#if CVG_HAS_NDMF`。ResolvingフェーズのIRenderFilterで、ほかのNDMFプレビューより上流に適用する。NDMF 1.11で使えるAPIのみ使用（`RenderGroup.WithData`は不可）
- 対象は、Previewセクションで利用者が指定したシーン上のベースPrefab（またはその派生Variant）のインスタンスだけ。シーン上のものを自動で対象にはしない。衣装専用ではないため、アバタールート配下かどうかは問わない

### Localization層 (`Editor/Localization/`)

- `Localization.cs`が全NDMF呼び出しをラップ — UIコードは`#if CVG_HAS_NDMF`を直接使わない
- 翻訳ファイル: GNU gettext `.po`形式（`en-us.po`, `ja-jp.po`）
- NDMFなし: `LocalizationAsset`リフレクションによる英語のみフォールバック

## コーディング規約

- public/internal APIにはXMLドキュメントコメント
- エラーハンドリング: try-catch + `Debug.LogError` / `Debug.LogWarning`
- Undo対応: ユーザー操作は`Undo.RecordObject` / `Undo.SetCurrentGroupName`で対応
- アセットパスはフォワードスラッシュに正規化
- USSスタイルシートは対応するウィンドウファイルと同ディレクトリに配置。複数ウィンドウで共有するスタイルは `Editor/UI/Common.uss` に集約する
- ドキュメント・CHANGELOGはバイリンガル（英語 + 日本語）
- 日本語テキストでは英語技術用語（Renderer, Variant, Prefab等）はそのまま英語で記載し、無理にカタカナに変換しない
- asmdefの`versionDefines`ではNuGetスタイルの範囲記法を使用する（例: `[1.11.0,2.0.0)`）。比較演算子（`>=1.11.0`）は不可

## 作業ルール

- ファイルのレビューや編集時は、最初に見つけた1ファイルで終わらず関連ファイルをすべて確認する。とくにUSS、`.po`、ローカライズ関連は全ファイルをチェックする
- UI変更時は、既存のレイアウトパターンやスタイル規約を先に読み取ってから実装する。新しいUI要素は既存パターンに合わせる
- ドキュメント更新時は変更箇所に直接関係するセクションのみ更新する。スコープを勝手に広げない
- UIコンテナーに要素を追加する際は、`ElementAt()` / `Children`等のインデックスベースの参照が壊れないか確認する
- Prefab instanceを扱う際、rootと配下GameObjectで挙動が変わるUnity APIに注意する。Base Prefab fieldのようにPrefabインスタンスのrootを要求する場合は`PrefabUtility.GetNearestPrefabInstanceRoot(go) == go`で判定する（`IsOutermostPrefabInstanceRoot`はNested Prefab rootも拒否してしまう）。Asset取得も`GetCorrespondingObjectFromSource`ではなく`GetPrefabAssetPathOfNearestInstanceRoot` + `LoadAssetAtPath`のpathベースで揃える。Generator側のparent検証など他の経路で同じ概念を扱う場合も同じpath比較に揃える
- CV Creatorのマテリアルbaselineは`_originalMaterials`（UI差分・Prefab asset側baseline用）と`_previewOriginalMaterials`（scene復元用）の二重管理。pre-existing overrideがあるslotではこの2つが異なる値を持つ。preview/clear周辺のロジックを変更するときは、操作の意味論（scan時点に戻すのか、UI上のoverrideを消すのか）に応じてどちらのbaselineが正しいかを確認する。詳細は[docs/architecture.md](docs/architecture.md)の「設計上の注意点」を参照
- rescan（`ScanMaterialSlotsInternal(preserveOverrides: true)`）では既存slotの`_originalMaterials` / `_previewOriginalMaterials`を前回scanから引き継ぎ、新規追加slotだけ発見時点のmaterialをbaselineにする。Material BrowserのrefreshやHierarchy構造変更でrescanが走っても、既存slotの外部編集（Inspector / Scene drag-drop）はbaselineに吸収せずoverride差分として扱う。一方、`isToolMadeOverride`分類は`_previewActive`をrescan前に保存した`wasPreviewActive`で必ずガードする。これを外すとSync経由で取り込まれた外部編集をtool-madeと誤分類してSelective Revertが破壊する

## 主要ドキュメント

- `package.json` — VPMパッケージマニフェスト（バージョン・依存関係管理）
- [docs/architecture.md](docs/architecture.md) — コードアーキテクチャ詳細
- [docs/specification.md](docs/specification.md) — プロダクトレベルの機能仕様・UIワークフロー
