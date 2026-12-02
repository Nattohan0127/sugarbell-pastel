using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SugarbellStudio
{
    internal enum Kind { Folder, Prefab, Material, Image, Model, Scene, Script, Animation, Audio, Camera, Light, UI, Mesh, Object, Favorite }

    [Serializable]
    internal sealed class Preferences
    {
        public bool active = true, hierarchy = true, project = true, icons = true, accents = true, favorites = true;
        public bool tintPanels = true, tintInspector = true;
        public int panelDepth = 2;
        public FolderLook folderLook = FolderLook.Ribbon;
        public int theme;
        public int appearanceVersion = 5;
        public bool colorChrome = true, fontInPanels = true, frames = true;
        public string fontName = "", fontGuid = "";
        public Color accent = new Color32(245, 163, 202, 255);
        public float strength = 0.76f;
        public int hiddenKinds;
        public List<string> pins = new List<string>();
    }

    [InitializeOnLoad]
    internal static class Decorations
    {
        private static readonly string Key = "SugarbellStudio.v02." + Hash128.Compute(Application.dataPath);
        internal static Preferences Settings { get; private set; }
        private static readonly Dictionary<int, Kind> SceneKinds = new Dictionary<int, Kind>();
        private static readonly Dictionary<string, Kind> AssetKinds = new Dictionary<string, Kind>();
        private static readonly HashSet<int> ScenePins = new HashSet<int>();
        private static readonly HashSet<string> AssetPins = new HashSet<string>();
        private static readonly HashSet<string> SelectedAssets = new HashSet<string>();
        private static readonly HashSet<int> Selected = new HashSet<int>();
        private static readonly Dictionary<Kind, Texture2D> Textures = new Dictionary<Kind, Texture2D>();

        static Decorations()
        {
            Settings = new Preferences();
            string json = EditorPrefs.GetString(Key, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    Settings.appearanceVersion = 2;
                    JsonUtility.FromJsonOverwrite(json, Settings);
                    if (Settings.appearanceVersion < 4)
                    {
                        Settings.tintInspector = true;
                        if (((Color32)Settings.accent).Equals(new Color32(186, 155, 247, 255)))
                            Settings.theme = 1;
                        else if (!((Color32)Settings.accent).Equals((Color32)new Preferences().accent))
                            Settings.theme = 4;
                        Settings.appearanceVersion = 4;
                    }
                }
                catch (ArgumentException) { Settings = new Preferences(); }
            }
            if (Settings.appearanceVersion < 5) Settings.appearanceVersion = 5;
            if (Settings.theme < 0 || Settings.theme > 4) Settings.theme = 0;
            if ((int)Settings.folderLook < 0 || Settings.folderLook > FolderLook.Unity) Settings.folderLook = FolderLook.Ribbon;
            if (Settings.pins == null) Settings.pins = new List<string>();
            EditorApplication.hierarchyWindowItemOnGUI += DrawHierarchy;
            EditorApplication.projectWindowItemOnGUI += DrawProject;
            EditorApplication.hierarchyChanged += InvalidateHierarchy;
            EditorApplication.projectChanged += AssetKinds.Clear;
            Undo.postprocessModifications += OnModified;
            EditorApplication.playModeStateChanged += _ => InvalidateHierarchy();
            Selection.selectionChanged += CaptureSelection;
            EditorApplication.delayCall += RebuildPins;
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseTextures;
            CaptureSelection();
        }

        private static void CaptureSelection()
        {
            Selected.Clear();
            foreach (int id in Selection.instanceIDs) Selected.Add(id);
            SelectedAssets.Clear();
            foreach (string guid in Selection.assetGUIDs) SelectedAssets.Add(guid);
        }

        private static UndoPropertyModification[] OnModified(UndoPropertyModification[] modifications)
        {
            SceneKinds.Clear();
            return modifications;
        }

        private static void InvalidateHierarchy()
        {
            SceneKinds.Clear();
            RebuildPins();
        }

        private static void RebuildPins()
        {
            ScenePins.Clear();
            AssetPins.Clear();
            foreach (string pin in Settings.pins)
            {
                if (pin.StartsWith("A:", StringComparison.Ordinal)) AssetPins.Add(pin.Substring(2));
                else if (Resolve(pin) is GameObject go) ScenePins.Add(go.GetInstanceID());
            }
        }

        internal static void Save()
        {
            EditorPrefs.SetString(Key, JsonUtility.ToJson(Settings));
            EditorApplication.RepaintHierarchyWindow();
            EditorApplication.RepaintProjectWindow();
            SugarbellPanelTint.Refresh();
        }

        internal static void ResetAppearance()
        {
            var pins = Settings.pins;
            Settings = new Preferences { pins = pins };
            Save();
        }

        internal static void Erase()
        {
            EditorPrefs.DeleteKey(Key);
            Settings = new Preferences();
            RebuildPins();
            EditorApplication.RepaintHierarchyWindow();
            EditorApplication.RepaintProjectWindow();
            SugarbellPanelTint.Refresh();
        }

        internal static UnityEngine.Object Resolve(string pin)
        {
            if (pin.StartsWith("A:", StringComparison.Ordinal))
            {
                string path = AssetDatabase.GUIDToAssetPath(pin.Substring(2));
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
            }
            return GlobalObjectId.TryParse(pin, out GlobalObjectId id)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) : null;
        }

        internal static string PinKey(UnityEngine.Object obj)
        {
            if (obj == null) return null;
            if (EditorUtility.IsPersistent(obj))
            {
                if (!AssetDatabase.IsMainAsset(obj)) return null;
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(obj));
                return string.IsNullOrEmpty(guid) ? null : "A:" + guid;
            }
            if (!(obj is GameObject go) || !go.scene.IsValid() || string.IsNullOrEmpty(go.scene.path)
                || go.scene.isDirty || EditorApplication.isPlayingOrWillChangePlaymode) return null;
            GlobalObjectId id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) == go ? id.ToString() : null;
        }

        internal static void TogglePin(string key)
        {
            if (key == null) return;
            if (!Settings.pins.Remove(key) && Settings.pins.Count < 200) Settings.pins.Add(key);
            RebuildPins();
            Save();
        }

        internal static Kind Classify(GameObject go)
        {
            if (go.TryGetComponent<Camera>(out _)) return Kind.Camera;
            if (go.TryGetComponent<Light>(out _)) return Kind.Light;
            if (go.transform is RectTransform) return Kind.UI;
            if (go.TryGetComponent<Animator>(out _)) return Kind.Animation;
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go)) return Kind.Prefab;
            if (go.TryGetComponent<Renderer>(out _)) return Kind.Mesh;
            if (go.TryGetComponent<AudioSource>(out _)) return Kind.Audio;
            return Kind.Object;
        }

        internal static Kind Classify(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return Kind.Folder;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".prefab": return Kind.Prefab;
                case ".mat": return Kind.Material;
                case ".png": case ".jpg": case ".jpeg": case ".tga": case ".psd":
                case ".bmp": case ".exr": case ".hdr": case ".tif": case ".tiff": case ".dds": return Kind.Image;
                case ".unity": return Kind.Scene;
                case ".cs": case ".asmdef": return Kind.Script;
                case ".fbx": case ".obj": case ".blend": case ".dae": return Kind.Model;
                case ".anim": case ".controller": case ".overridecontroller": return Kind.Animation;
                case ".wav": case ".mp3": case ".ogg": case ".aiff": return Kind.Audio;
                default: return Kind.Object;
            }
        }

        private static Kind HierarchyKind(int id, GameObject go)
        {
            if (!SceneKinds.TryGetValue(id, out Kind kind)) SceneKinds[id] = kind = Classify(go);
            return kind;
        }

        private static Kind ProjectKind(string guid, string path)
        {
            if (!AssetKinds.TryGetValue(guid, out Kind kind)) AssetKinds[guid] = kind = Classify(path);
            return kind;
        }

        private static void DrawHierarchy(int id, Rect row)
        {
            var s = Settings;
            if (Event.current.type != EventType.Repaint || !s.active || !s.hierarchy
                || Selected.Contains(id) || row.width < 40 || row.height < 14) return;

            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (s.accents && (go == null || go.activeInHierarchy))
            {
                // The native label, icons, and selection stay above the panel background.
                Color tint = s.accent;
                tint.a = s.strength;
                float width = go == null ? 4 : 2;
                EditorGUI.DrawRect(new Rect(row.xMax - width - 1, row.y + 2, width, row.height - 4), tint);
            }

            if (go == null || !go.activeInHierarchy) return;
            bool pinned = s.favorites && ScenePins.Contains(id);
            if (!pinned && !s.icons) return;
            Kind kind = pinned ? Kind.Favorite : HierarchyKind(id, go);
            if (!pinned && !Visible(kind)) return;

            // The Unity callback width already excludes the prefab navigation arrow.
            float right = row.xMax - 6;
            float textWidth = EditorStyles.label.CalcSize(new GUIContent(go.name)).x;
            float indentAllowance = 42;
            for (Transform parent = go.transform.parent; parent != null; parent = parent.parent)
                indentAllowance += 14;
            if (row.x + textWidth + indentAllowance > right - 16) return;
            DrawIcon(new Rect(right - 15, row.center.y - 7, 14, 14), kind);
        }

        private static void DrawProject(string guid, Rect row)
        {
            var s = Settings;
            if (Event.current.type != EventType.Repaint || !s.active || !s.project
                || (!s.icons && !s.favorites && s.folderLook == FolderLook.Unity) || row.width < 18 || row.height < 14) return;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || (path != "Assets" && !path.StartsWith("Assets/", StringComparison.Ordinal))) return;
            if (SelectedAssets.Contains(guid)) return;
            bool pinned = s.favorites && AssetPins.Contains(guid);
            Kind kind = ProjectKind(guid, path);
            bool grid = row.height >= 30;
            if (kind == Kind.Folder && grid && s.folderLook != FolderLook.Unity)
                DrawProjectFolder(row, s);
            if (pinned || (s.icons && kind != Kind.Folder && kind != Kind.Object && Visible(kind)))
            {
                float size = grid ? Mathf.Clamp((row.height - 16) * 0.32f, 12, 24) : 8;
                DrawIcon(new Rect(row.x + (grid ? 3 : 5), row.y + (grid ? 3 : 1), size, size),
                    pinned ? Kind.Favorite : kind);
            }
        }

        private static void DrawProjectFolder(Rect row, Preferences settings)
        {
            var iconArea = new Rect(row.x + 1, row.y + 1, row.width - 2, row.height - 18);
            Color surface = SugarbellPanelTint.ProjectGridPainted ? SugarbellPanelTint.SurfaceColor() :
                (EditorGUIUtility.isProSkin ? new Color32(51, 51, 51, 255) : new Color32(218, 218, 218, 255));
            EditorGUI.DrawRect(iconArea, surface);
            SugarbellFolders.Draw(iconArea, settings.folderLook, settings.accent);
        }

        internal static bool Visible(Kind kind) => (Settings.hiddenKinds & (1 << (int)kind)) == 0;

        internal static string Name(Kind kind)
        {
            switch (kind)
            {
                case Kind.Folder: return "フォルダー";
                case Kind.Prefab: return "Prefab";
                case Kind.Material: return "マテリアル";
                case Kind.Image: return "画像";
                case Kind.Model: return "モデル";
                case Kind.Scene: return "シーン";
                case Kind.Script: return "スクリプト";
                case Kind.Animation: return "アニメーション";
                case Kind.Audio: return "音声";
                case Kind.Camera: return "カメラ";
                case Kind.Light: return "ライト";
                case Kind.UI: return "UI";
                case Kind.Mesh: return "レンダラー";
                case Kind.Favorite: return "お気に入り";
                default: return "その他";
            }
        }

        internal static void DrawIcon(Rect rect, Kind kind)
        {
            if (!Textures.TryGetValue(kind, out Texture2D texture))
            {
                texture = MakeIcon(kind);
                Textures[kind] = texture;
            }
            GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        }

        private static void ReleaseTextures()
        {
            foreach (Texture2D texture in Textures.Values) UnityEngine.Object.DestroyImmediate(texture);
            Textures.Clear();
            SugarbellFolders.Release();
        }

        private static Texture2D MakeIcon(Kind kind)
        {
            // Original seven-pixel silhouettes with a dark outline for both editor skins.
            string pattern;
            Color32 fill;
            switch (kind)
            {
                case Kind.Folder: pattern = "......./###..../#######/#######/#######/#######/......."; fill = new Color32(255, 157, 192, 255); break;
                case Kind.Prefab: pattern = "......./##...##/###.###/.#####./..###../.##.##./......."; fill = new Color32(255, 163, 218, 255); break;
                case Kind.Material: pattern = "...#.../..###../#######/.#####./..###../.##.##./......."; fill = new Color32(255, 206, 138, 255); break;
                case Kind.Image: pattern = "#######/#..#..#/#.....#/#.#...#/##.#.##/#######/......."; fill = new Color32(161, 223, 241, 255); break;
                case Kind.Model: pattern = "...#.../..###../.#####./#######/.#####./..###../...#..."; fill = new Color32(196, 171, 252, 255); break;
                case Kind.Scene: pattern = "#######/#.....#/#.#...#/##.#..#/#...#.#/#######/......."; fill = new Color32(182, 230, 173, 255); break;
                case Kind.Script: pattern = ".####../.#..##./.#####./.#...#./.###.#./.#####./......."; fill = new Color32(163, 216, 201, 255); break;
                case Kind.Animation: pattern = ".#...../.###.../.#####./.######/.#####./.###.../.#....."; fill = new Color32(250, 175, 160, 255); break;
                case Kind.Audio: pattern = "...####/...#..#/...#..#/...#..#/.###.##/.##..##/......."; fill = new Color32(183, 188, 255, 255); break;
                case Kind.Camera: pattern = "......./.##..../#####.#/#######/#####.#/#####.#/......."; fill = new Color32(155, 209, 250, 255); break;
                case Kind.Light: pattern = "..###../.#####./.#####./..###../..###../......./..###.."; fill = new Color32(255, 224, 132, 255); break;
                case Kind.UI: pattern = "#######/#.....#/#.....#/#.###.#/#.###.#/#######/......."; fill = new Color32(169, 228, 201, 255); break;
                case Kind.Mesh: pattern = "..###../.#####./#######/###.###/#######/.#####./..###.."; fill = new Color32(216, 183, 248, 255); break;
                case Kind.Favorite: pattern = ".##.##./#######/#######/.#####./..###../...#.../......."; fill = new Color32(255, 122, 166, 255); break;
                default: pattern = "......./..###../.#####./.#####./.#####./..###../......."; fill = new Color32(247, 190, 212, 255); break;
            }
            const int size = 16;
            var bitmap = new Color32[size * size];
            string[] rows = pattern.Split('/');
            for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
            {
                if (rows[y][x] != '#') continue;
                for (int py = 0; py < 4; py++)
                for (int px = 0; px < 4; px++)
                    bitmap[(12 - 2 * y + py) * size + 2 * x + px] = new Color32(95, 49, 86, 255);
            }
            for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
            {
                if (rows[y][x] != '#') continue;
                for (int py = 1; py <= 2; py++)
                for (int px = 1; px <= 2; px++)
                    bitmap[(12 - 2 * y + py) * size + 2 * x + px] = fill;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(bitmap);
            texture.Apply(false, true);
            return texture;
        }
    }
}











