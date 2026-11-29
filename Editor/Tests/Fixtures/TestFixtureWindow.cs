using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    /// <summary>
    /// Development-only window that generates Prefab fixtures for checking the Batch Generator
    /// (slot mapping, manual match fixes, NDMF preview) by hand in the editor. Each case can be
    /// loaded into the Batch Generator and placed in the scene inside a test avatar.
    /// Lives in the test assembly, so it is compiled only with UNITY_INCLUDE_TESTS and is not
    /// shipped in release packages.
    /// </summary>
    internal class TestFixtureWindow : EditorWindow
    {
        private const string RootFolder = "Assets/CVGTestFixtures";
        private const string MaterialFolder = RootFolder + "/_Materials";

        private Vector2 _scroll;

        [MenuItem("Tools/Color Variant Prefab Generator/Dev/Test Fixtures", priority = 2000)]
        private static void Open()
        {
            GetWindow<TestFixtureWindow>("CVGテスト用Prefab");
        }

        private void OnGUI()
        {
            bool generated = AssetDatabase.IsValidFolder(RootFolder);

            EditorGUILayout.HelpBox(
                "テスト用のPrefabを" + RootFolder + "に生成します。" +
                "ケースをBatch Generatorで開き、テスト用アバターをシーンに配置して、「期待する結果」と見比べてください。" +
                "プレビューは、Batch Generatorの「プレビュー」を開き、対象にシーン上のベースPrefabのインスタンス（▼から選択）を指定して、◀▶で切り替えます。" +
                "アバター配下である必要はありません（テスト用アバターは実際の使い方に近づけるためのものです）。",
                MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(generated ? "すべて再生成" : "すべて生成", GUILayout.Height(24)))
                    GenerateAll();
                using (new EditorGUI.DisabledScope(!generated))
                {
                    if (GUILayout.Button("すべて削除", GUILayout.Height(24), GUILayout.Width(100)) &&
                        EditorUtility.DisplayDialog("CVGテスト用Prefab", $"{RootFolder}を削除しますか？", "削除", "キャンセル"))
                    {
                        AssetDatabase.DeleteAsset(RootFolder);
                    }
                }
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            string currentCategory = null;
            for (int i = 0; i < Cases.Length; i++)
            {
                var c = Cases[i];
                if (c.category != currentCategory)
                {
                    currentCategory = c.category;
                    EditorGUILayout.Space(8);
                    EditorGUILayout.LabelField(currentCategory, EditorStyles.boldLabel);
                }
                DrawCase(c, i, generated);
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawCase(FixtureCase c, int index, bool generated)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"{c.id}  {c.title}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(c.setup, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("期待する結果：", EditorStyles.miniBoldLabel);
                EditorGUILayout.LabelField(c.expected, EditorStyles.wordWrappedMiniLabel);

                using (new EditorGUI.DisabledScope(!generated))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Batch Generatorで開く"))
                        OpenInBatchGenerator(c);
                    if (GUILayout.Button(c.placeInsideAvatar ? "テスト用アバターをシーンに配置" : "シーンに配置（アバターなし）"))
                        PlaceInScene(c, index);
                }
            }
        }

        // ────────────────────────────────────────────────
        // Actions
        // ────────────────────────────────────────────────

        private static void GenerateAll()
        {
            if (AssetDatabase.IsValidFolder(RootFolder))
            {
                if (!EditorUtility.DisplayDialog("CVGテスト用Prefab",
                        $"{RootFolder}を削除して再生成しますか？シーンに配置した古いインスタンスはMissingになります。",
                        "再生成", "キャンセル"))
                    return;
                AssetDatabase.DeleteAsset(RootFolder);
            }

            try
            {
                CreateFolder(RootFolder);
                CreateFolder(MaterialFolder);
                var builder = new FixtureBuilder();
                for (int i = 0; i < Cases.Length; i++)
                {
                    EditorUtility.DisplayProgressBar("CVGテスト用Prefab", Cases[i].id, (float)i / Cases.Length);
                    builder.BeginCase(Cases[i]);
                    Cases[i].build(builder);
                    builder.SaveAvatar();
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[Color Variant Generator] Generated {Cases.Length} test fixture cases under {RootFolder}.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Color Variant Generator] Failed to generate test fixtures: {ex}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static void OpenInBatchGenerator(FixtureCase c)
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FixtureBuilder.BasePath(c));
            var sources = AssetDatabase.FindAssets("t:Prefab", new[] { FixtureBuilder.SourceFolder(c) })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(p => p != null)
                .ToList();

            if (basePrefab == null || sources.Count == 0)
            {
                EditorUtility.DisplayDialog("CVGテスト用Prefab", $"{c.id}のPrefabが見つかりません。先に生成してください。", "OK");
                return;
            }

            BatchGeneratorWindow.OpenWith(basePrefab, sources);
        }

        private static void PlaceInScene(FixtureCase c, int index)
        {
            string path = c.placeInsideAvatar ? FixtureBuilder.AvatarPath(c) : FixtureBuilder.BasePath(c);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("CVGテスト用Prefab", $"{path}が見つかりません。先に生成してください。", "OK");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.position = new Vector3(index * 1.5f, 0, 0);
            Undo.RegisterCreatedObjectUndo(instance, $"{c.id}を配置");

            if (c.alsoPlaceInactiveInAvatar)
            {
                var avatar = AssetDatabase.LoadAssetAtPath<GameObject>(FixtureBuilder.AvatarPath(c));
                if (avatar != null)
                {
                    var hidden = (GameObject)PrefabUtility.InstantiatePrefab(avatar);
                    hidden.name += "（衣装非表示）";
                    hidden.transform.position = new Vector3(index * 1.5f, 0, 1.5f);
                    foreach (Transform child in hidden.transform) child.gameObject.SetActive(false);
                    Undo.RegisterCreatedObjectUndo(hidden, $"{c.id}を配置");
                }
            }

            Selection.activeGameObject = instance;
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        private static void CreateFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) CreateFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ────────────────────────────────────────────────
        // Fixture model
        // ────────────────────────────────────────────────

        /// <summary>Logical outfit parts. Each part always sits at the same place, whatever its slot index.</summary>
        private enum Part { Knit, Skirt, Button, Frill, Hat, Single }

        private static readonly Dictionary<Part, (Vector3 center, Vector3 size)> PartShapes =
            new Dictionary<Part, (Vector3, Vector3)>
            {
                [Part.Knit] = (new Vector3(0, 1.25f, 0), new Vector3(0.5f, 0.35f, 0.3f)),
                [Part.Skirt] = (new Vector3(0, 0.85f, 0), new Vector3(0.6f, 0.4f, 0.4f)),
                [Part.Button] = (new Vector3(0, 1.25f, 0.17f), new Vector3(0.1f, 0.1f, 0.04f)),
                [Part.Frill] = (new Vector3(0, 0.6f, 0), new Vector3(0.7f, 0.1f, 0.45f)),
                [Part.Hat] = (new Vector3(0, 1.65f, 0), new Vector3(0.4f, 0.2f, 0.4f)),
                [Part.Single] = (new Vector3(0, 1.0f, 0), new Vector3(0.3f, 0.3f, 0.3f)),
            };

        /// <summary>One Renderer of an outfit: where it lives, its submesh order and its materials.</summary>
        private struct RendererSpec
        {
            public string path;
            public string meshName;
            public Part[] parts;
            public Material[] materials;
            public bool meshRendererWithoutMesh;
            public Vector3 offset;
        }

        private class FixtureCase
        {
            public string id;
            public string category;
            public string title;
            public string setup;
            public string expected;
            public bool placeInsideAvatar = true;
            public bool alsoPlaceInactiveInAvatar;
            public Action<FixtureBuilder> build;
        }

        /// <summary>
        /// Creates the assets of one case: meshes, Prefabs (Base, sources, others) and a test avatar
        /// Prefab that nests the base Prefab under an NDMF avatar root.
        /// </summary>
        private class FixtureBuilder
        {
            private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
            private readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();
            private FixtureCase _case;
            private GameObject _base;

            public static string CaseFolder(FixtureCase c) => $"{RootFolder}/{c.id}";
            public static string SourceFolder(FixtureCase c) => $"{CaseFolder(c)}/Sources";
            public static string BasePath(FixtureCase c) => $"{CaseFolder(c)}/{c.id}_Base.prefab";
            public static string AvatarPath(FixtureCase c) => $"{CaseFolder(c)}/Scene/{c.id}_TestAvatar.prefab";

            public void BeginCase(FixtureCase c)
            {
                _case = c;
                _base = null;
                _meshes.Clear();
                CreateFolder(CaseFolder(c));
                CreateFolder(SourceFolder(c));
                CreateFolder($"{CaseFolder(c)}/Other");
                CreateFolder($"{CaseFolder(c)}/Meshes");
                CreateFolder($"{CaseFolder(c)}/Scene");
            }

            /// <summary>Returns a shared material asset, creating it on first use.</summary>
            public Material Mat(string name, Color color)
            {
                if (_materials.TryGetValue(name, out var existing)) return existing;
                var material = new Material(Shader.Find("Standard")) { name = name, color = color };
                AssetDatabase.CreateAsset(material, $"{MaterialFolder}/{name}.mat");
                _materials[name] = material;
                return material;
            }

            public static RendererSpec Spec(string path, string meshName, Part[] parts, params Material[] materials) =>
                new RendererSpec { path = path, meshName = meshName, parts = parts, materials = materials };

            /// <summary>Saves the base Prefab (the "new base" of the Batch Generator).</summary>
            public GameObject Base(params RendererSpec[] renderers)
            {
                _base = SaveOutfit(BasePath(_case), $"{_case.id}_Base", renderers);
                return _base;
            }

            /// <summary>Saves a regular Prefab used as a source.</summary>
            public GameObject Source(string name, params RendererSpec[] renderers) =>
                SaveOutfit($"{SourceFolder(_case)}/{name}.prefab", name, renderers);

            /// <summary>Saves a regular Prefab that is not itself a source (e.g. another avatar's base).</summary>
            public GameObject Other(string name, params RendererSpec[] renderers) =>
                SaveOutfit($"{CaseFolder(_case)}/Other/{name}.prefab", name, renderers);

            /// <summary>Saves a Prefab Variant of <paramref name="parent"/> as a source, with material overrides.</summary>
            public GameObject SourceVariant(GameObject parent, string name, params (string path, int slot, Material material)[] overrides)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(parent);
                try
                {
                    instance.name = name;
                    foreach (var (path, slot, material) in overrides)
                    {
                        var renderer = instance.transform.Find(path).GetComponent<Renderer>();
                        var materials = renderer.sharedMaterials;
                        materials[slot] = material;
                        renderer.sharedMaterials = materials;
                    }
                    return PrefabUtility.SaveAsPrefabAsset(instance, $"{SourceFolder(_case)}/{name}.prefab");
                }
                finally
                {
                    Object.DestroyImmediate(instance);
                }
            }

            /// <summary>Saves the test avatar: an NDMF avatar root with the base Prefab nested inside.</summary>
            public void SaveAvatar()
            {
                if (_base == null) return;

                var root = new GameObject($"{_case.id}_TestAvatar");
                try
                {
                    var avatarRootType =
                        Type.GetType("nadena.dev.ndmf.runtime.components.NDMFAvatarRoot, nadena.dev.ndmf.runtime") ??
                        Type.GetType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor, VRC.SDK3A");
                    if (avatarRootType != null)
                        root.AddComponent(avatarRootType);
                    else
                        Debug.LogWarning("[Color Variant Generator] No avatar root component found; NDMF preview will not show on test avatars.");

                    var outfit = (GameObject)PrefabUtility.InstantiatePrefab(_base);
                    outfit.transform.SetParent(root.transform, false);
                    PrefabUtility.SaveAsPrefabAsset(root, AvatarPath(_case));
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }

            private GameObject SaveOutfit(string assetPath, string rootName, RendererSpec[] renderers)
            {
                var root = new GameObject(rootName);
                try
                {
                    foreach (var spec in renderers)
                    {
                        var go = GetOrCreatePath(root.transform, spec.path).gameObject;
                        go.transform.localPosition = spec.offset;
                        if (spec.meshRendererWithoutMesh)
                        {
                            go.AddComponent<MeshRenderer>().sharedMaterials = spec.materials;
                            continue;
                        }

                        var mesh = GetMesh(spec.meshName, spec.parts);
                        var renderer = go.AddComponent<SkinnedMeshRenderer>();
                        renderer.sharedMesh = mesh;
                        renderer.localBounds = mesh.bounds;
                        renderer.sharedMaterials = spec.materials;
                    }
                    return PrefabUtility.SaveAsPrefabAsset(root, assetPath);
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }

            /// <summary>Meshes are shared by name within a case, like several Prefabs built from one FBX.</summary>
            private Mesh GetMesh(string name, Part[] parts)
            {
                if (_meshes.TryGetValue(name, out var existing)) return existing;
                var mesh = BuildMesh(name, parts);
                AssetDatabase.CreateAsset(mesh, $"{CaseFolder(_case)}/Meshes/{name}.asset");
                _meshes[name] = mesh;
                return mesh;
            }

            private static Transform GetOrCreatePath(Transform root, string path)
            {
                var current = root;
                foreach (var segment in path.Split('/'))
                {
                    var child = current.Find(segment);
                    if (child == null)
                    {
                        child = new GameObject(segment).transform;
                        child.SetParent(current, false);
                    }
                    current = child;
                }
                return current;
            }

            /// <summary>One box per part; the submesh order follows <paramref name="parts"/>.</summary>
            private static Mesh BuildMesh(string name, Part[] parts)
            {
                var vertices = new List<Vector3>();
                var normals = new List<Vector3>();
                var submeshes = new List<int[]>();
                foreach (var part in parts)
                {
                    var (center, size) = PartShapes[part];
                    submeshes.Add(AddBox(vertices, normals, center, size));
                }

                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.subMeshCount = submeshes.Count;
                for (int i = 0; i < submeshes.Count; i++)
                    mesh.SetTriangles(submeshes[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }

            private static int[] AddBox(List<Vector3> vertices, List<Vector3> normals, Vector3 center, Vector3 size)
            {
                var half = size * 0.5f;
                var triangles = new List<int>();
                var axes = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var normal in axes)
                {
                    // Two tangents spanning the face, ordered so the face winds clockwise seen from outside
                    var u = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up);
                    var v = Vector3.Cross(u, normal);
                    int start = vertices.Count;
                    foreach (var (a, b) in new[] { (-1, -1), (-1, 1), (1, 1), (1, -1) })
                    {
                        var p = normal + u * a + v * b;
                        vertices.Add(center + Vector3.Scale(p, half));
                        normals.Add(normal);
                    }
                    triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                }
                return triangles.ToArray();
            }
        }

        // ────────────────────────────────────────────────
        // Cases
        // ────────────────────────────────────────────────

        private static readonly Color White = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color Gray = new Color(0.45f, 0.45f, 0.45f);
        private static readonly Color Gold = new Color(1f, 0.8f, 0.2f);
        private static readonly Color Red = new Color(0.9f, 0.1f, 0.1f);
        private static readonly Color DarkRed = new Color(0.4f, 0.02f, 0.05f);
        private static readonly Color Blue = new Color(0.15f, 0.35f, 1f);
        private static readonly Color Pink = new Color(1f, 0.6f, 0.75f);

        private static readonly Part[] KnitSkirtButton = { Part.Knit, Part.Skirt, Part.Button };
        private static readonly Part[] SkirtKnitButton = { Part.Skirt, Part.Knit, Part.Button };

        private const string ColorLegend =
            "色：ニット（上の箱）のベースは白、スカート（下の箱）のベースはグレー、ボタンは金。" +
            "Red：ニットが明るい赤、スカートが暗い赤。Blue：ニットが青。";

        private static readonly FixtureCase[] Cases =
        {
            new FixtureCase
            {
                id = "N1", category = "正常系", title = "両アバターでスロット順が同じ",
                setup = "ベースAとアバターBは別メッシュで、スロット順は同じ[Knit, Skirt, Button]、マテリアルは共通。ソースはBのPrefab Variant（Red、Blue）。" + ColorLegend,
                expected = "スロット対応：「スロット順の違いは検出されませんでした（2 Renderer）」と表示され、一覧は閉じている（確認待ちなし）。Red：オーバーライド3件（Body/0、Body/1、Hat/0、すべてP1）。Blue：1件。プレビュー：Redはニットが赤・スカートが暗い赤・帽子が赤、Blueはニットだけ青。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    var hat = b.Mat("Hat_Base", White);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", KnitSkirtButton, knit, skirt, button),
                        FixtureBuilder.Spec("Hat", "Hat_A", new[] { Part.Hat }, hat));
                    var avatarB = b.Other("N1_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, knit, skirt, button),
                        FixtureBuilder.Spec("Hat", "Hat_B", new[] { Part.Hat }, hat));
                    b.SourceVariant(avatarB, "N1_Outfit_B_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)), ("Hat", 0, b.Mat("Hat_Red", Red)));
                    b.SourceVariant(avatarB, "N1_Outfit_B_Blue", ("Body", 0, b.Mat("Knit_Blue", Blue)));
                }
            },
            new FixtureCase
            {
                id = "N2", category = "正常系", title = "スロット順が異なる（マテリアル共通）",
                setup = "ベースAのBodyメッシュは[Skirt, Knit, Button]、アバターBは[Knit, Skirt, Button]。マテリアルは同じアセット。ソースはBのPrefab Variant（Redはニット・スカート・帽子を色替え、Blueはニットのみ）。帽子（Hat）はスロット順が同じ。" + ColorLegend,
                expected = "スロット対応の一覧が「スロット順が異なる可能性があるRenderer：1件（確認待ち）」という警告色の見出しで自動的に開き、Body → Body（確認待ち・2 Variants）も展開されている。提案は[0]←1、[1]←0、[2]←2で、すべて✓。適用前のプレビューは誤り（Red：スカートが明るい赤・ニットが暗い赤、Blue：スカートが青・ニットがグレー）。確認せずに生成すると、確認待ちを含む警告ダイアログが1つ出る。「提案を適用」後：RedはBody/0→Body/1とBody/1→Body/0（⇄付き）とHat、Blueはニットだけ（Body/0→Body/1 ⇄）。プレビューが正しくなる。「インデックス順に戻す」で誤った結果に戻る。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    var hat = b.Mat("Hat_Base", White);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", SkirtKnitButton, skirt, knit, button),
                        FixtureBuilder.Spec("Hat", "Hat_A", new[] { Part.Hat }, hat));
                    var avatarB = b.Other("N2_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, knit, skirt, button),
                        FixtureBuilder.Spec("Hat", "Hat_B", new[] { Part.Hat }, hat));
                    b.SourceVariant(avatarB, "N2_Outfit_B_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)), ("Hat", 0, b.Mat("Hat_Red", Red)));
                    b.SourceVariant(avatarB, "N2_Outfit_B_Blue", ("Body", 0, b.Mat("Knit_Blue", Blue)));
                }
            },
            new FixtureCase
            {
                id = "N3", category = "正常系", title = "スロット順が異なる＋アバター専用マテリアル（_Kipfel）",
                setup = "ベースAは専用のマテリアルアセット（*_Kipfel）を[Skirt, Knit, Button]の順で使う。アバターBは共通マテリアルを[Knit, Skirt, Button]の順で使う。ソースはBのRed Variant。",
                expected = "Body → Bodyが確認待ちになり、提案は[0]←1、[1]←0、[2]←2で≈が付く（_Kipfelを除いた名前で一致）。適用後：ニット＝Knit_Red、スカート＝Skirt_Red。ボタンもButton_Gold_Kipfel→Button_Goldに上書きされる。これは既存の動作で、ベースがアバター専用マテリアルを使っていると、色替えしていないスロットも上書きされる（今回は対象外）。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", SkirtKnitButton,
                        b.Mat("Skirt_Base_Kipfel", Gray), b.Mat("Knit_Base_Kipfel", White), b.Mat("Button_Gold_Kipfel", Gold)));
                    var avatarB = b.Other("N3_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, knit, skirt, button));
                    b.SourceVariant(avatarB, "N3_Outfit_B_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)));
                }
            },
            new FixtureCase
            {
                id = "N4", category = "正常系", title = "ベースにだけスロットがある",
                setup = "ベースAのBodyは[Skirt, Frill, Knit, Button]（下にピンクのフリル）、アバターBは[Knit, Skirt, Button]。ソースはBのRed Variant。",
                expected = "Body → Bodyが確認待ちになり、提案は[0]←1、[1]（ベースのまま）、[2]←0、[3]←2。適用前のプレビューは、スカートが赤・フリルが暗い赤・ニットが金。適用後：ニット＝赤、スカート＝暗い赤、フリルはピンクのまま、ボタンはオーバーライドなし。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", new[] { Part.Skirt, Part.Frill, Part.Knit, Part.Button },
                        skirt, b.Mat("Frill_Pink", Pink), knit, button));
                    var avatarB = b.Other("N4_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, knit, skirt, button));
                    b.SourceVariant(avatarB, "N4_Outfit_B_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)));
                }
            },
            new FixtureCase
            {
                id = "N5", category = "正常系", title = "Variantでない通常のPrefabがソース",
                setup = "ソースは通常のPrefab（Outfit_B_Red／Outfit_B_Blue）で、1つのBodyメッシュ[Knit, Skirt, Button]を共有。ベースAは[Skirt, Knit, Button]。",
                expected = "Variant名は「Red」「Blue」。確認待ちは両Variantで共有の1件（2 Variants）で、提案は[0]←1、[1]←0、[2]←2。手がかりの印は最初のソース（Blue）から付く：[0]✓（Skirt_Baseを共有）、[1]≈（Knit_BlueとKnit_Base）、[2]✓。適用後：Redはニットとスカート、Blueはニットだけがオーバーライドされる。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", SkirtKnitButton, skirt, knit, button));
                    b.Source("Outfit_B_Red", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, b.Mat("Knit_Red", Red), b.Mat("Skirt_Red", DarkRed), button));
                    b.Source("Outfit_B_Blue", FixtureBuilder.Spec("Body", "Body_B", KnitSkirtButton, b.Mat("Knit_Blue", Blue), skirt, button));
                }
            },
            new FixtureCase
            {
                id = "N6", category = "正常系", title = "ソースがベース自身のVariant",
                setup = "ソースはベースAのPrefab Variant（同じメッシュ）。",
                expected = "スロット対応：「スロット順の違いは検出されませんでした（1 Renderer）」。一覧を開いても、Bodyのペアには手がかりの印が付かない。マッチングはすべてP1（0.4.1と同じ）。ソースのN6_Base_Redをシーンに置くと、ベースから派生したVariantのインスタンスとしてプレビューの対象に指定でき、「ベース」を選ぶと元の色で表示される。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    var a = b.Base(FixtureBuilder.Spec("Body", "Body_A", KnitSkirtButton, knit, skirt, button));
                    b.SourceVariant(a, "N6_Base_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)));
                    b.SourceVariant(a, "N6_Base_Blue", ("Body", 0, b.Mat("Knit_Blue", Blue)));
                }
            },
            new FixtureCase
            {
                id = "N7", category = "正常系", title = "カラーバリアント側にだけスロットがある",
                setup = "ベースAのBodyは[Skirt, Knit, Button]で、フリルは別のRenderer（Frill）。アバターBのBodyは[Knit, Skirt, Frill, Button]で、フリルがBodyの3番目のスロットにある。ソースはBのRed Variant（ニット・スカート・フリルを色替え）。",
                expected = "Body → Bodyが確認待ちになり、提案は[0]←1、[1]←0、[2]←3。一覧の下に「使われないカラーバリアント側のスロット：2: Frill_Pink」と出る。適用前はBody/3（Button_Gold）が未一致。それを除外してから「インデックス順のまま」を押しても、除外は残る。続けて「提案を適用」すると、Body/2（Frill_Red）が未一致として出る（色が黙って失われない）。そのドロップダウンでFrill/0に割り当てると、プレビューでフリルが赤になる。Body/0かBody/1を選ぶと、対応表で埋まっているため選択が戻り、警告ボックスが出る（次の操作で消える）。「インデックス順に戻す」を押しても、Frill/0への割り当ては残る。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    var frill = b.Mat("Frill_Pink", Pink);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", SkirtKnitButton, skirt, knit, button),
                        FixtureBuilder.Spec("Frill", "Frill_A", new[] { Part.Frill }, frill));
                    var avatarB = b.Other("N7_Outfit_B", FixtureBuilder.Spec("Body", "Body_B",
                        new[] { Part.Knit, Part.Skirt, Part.Frill, Part.Button }, knit, skirt, frill, button));
                    b.SourceVariant(avatarB, "N7_Outfit_B_Red", ("Body", 0, b.Mat("Knit_Red", Red)), ("Body", 1, b.Mat("Skirt_Red", DarkRed)), ("Body", 2, b.Mat("Frill_Red", Red)));
                }
            },
            new FixtureCase
            {
                id = "E1", category = "異常系・境界ケース", title = "スロット順が異なり、名前が手がかりにならない",
                setup = "ベースAは[Skirt, Knit]でマテリアルはM_Bottom／M_Top、アバターBは[Knit, Skirt]でCloth01／Cloth02（すべて別アセット）。ソースはBのRed Variant（Red01／Red02）。",
                expected = "確認待ちは出ず（検出できない）、プレビューでは色が入れ替わる。「スロット対応」の一覧（閉じている）を開いてBody → Body（差異なし）を開き、[0]←1、[1]←0に設定すると、状態が手動設定になり、各行に?が付き、プレビューが正しくなる（ニットが赤、スカートが暗い赤）。",
                build = b =>
                {
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", new[] { Part.Skirt, Part.Knit }, b.Mat("M_Bottom", Gray), b.Mat("M_Top", White)));
                    var avatarB = b.Other("E1_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", new[] { Part.Knit, Part.Skirt }, b.Mat("Cloth01", White), b.Mat("Cloth02", Gray)));
                    b.SourceVariant(avatarB, "E1_Outfit_B_Red", ("Body", 0, b.Mat("Red01", Red)), ("Body", 1, b.Mat("Red02", DarkRed)));
                }
            },
            new FixtureCase
            {
                id = "E2", category = "異常系・境界ケース", title = "同名Renderer・未一致スロット・手動修正",
                setup = "ベースAにはJacket/MeshとBoots/Meshがあり、どちらも同じマテリアルCloth_Base（修正前はどちらも「Mesh/0 [Cloth_Base]」と表示されていた）。ソース（Red、Blue）には同じ2つに加えて、AにはないRibbon（Renderer）がある。",
                expected = "両VariantでRibbon/0が未一致になる。そのドロップダウンには2つのスロットがフルパス（Jacket∕Mesh∕0とBoots∕Mesh∕0。サブメニューには分かれず1行ずつ）で表示され、それぞれ正しいスロットに割り当てられる。RibbonをBoots/Mesh/0に割り当てると、Bootsの行が未一致に移る。Ribbonを除外すると「除外（1）」に入り、「戻す」で戻せる。「リセット」で手動変更が消える。Blue Variantを削除・再追加しても、Redの手動修正は残る。未一致があるまま生成すると、警告ダイアログが1つ出る。",
                build = b =>
                {
                    var cloth = b.Mat("Cloth_Base", White);
                    var box = new[] { Part.Single };
                    b.Base(new RendererSpec { path = "Jacket/Mesh", meshName = "Jacket_A", parts = box, materials = new[] { cloth }, offset = new Vector3(0, 0.3f, 0) },
                        new RendererSpec { path = "Boots/Mesh", meshName = "Boots_A", parts = box, materials = new[] { cloth }, offset = new Vector3(0, -0.6f, 0) });
                    foreach (var (name, color) in new[] { ("Red", Red), ("Blue", Blue) })
                    {
                        b.Source($"Outfit_M_{name}",
                            new RendererSpec { path = "Jacket/Mesh", meshName = "Jacket_M", parts = box, materials = new[] { b.Mat($"Jacket_{name}", color) }, offset = new Vector3(0, 0.3f, 0) },
                            new RendererSpec { path = "Boots/Mesh", meshName = "Boots_M", parts = box, materials = new[] { b.Mat($"Boots_{name}", color) }, offset = new Vector3(0, -0.6f, 0) },
                            new RendererSpec { path = "Ribbon", meshName = "Ribbon_M", parts = new[] { Part.Hat }, materials = new[] { b.Mat($"Ribbon_{name}", color) } });
                    }
                }
            },
            new FixtureCase
            {
                id = "E3", category = "異常系・境界ケース", title = "類似名での誤マッチ（P5）",
                setup = "ベースAにはHair_backだけ、ソースにはHair_frontだけがある。",
                expected = "Hair_front/0 → Hair_back/0が（P5）でマッチする。マッチ済み行のドロップダウンで「（未一致）」にする（行が未一致に移る）か、除外できる。オーバーライド数もそれに合わせて変わる。",
                build = b =>
                {
                    b.Base(FixtureBuilder.Spec("Hair_back", "Hair_A", new[] { Part.Hat }, b.Mat("Hair_Base", White)));
                    b.Source("Outfit_H_Red", FixtureBuilder.Spec("Hair_front", "Hair_H", new[] { Part.Hat }, b.Mat("Hair_Red", Red)));
                }
            },
            new FixtureCase
            {
                id = "E4", category = "異常系・境界ケース", title = "同じマテリアルが複数スロットにある",
                setup = "ベースAとアバターB（別メッシュ）はどちらも[Metal, Knit, Metal]で、Metalは1つの共通マテリアル。ソースはスロット2だけを色替えしたBのGold Variant。",
                expected = "確認待ちは出ない（同点はインデックス順を優先）。オーバーライドはBody/2 → Body/2（Metal → Metal_Gold）の1件だけ。",
                build = b =>
                {
                    var metal = b.Mat("Metal", Gray); var knit = b.Mat("Knit_Base", White);
                    var parts = new[] { Part.Button, Part.Knit, Part.Skirt };
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", parts, metal, knit, metal));
                    var avatarB = b.Other("E4_Outfit_B", FixtureBuilder.Spec("Body", "Body_B", parts, metal, knit, metal));
                    b.SourceVariant(avatarB, "E4_Outfit_B_Gold", ("Body", 2, b.Mat("Metal_Gold", Gold)));
                }
            },
            new FixtureCase
            {
                id = "E5", category = "異常系・境界ケース", title = "空のマテリアルスロットと、メッシュのないMeshRenderer",
                setup = "ベースAにはBody[Knit, Skirt]と、MeshFilterのないMeshRenderer（Plate）がある。ソースはBodyのスロット1が空（None）で、Plateを色替えしている。",
                expected = "コンソールにエラーが出ない。Body/1 → Body/1は[Skirt_Base → ?]と表示されるが、オーバーライド数は2（ニットとPlate）で、空のスロットは適用されない。Plateはスロット対応のペアにならない（「スロット対応」の一覧にも出ない）。",
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray);
                    b.Base(FixtureBuilder.Spec("Body", "Body_A", new[] { Part.Knit, Part.Skirt }, knit, skirt),
                        new RendererSpec { path = "Plate", meshRendererWithoutMesh = true, materials = new[] { b.Mat("Plate_Base", White) } });
                    b.Source("Outfit_P_Red", FixtureBuilder.Spec("Body", "Body_P", new[] { Part.Knit, Part.Skirt }, b.Mat("Knit_Red", Red), null),
                        new RendererSpec { path = "Plate", meshRendererWithoutMesh = true, materials = new[] { b.Mat("Plate_Red", Red) } });
                }
            },
            new FixtureCase
            {
                id = "E6", category = "異常系・境界ケース", title = "プレビューの対象指定（アバター外・非表示の衣装）",
                setup = "ベースAをアバターに入れずにシーンへ直接置き、その後ろに衣装を非表示にしたテスト用アバターも置く。",
                expected = "「プレビュー」を開いただけでは何も表示されず、対象を指定するよう案内が出る。▼を押すと、シーン内のE6_Baseのインスタンス2つ（アバター外のものと、非表示のアバター内のもの。非表示のほうは薄く表示）が階層パス付きで一覧に出る。アバター外のほうを選ぶと、そこにだけプレビューが表示される（アバターは不要）。非表示のほうを選ぶと、対象欄の下に「対象が非表示のため、プレビューは表示されません」と警告が出て、その衣装を表示するとプレビューが出る（警告も消える）。テスト用アバターのルート、インスタンス内のBody、Projectのアセットは対象欄にドラッグ＆ドロップできない（カーソルが不可になる）。⊙からそれらを選ぶと、対象欄の下にオレンジの警告ボックスが出て受け付けない。◀▶で「ベース」と「Red（1/1）」が切り替わり、プレビュー中はカラーバリアント一覧のRedの行に印が付く。対象のオブジェクトを削除するか「プレビュー」を閉じると、プレビューが消える。",
                placeInsideAvatar = false,
                alsoPlaceInactiveInAvatar = true,
                build = b =>
                {
                    var knit = b.Mat("Knit_Base", White); var skirt = b.Mat("Skirt_Base", Gray); var button = b.Mat("Button_Gold", Gold);
                    var a = b.Base(FixtureBuilder.Spec("Body", "Body_A", KnitSkirtButton, knit, skirt, button));
                    b.SourceVariant(a, "E6_Base_Red", ("Body", 0, b.Mat("Knit_Red", Red)));
                }
            },
        };
    }
}
