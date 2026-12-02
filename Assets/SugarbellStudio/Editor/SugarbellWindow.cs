using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SugarbellStudio
{
    internal sealed class SugarbellWindow : EditorWindow
    {
        private const string Menu = "Tools/Sugarbell Studio/";
        private const int Limit = 150;
        private static readonly GUIContent[] Tabs = {
            new GUIContent("検索"), new GUIContent("お気に入り"), new GUIContent("外観")
        };
        private static readonly string[] Scopes = { "すべて", "Hierarchy", "Project" };
        private static readonly Kind[] Kinds = (Kind[])Enum.GetValues(typeof(Kind));
        private static string[] filters;
        private readonly List<Result> results = new List<Result>();
        private readonly Stack<Transform> pending = new Stack<Transform>();
        private readonly List<GameObject> roots = new List<GameObject>();
        private int tab = 2, scope, filter;
        private string query = "";
        private Vector2 scroll;
        private bool searched, limited, stale, showKinds;
        private string selectedKey;
        private bool selectionKeyDirty = true;
        private GUIStyle titleStyle, subtitleStyle, itemStyle, cardStyle, toggleStyle, foldoutStyle, tabStyle, selectedTabStyle;
        private readonly List<Texture2D> swatches = new List<Texture2D>();
        private static readonly Color Ink = new Color32(76, 42, 80, 255);
        private static Color Paper => Color.Lerp(new Color32(255, 253, 253, 255), Decorations.Settings.accent, 0.14f);
        private static readonly string[] ThemeNames = { "Sugar Pink", "Lilac Milk", "Mint Cloud", "Apricot Cream" };
        private static readonly Color32[] ThemeColors = {
            new Color32(245, 163, 202, 255), new Color32(186, 155, 247, 255),
            new Color32(139, 218, 193, 255), new Color32(255, 182, 136, 255)
        };
        private static readonly FolderLook[] ThemeFolders = {
            FolderLook.Ribbon, FolderLook.Star, FolderLook.Blossom, FolderLook.Simple
        };
        private static readonly string[] FolderNames = { "シンプル", "リボン", "お花", "星", "Unity標準" };
        private static readonly string[] DepthNames = { "ひかえめ", "標準", "しっかり" };
        private bool darkSkin;
        private Font drawnFont;
        private bool drawnFrames;

        private sealed class Result
        {
            internal GameObject sceneObject;
            internal string guid, name, path;
            internal Kind kind;
            internal Object Resolve() => guid == null ? sceneObject : Decorations.Resolve("A:" + guid);
        }

        [MenuItem(Menu + "Open")]
        private static void Open()
        {
            var window = GetWindow<SugarbellWindow>("Sugarbell Studio");
            window.minSize = new Vector2(440, 330);
            window.Show();
        }

        [MenuItem(Menu + "Toggle Decorations")]
        private static void ToggleDecorations()
        {
            Decorations.Settings.active = !Decorations.Settings.active;
            Decorations.Save();
            foreach (var window in Resources.FindObjectsOfTypeAll<SugarbellWindow>()) window.Repaint();
        }

        [MenuItem(Menu + "Toggle Decorations", true)]
        private static bool ToggleDecorationsValidate()
        {
            UnityEditor.Menu.SetChecked(Menu + "Toggle Decorations", Decorations.Settings.active);
            return true;
        }

        private void OnEnable()
        {
            Selection.selectionChanged += SelectionChanged;
            EditorApplication.hierarchyChanged += ContentChanged;
            EditorApplication.projectChanged += ContentChanged;
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= SelectionChanged;
            EditorApplication.hierarchyChanged -= ContentChanged;
            EditorApplication.projectChanged -= ContentChanged;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            ReleaseStyles();
        }

        private void SelectionChanged()
        {
            selectionKeyDirty = true;
            Repaint();
        }

        private void ContentChanged()
        {
            stale = searched;
            SelectionChanged();
        }

        private void PlayModeChanged(PlayModeStateChange _) => ContentChanged();

        private void OnGUI()
        {
            if (filters == null) filters = BuildFilters();
            SugarbellPanelTint.ApplyFromGUI();
            SetupStyles();
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), Paper);
            DrawHeader();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8);
            int nextTab = tab;
            for (int i = 0; i < Tabs.Length; i++)
                if (GUILayout.Button(Tabs[i], i == tab ? selectedTabStyle : tabStyle, GUILayout.Height(29))) nextTab = i;
            GUILayout.Space(8);
            EditorGUILayout.EndHorizontal();
            if (nextTab != tab)
            {
                tab = nextTab;
                scroll = Vector2.zero;
                GUI.FocusControl(null);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.Space(5);
            switch (tab)
            {
                case 0: DrawSearch(); break;
                case 1: DrawFavorites(); break;
                case 2: DrawAppearance(); break;
            }
        }

        private void SetupStyles()
        {
            if (titleStyle != null && darkSkin == EditorGUIUtility.isProSkin && drawnFont == SugarbellFonts.Current &&
                ReferenceEquals(drawnFont, SugarbellFonts.Current) && drawnFrames == Decorations.Settings.frames) return;
            ReleaseStyles();
            darkSkin = EditorGUIUtility.isProSkin;
            drawnFont = SugarbellFonts.Current;
            drawnFrames = Decorations.Settings.frames;
            titleStyle = TextStyle(EditorStyles.boldLabel, 25);
            subtitleStyle = TextStyle(EditorStyles.miniLabel, 12);
            itemStyle = TextStyle(EditorStyles.boldLabel, 13);
            toggleStyle = TextStyle(EditorStyles.toggle, 12);
            foldoutStyle = TextStyle(EditorStyles.foldout, 12);
            cardStyle = new GUIStyle(GUIStyle.none)
            {
                padding = new RectOffset(12, 12, 9, 9), margin = new RectOffset(3, 3, 2, 6),
                border = new RectOffset(8, 8, 8, 8),
                normal = { background = Rounded(new Color32(255, 253, 255, 255)) }
            };
            tabStyle = MakeTab(new Color32(244, 224, 251, 255));
            selectedTabStyle = MakeTab(new Color32(247, 186, 219, 255));
        }

        private void ReleaseStyles()
        {
            foreach (Texture2D texture in swatches) DestroyImmediate(texture);
            swatches.Clear();
            titleStyle = null;
        }

        private static GUIStyle TextStyle(GUIStyle source, int size)
        {
            var style = new GUIStyle(source) { fontSize = size };
            if (SugarbellFonts.Current != null) style.font = SugarbellFonts.Current;
            foreach (GUIStyleState state in new[] { style.normal, style.hover, style.active, style.focused,
                style.onNormal, style.onHover, style.onActive, style.onFocused })
                state.textColor = Ink;
            return style;
        }

        private GUIStyle MakeTab(Color color)
        {
            var style = TextStyle(GUIStyle.none, 12);
            style.alignment = TextAnchor.MiddleCenter;
            style.padding = new RectOffset(8, 8, 4, 4);
            style.stretchWidth = true;
            style.fontStyle = FontStyle.Bold;
            style.border = new RectOffset(8, 8, 8, 8);
            style.margin = new RectOffset(2, 2, 2, 2);
            style.normal.background = Rounded(color);
            style.hover.background = Rounded(Color.Lerp(color, new Color32(235, 151, 205, 255), 0.28f));
            style.active.background = style.hover.background;
            style.focused.background = style.hover.background;
            return style;
        }

        private Texture2D Rounded(Color color)
        {
            const int size = 20;
            const float radius = 7;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var corner = new Vector2(Mathf.Max(0, Mathf.Abs(x + 0.5f - 10) - 3),
                    Mathf.Max(0, Mathf.Abs(y + 0.5f - 10) - 3));
                float coverage = Mathf.Clamp01(radius + 0.4f - corner.magnitude);
                bool edge = x == 0 || y == 0 || x == size - 1 || y == size - 1 || corner.magnitude > radius - 1;
                Color pixel = edge && drawnFrames ? Color.Lerp(color, new Color32(104, 81, 113, 255), 0.32f) : color;
                pixel.a = coverage;
                pixels[y * size + x] = pixel;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            swatches.Add(texture);
            return texture;
        }

        private void DrawHeader()
        {
            Rect header = GUILayoutUtility.GetRect(1, 85, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            Color accent = Color.Lerp(Decorations.Settings.accent, Paper, 0.58f);
            accent.a = 1;
            EditorGUI.DrawRect(header, accent);
            if (drawnFrames) EditorGUI.DrawRect(new Rect(header.x, header.yMax - 1, header.width, 1), new Color32(163, 131, 174, 255));
            EditorGUI.DrawRect(new Rect(header.x, header.yMax - 6, header.width, 6),
                Color.Lerp(Decorations.Settings.accent, Color.white, 0.24f));
            Decorations.DrawIcon(new Rect(header.x + 18, header.y + 19, 37, 37), Kind.Favorite);
            GUI.Label(new Rect(header.x + 64, header.y + 13, header.width - 76, 32), "Sugarbell Studio", titleStyle);
            GUI.Label(new Rect(header.x + 66, header.y + 48, header.width - 78, 18), (Decorations.Settings.theme < ThemeNames.Length ? ThemeNames[Decorations.Settings.theme] : "カスタム") + "  /  v0.5.1", subtitleStyle);
        }

        private static string[] BuildFilters()
        {
            var labels = new string[Kinds.Length];
            labels[0] = "全種類";
            for (int i = 0; i < Kinds.Length - 1; i++) labels[i + 1] = Decorations.Name(Kinds[i]);
            return labels;
        }

        private void DrawSearch()
        {
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.BeginHorizontal();
            GUI.SetNextControlName("SugarbellSearch");
            query = EditorGUILayout.TextField(query);
            scope = EditorGUILayout.Popup(scope, Scopes, GUILayout.Width(95));
            filter = EditorGUILayout.Popup(filter, filters, GUILayout.Width(111));
            bool run = GUILayout.Button("検索", tabStyle, GUILayout.Width(52));
            EditorGUILayout.EndHorizontal();
            if (EditorGUI.EndChangeCheck()) stale = searched;
            if (Event.current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "SugarbellSearch"
                && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
            {
                Event.current.Use();
                run = true;
            }
            if (run)
            {
                Search();
                GUIUtility.ExitGUI();
            }

            if (!searched)
            {
                DrawTip("名前やパスの一部を入力して検索します。複数の語は空白で区切れます。空欄では種類だけで絞り込めます。");
                return;
            }

            string count = limited ? $"{Limit}件を超えたため先頭{Limit}件を表示" : $"{results.Count}件";
            EditorGUILayout.LabelField(stale ? count + "   /   再検索で更新" : count, subtitleStyle);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (Result result in results)
                DrawItem(result.name, result.path, result.kind, "選択", () => Navigate(result.Resolve()), null);
            EditorGUILayout.EndScrollView();
        }

        private void Search()
        {
            string[] words = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            results.Clear();
            limited = stale = false;
            searched = true;
            scroll = Vector2.zero;

            if (scope != 2)
            {
                var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null) SearchScene(stage.scene, words);
                else
                {
                    for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount && !limited; i++)
                        SearchScene(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i), words);
                }
            }
            if (scope == 1 || limited) return;

            var paths = AssetDatabase.GetAllAssetPaths();
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !Matches(path, words)) continue;
                Kind kind = Decorations.Classify(path);
                if (!PassesFilter(kind)) continue;
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid)) continue;
                Add(new Result { guid = guid, name = Path.GetFileName(path), path = path, kind = kind });
                if (limited) break;
            }
        }

        private void SearchScene(UnityEngine.SceneManagement.Scene scene, string[] words)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            scene.GetRootGameObjects(roots);
            for (int i = roots.Count - 1; i >= 0; i--) pending.Push(roots[i].transform);
            while (pending.Count > 0 && !limited)
            {
                Transform transform = pending.Pop();
                string path = ScenePath(transform);
                if (Matches(path, words))
                {
                    Kind kind = Decorations.Classify(transform.gameObject);
                    if (PassesFilter(kind))
                        Add(new Result { sceneObject = transform.gameObject, name = transform.name, path = path, kind = kind });
                }
                for (int i = transform.childCount - 1; i >= 0; i--) pending.Push(transform.GetChild(i));
            }
            pending.Clear();
            roots.Clear();
        }

        private void Add(Result result)
        {
            if (results.Count == Limit) limited = true;
            else results.Add(result);
        }

        private bool PassesFilter(Kind kind) => filter == 0 || Kinds[filter - 1] == kind;

        private static bool Matches(string path, string[] words)
        {
            foreach (string word in words)
                if (path.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        private static string ScenePath(Transform transform)
        {
            string path = transform.name;
            for (Transform parent = transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return transform.gameObject.scene.name + " / " + path;
        }

        private void DrawFavorites()
        {
            var pins = Decorations.Settings.pins;
            // A scene save can make the current selection pinnable without changing the selection.
            if (selectionKeyDirty || Event.current.type == EventType.Layout)
            {
                selectedKey = Selection.objects.Length == 1 ? Decorations.PinKey(Selection.activeObject) : null;
                selectionKeyDirty = false;
            }
            bool alreadyPinned = selectedKey != null && pins.Contains(selectedKey);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(selectedKey == null || (!alreadyPinned && pins.Count >= 200)))
            {
                if (GUILayout.Button(alreadyPinned ? "選択中の登録を解除" : "選択中を登録", GUILayout.Width(145), GUILayout.Height(23)))
                {
                    Decorations.TogglePin(selectedKey);
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label($"{pins.Count} / 200", subtitleStyle);
            EditorGUILayout.EndHorizontal();
            if (selectedKey == null)
                DrawTip("Projectの主アセット、または保存済みシーンのGameObjectを1つ選びます。シーンに変更がある場合は先に保存してください。");
            if (pins.Count == 0)
            {
                EditorGUILayout.LabelField("登録した項目はここに表示されます。", subtitleStyle);
                return;
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < pins.Count; i++)
            {
                string pin = pins[i];
                Object obj = Decorations.Resolve(pin);
                bool asset = pin.StartsWith("A:", StringComparison.Ordinal);
                string missing = asset ? "アセットが見つかりません" : "保存したシーンを開くと選択できます";
                string path = obj == null ? missing : obj is GameObject go && !asset ? ScenePath(go.transform) : AssetDatabase.GetAssetPath(obj);
                Action open = obj == null ? (Action)null : () => Navigate(obj);
                DrawItem(obj == null ? (asset ? "参照できないアセット" : "未読み込み・参照切れ") : obj.name,
                    path, Kind.Favorite, "選択", open,
                    () => { Decorations.TogglePin(pin); GUIUtility.ExitGUI(); });
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawItem(string name, string path, Kind kind, string action, Action open, Action remove)
        {
            EditorGUILayout.BeginHorizontal(cardStyle, GUILayout.MinHeight(44));
            Rect icon = GUILayoutUtility.GetRect(29, 33, GUILayout.Width(29));
            if (Event.current.type == EventType.Repaint)
                Decorations.DrawIcon(new Rect(icon.x + 5, icon.y + 7, 18, 18), kind);
            EditorGUILayout.BeginVertical();
            GUILayout.Label(new GUIContent(name, path), itemStyle, GUILayout.Height(18));
            GUILayout.Label(new GUIContent(path, path), subtitleStyle, GUILayout.Height(15));
            EditorGUILayout.EndVertical();
            using (new EditorGUI.DisabledScope(open == null))
            {
                if (GUILayout.Button(action, tabStyle, GUILayout.Width(49))) open?.Invoke();
            }
            if (remove != null && GUILayout.Button("解除", tabStyle, GUILayout.Width(49))) remove();
            EditorGUILayout.EndHorizontal();
        }

        private static void Navigate(Object obj)
        {
            if (obj == null)
            {
                EditorUtility.DisplayDialog("Sugarbell Studio", "項目が見つかりません。検索結果を更新してください。", "OK");
                return;
            }
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        private void DrawAppearance()
        {
            var s = Decorations.Settings;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label("テーマ", itemStyle);
            bool applied = false;
            for (int row = 0; row < 2; row++)
            {
                EditorGUILayout.BeginHorizontal();
                for (int i = row * 2; i < row * 2 + 2; i++)
                {
                    var style = s.theme == i ? selectedTabStyle : tabStyle;
                    if (GUILayout.Button(ThemeNames[i], style, GUILayout.Height(30)))
                    {
                        ApplyTheme(i);
                        applied = true;
                    }
                    if (Event.current.type == EventType.Repaint)
                    {
                        Rect button = GUILayoutUtility.GetLastRect();
                        EditorGUI.DrawRect(new Rect(button.x + 5, button.center.y - 5, 4, 10), ThemeColors[i]);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label("Unityのパネル", itemStyle);
            s.active = GUILayout.Toggle(s.active, "Sugarbellの装飾を有効にする", toggleStyle);
            s.tintPanels = GUILayout.Toggle(s.tintPanels, "Unityの標準パネルに背景色を付ける", toggleStyle);
            s.hierarchy = GUILayout.Toggle(s.hierarchy, "Hierarchyに目印を表示", toggleStyle);
            s.project = GUILayout.Toggle(s.project, "Projectの一覧とフォルダーを装飾", toggleStyle);
            s.tintInspector = GUILayout.Toggle(s.tintInspector, "Inspectorの背景色を変える", toggleStyle);
            s.colorChrome = GUILayout.Toggle(s.colorChrome, "上部ツールバーとタブの背景に色を付ける", toggleStyle);
            s.frames = GUILayout.Toggle(s.frames, "パネル・タブに枠線を付ける", toggleStyle);
            if (!SugarbellPanelTint.Supported) DrawTip("Unity標準パネルへの配色は2022.3向けです。");
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("背景色の強さ", subtitleStyle, GUILayout.Width(108));
            s.panelDepth = EditorGUILayout.Popup(Mathf.Clamp(s.panelDepth, 0, 2), DepthNames);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("テーマカラー", subtitleStyle, GUILayout.Width(108));
            EditorGUI.BeginChangeCheck();
            s.accent = EditorGUILayout.ColorField(GUIContent.none, s.accent, false, false, false);
            if (EditorGUI.EndChangeCheck()) s.theme = ThemeNames.Length;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            DrawFontSettings(s);

            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label("フォルダー", itemStyle);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("グリッド表示のデザイン", subtitleStyle, GUILayout.Width(147));
            s.folderLook = (FolderLook)EditorGUILayout.Popup((int)s.folderLook, FolderNames);
            EditorGUILayout.EndHorizontal();
            Rect preview = GUILayoutUtility.GetRect(1, 65, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                Rect icon = new Rect(preview.center.x - 32, preview.y, 64, 64);
                if (s.folderLook == FolderLook.Unity)
                {
                    Texture unityFolder = EditorGUIUtility.IconContent("Folder Icon").image;
                    if (unityFolder != null) GUI.DrawTexture(icon, unityFolder, ScaleMode.ScaleToFit);
                }
                else SugarbellFolders.Draw(icon, s.folderLook, s.accent);
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label("行とアイコン", itemStyle);
            s.accents = GUILayout.Toggle(s.accents, "Hierarchyの行にアクセントを表示", toggleStyle);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("アクセントの濃さ", subtitleStyle, GUILayout.Width(108));
            s.strength = EditorGUILayout.Slider(s.strength, 0f, 1f);
            EditorGUILayout.EndHorizontal();
            s.icons = GUILayout.Toggle(s.icons, "素材とオブジェクトの種類別アイコンを表示", toggleStyle);
            s.favorites = GUILayout.Toggle(s.favorites, "お気に入りのハートを表示", toggleStyle);
            showKinds = EditorGUILayout.Foldout(showKinds, "種類ごとのアイコン表示", true, foldoutStyle);
            if (showKinds)
            {
                foreach (Kind kind in Kinds)
                {
                    if (kind == Kind.Favorite || kind == Kind.Folder) continue;
                    int mask = 1 << (int)kind;
                    bool visible = GUILayout.Toggle(Decorations.Visible(kind), Decorations.Name(kind), toggleStyle);
                    if (visible) s.hiddenKinds &= ~mask;
                    else s.hiddenKinds |= mask;
                }
            }
            EditorGUILayout.EndVertical();
            if (EditorGUI.EndChangeCheck() || applied) Decorations.Save();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("外観を初期化", tabStyle)) Decorations.ResetAppearance();
            if (GUILayout.Button("保存データを消去", tabStyle) && EditorUtility.DisplayDialog("Sugarbell Studio",
                "このプロジェクトの外観設定とお気に入りを消去します。", "消去", "キャンセル"))
                Decorations.Erase();
            EditorGUILayout.EndHorizontal();
            GUILayout.Label("明るいパステル背景には Unity の Light テーマを選びます。", subtitleStyle);
            if (GUILayout.Button("Unityのテーマ設定を開く", tabStyle, GUILayout.Height(26)))
                SettingsService.OpenUserPreferences("Preferences/General");
            EditorGUILayout.EndScrollView();
        }

        private void DrawTip(string message)
        {
            var wrap = new GUIStyle(subtitleStyle) { wordWrap = true };
            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label(message, wrap);
            EditorGUILayout.EndVertical();
        }

        private void DrawFontSettings(Preferences settings)
        {
            EditorGUILayout.BeginVertical(cardStyle);
            GUILayout.Label("フォント", itemStyle);
            Font asset = SugarbellFonts.ProjectFont(settings.fontGuid);
            string label = asset != null ? asset.name :
                string.IsNullOrEmpty(settings.fontName) ? "Unity標準" : settings.fontName;
            if (GUILayout.Button("書体を選ぶ · " + label, tabStyle, GUILayout.Height(28)))
            {
                var menu = new GenericMenu();
                AddFontChoice(menu, "Unity標準", "");
                string[] preferred = { "Zen Maru Gothic", "M PLUS Rounded 1c", "UD Digi Kyokasho NP-R",
                    "Meiryo UI", "Yu Gothic UI", "BIZ UDPGothic" };
                var installed = new HashSet<string>(SugarbellFonts.Names, StringComparer.OrdinalIgnoreCase);
                foreach (string family in preferred)
                    if (installed.Contains(family)) AddFontChoice(menu, "おすすめ/" + family, family);
                foreach (string family in SugarbellFonts.Names)
                    AddFontChoice(menu, "インストール済み/" + family.Replace('/', '／'), family);
                menu.ShowAsContext();
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("プロジェクト内の書体", subtitleStyle, GUILayout.Width(132));
            EditorGUI.BeginChangeCheck();
            var selected = (Font)EditorGUILayout.ObjectField(asset, typeof(Font), false);
            if (EditorGUI.EndChangeCheck())
            {
                settings.fontGuid = selected == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(selected));
                settings.fontName = "";
            }
            EditorGUILayout.EndHorizontal();
            settings.fontInPanels = GUILayout.Toggle(settings.fontInPanels, "Unityの一覧・ツールバー・Inspectorにも適用", toggleStyle);
            GUILayout.Label("プレビュー  Sugarbell  あいうえお・桜", itemStyle);
            EditorGUILayout.EndVertical();
        }

        private void AddFontChoice(GenericMenu menu, string label, string family)
        {
            var s = Decorations.Settings;
            menu.AddItem(new GUIContent(label), string.IsNullOrEmpty(s.fontGuid) && s.fontName == family, () =>
            {
                Decorations.Settings.fontName = family;
                Decorations.Settings.fontGuid = "";
                Decorations.Save();
                Repaint();
            });
        }

        private static void ApplyTheme(int index)
        {
            var s = Decorations.Settings;
            s.active = s.tintPanels = s.tintInspector = s.hierarchy = s.project = true;
            s.theme = index;
            s.accent = ThemeColors[index];
            s.folderLook = ThemeFolders[index];
        }
    }
}








