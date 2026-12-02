using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SugarbellStudio
{
    // Replace the background textures used by Unity's existing drawing code.
    // Never assign an IMGUI handler or paint a layer over a native window.
    [InitializeOnLoad]
    internal static class SugarbellPanelTint
    {
        private sealed class Background
        {
            internal GUIStyleState state;
            internal GUIStyle owner;
            internal Texture2D original, applied;
            internal Texture2D[] originalScaled;
        }

        private sealed class TypeFace
        {
            internal Font original, applied;
        }

        internal static readonly bool Supported = Application.unityVersion.StartsWith("2022.3.", StringComparison.Ordinal);
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Assembly EditorAssembly = typeof(EditorWindow).Assembly;
        private static readonly List<Background> Backgrounds = new List<Background>();
        private static readonly Dictionary<GUIStyle, TypeFace> Fonts = new Dictionary<GUIStyle, TypeFace>();
        private static readonly Dictionary<VisualElement, StyleColor> ElementColors = new Dictionary<VisualElement, StyleColor>();
        private static readonly List<VisualElement> Detached = new List<VisualElement>();
        private static readonly Dictionary<Color32, Texture2D> Paints = new Dictionary<Color32, Texture2D>();
        private static readonly Dictionary<GUIStyle, RectOffset> Insets = new Dictionary<GUIStyle, RectOffset>();
        private static readonly Dictionary<VisualElement, VisualElement> Frames = new Dictionary<VisualElement, VisualElement>();
        private static bool pending, darkSkin, projectBarsApplied;
        private static double nextRefresh;
        internal static bool ProjectGridPainted { get; private set; }

        static SugarbellPanelTint()
        {
            if (Application.isBatchMode) return;
            EditorApplication.update += Monitor;
            EditorApplication.hierarchyWindowItemOnGUI += (_, __) => ApplyFromGUI();
            EditorApplication.projectWindowItemOnGUI += (_, __) => OnProjectGUI();
            AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
            EditorApplication.quitting += Shutdown;
            Refresh();
        }

        internal static Color SurfaceColor()
        {
            var s = Decorations.Settings;
            float depth = 0.25f + 0.17f * Mathf.Clamp(s.panelDepth, 0, 2);
            Color accent = s.accent;
            accent.a = 1;
            if (!EditorGUIUtility.isProSkin)
                return Color.Lerp(new Color32(255, 253, 253, 255), accent, depth);
            // Unity's dark skin uses light labels and icons.
            return Color.Lerp(new Color32(35, 29, 44, 255), Color.Lerp(accent, Color.black, 0.48f), depth);
        }

        internal static void Refresh()
        {
            if (Application.isBatchMode || pending) return;
            pending = true;
            EditorApplication.delayCall += RequestRepaint;
        }

        private static void RequestRepaint()
        {
            if (!Decorations.Settings.active)
            {
                Restore();
                pending = false;
            }
            InternalEditorUtility.RepaintAllViews();
        }

        private static void Monitor()
        {
            if (EditorApplication.timeSinceStartup < nextRefresh) return;
            nextRefresh = EditorApplication.timeSinceStartup + 0.9;
            if (darkSkin != EditorGUIUtility.isProSkin && Supported && Decorations.Settings.active) Refresh();
            var s = Decorations.Settings;
            if (Supported && s.active && (s.tintPanels || s.fontInPanels))
                UpdateRetainedSurfaces(SurfaceColor(), ChromeColor());
        }

        private static void OnProjectGUI()
        {
            ApplyFromGUI();
            var s = Decorations.Settings;
            if (Event.current?.type == EventType.Repaint && Supported && s.active &&
                s.tintPanels && s.project && s.colorChrome && !projectBarsApplied)
                TryProjectStyles(SurfaceColor(), ChromeColor());
        }

        private static Color ChromeColor()
        {
            Color accent = Decorations.Settings.accent;
            accent.a = 1;
            return EditorGUIUtility.isProSkin
                ? Color.Lerp(new Color32(32, 26, 41, 255), Color.Lerp(accent, Color.black, 0.42f), 0.49f)
                : Color.Lerp(new Color32(251, 243, 255, 255), accent, 0.62f);
        }

        internal static void ApplyFromGUI()
        {
            if (!pending || Event.current?.type != EventType.Repaint) return;
            pending = false;
            Restore();
            darkSkin = EditorGUIUtility.isProSkin;
            var s = Decorations.Settings;
            if (Supported && s.active)
            {
                if (s.tintPanels)
                {
                    Color surface = SurfaceColor();
                    Color chrome = ChromeColor();
                    SetTabs(Style("HostView", "tabWindowBackground"), surface, surface);
                    SetTabs(Style("DockArea", "background"), surface, surface);
                    // TreeViewController uses scrollViewAlt behind Hierarchy and the Project folder tree.
                    var treeScroll = typeof(EditorStyles).GetProperty("scrollViewAlt", Static)?.GetValue(null) as GUIStyle;
                    SetTabs(treeScroll, surface, surface);

                    if (s.project) TryProjectStyles(surface, chrome);
                    if (s.colorChrome)
                    {
                        SetBackground(Style("Toolbar", "appToolbar"), chrome);
                        SetBackground(Style("DockArea", "dockTitleBarStyle"), chrome);

                        SetTabs(EditorStyles.toolbar, chrome, chrome);
                        SetTabs(Style("DockArea", "dragTab"), chrome, surface);
                        SetTabs(Style("DockArea", "dragTabFirst"), chrome, surface);
                    }
                }
                if (s.fontInPanels && SugarbellFonts.Current != null)
                {
                    Font font = SugarbellFonts.Current;
                    SetFont(EditorStyles.label, font);
                    SetFont(EditorStyles.boldLabel, font);
                    SetFont(EditorStyles.miniLabel, font);
                    SetFont(EditorStyles.popup, font);
                    SetFont(EditorStyles.toolbarButton, font);
                    SetFont(EditorStyles.toolbarPopup, font);
                    SetFont(EditorStyles.foldout, font);
                    SetFont(EditorStyles.textField, font);
                    SetFont(Style("ProjectBrowser", "selectedPathLabel", "s_Styles"), font);
                    SetFont(Style("DockArea", "tabLabel"), font);

                    SetFont(Style("IMGUI.Controls.TreeViewGUI", "lineStyle"), font);
                    SetFont(Style("IMGUI.Controls.TreeViewGUI", "lineBoldStyle"), font);


                    SetFont(Style("ObjectListArea", "resultsLabel"), font);
                    SetFont(Style("ObjectListArea", "resultsGridLabel"), font);
                }
            }
            UpdateRetainedSurfaces(SurfaceColor(), ChromeColor());
            SugarbellFonts.ReleaseRetired();
            EditorApplication.delayCall += InternalEditorUtility.RepaintAllViews;
        }

        private static void TryProjectStyles(Color surface, Color chrome)
        {
            var grid = Style("ObjectListArea", "iconAreaBg");
            if (grid == null) return;
            SetBackground(grid, surface);
            if (Decorations.Settings.colorChrome)
            {
                GUIStyle top = Style("ProjectBrowser", "topBarBg", "s_Styles");
                GUIStyle bottom = Style("ProjectBrowser", "bottomBarBg", "s_Styles");
                SetBackground(top, chrome);
                SetBackground(bottom, chrome);
                projectBarsApplied = top != null || bottom != null;
            }

            ProjectGridPainted = true;
        }

        private static GUIStyle Style(string typeName, string member, string instance = null)
        {
            try
            {
                var owner = EditorAssembly.GetType("UnityEditor." + typeName);
                var styles = owner?.GetNestedType("Styles", BindingFlags.Public | BindingFlags.NonPublic);
                object target = instance == null ? null : owner.GetField(instance, Static)?.GetValue(null);
                if (instance != null && target == null) return null;
                return styles?.GetField(member, target == null ? Static : Instance)?.GetValue(target) as GUIStyle;
            }
            catch (Exception e) when (e is SystemException) { return null; }
        }

        private static readonly HashSet<VisualElement> CurrentElements = new HashSet<VisualElement>();

        private static void UpdateRetainedSurfaces(Color surface, Color chrome)
        {
            var s = Decorations.Settings;
            CurrentElements.Clear();
            if (!Supported || !s.active) { RestoreUnusedElements(); return; }
            foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                string type = window.GetType().FullName;
                if (type != "UnityEditor.InspectorWindow" && type != "UnityEditor.SceneView") continue;
                var root = window.rootVisualElement;
                if (root.panel == null) continue;

                if (type == "UnityEditor.InspectorWindow")
                {
                    var main = root.Q(className: "unity-inspector-main-container");
                    if (main == null) continue;
                    if (s.tintPanels && s.tintInspector)
                    {
                        var scroll = main.Q<ScrollView>();
                        SetElementColor(main, surface);
                        SetElementColor(scroll, surface);
                        SetElementColor(scroll?.contentViewport, surface);
                        SetElementColor(main.Q(className: "unity-inspector-editors-list"), surface);
                        SetFrame(main, surface);
                    }
                }
                else
                {
                    for (var ancestor = root.parent; ancestor != null; ancestor = ancestor.parent)
                    foreach (var child in ancestor.Children())
                    {
                        if (child.name != "overlay-toolbar__top") continue;
                        if (s.tintPanels && s.colorChrome)
                        {
                            SetElementColor(child, chrome);
                            SetFrame(child, chrome);
                        }
                    }
                }
            }
            RestoreUnusedElements();
        }

        private static Color Edge(Color fill) => Color.Lerp(fill,
            EditorGUIUtility.isProSkin ? new Color32(204, 180, 215, 255) : new Color32(104, 81, 113, 255), 0.49f);

        private static void SetFrame(VisualElement target, Color fill)
        {
            if (!Decorations.Settings.frames) return;
            if (!Frames.TryGetValue(target, out VisualElement line))
            {
                line = new VisualElement { pickingMode = PickingMode.Ignore };
                line.style.position = Position.Absolute;
                line.style.left = line.style.top = line.style.right = line.style.bottom = 0;
                line.style.borderLeftWidth = line.style.borderRightWidth = line.style.borderTopWidth = line.style.borderBottomWidth = 1;
                target.Add(line);
                Frames.Add(target, line);
            }
            var edge = new StyleColor(Edge(fill));
            line.style.borderLeftColor = line.style.borderRightColor = line.style.borderTopColor = line.style.borderBottomColor = edge;
        }

        private static void RestoreUnusedElements()
        {
            Detached.Clear();
            foreach (var pair in ElementColors)
            {
                if (CurrentElements.Contains(pair.Key)) continue;
                pair.Key.style.backgroundColor = pair.Value;
                Detached.Add(pair.Key);
            }
            foreach (var element in Detached)
            {
                ElementColors.Remove(element);
                if (Frames.TryGetValue(element, out VisualElement line))
                {
                    line.RemoveFromHierarchy();
                    Frames.Remove(element);
                }
            }
            Detached.Clear();
        }

        private static void SetElementColor(VisualElement element, Color color)
        {
            if (element == null) return;
            CurrentElements.Add(element);
            if (!ElementColors.ContainsKey(element))
                ElementColors.Add(element, element.style.backgroundColor);
            element.style.backgroundColor = color;
        }

        private static void SetTabs(GUIStyle style, Color chrome, Color surface)
        {
            if (style == null) return;
            Color idle = Color.Lerp(chrome, surface, 0.36f);
            Color hover = Color.Lerp(chrome, surface, 0.64f);
            SetBackground(style, style.normal, idle);
            SetBackground(style, style.hover, hover);
            SetBackground(style, style.focused, hover);
            SetBackground(style, style.active, surface);
            SetBackground(style, style.onNormal, surface);
            SetBackground(style, style.onHover, surface);
            SetBackground(style, style.onFocused, surface);
            SetBackground(style, style.onActive, surface);
        }

        private static void SetBackground(GUIStyle style, Color color)
        {
            if (style != null) SetBackground(style, style.normal, color);
        }

        private static void SetBackground(GUIStyle style, GUIStyleState state, Color color)
        {
            Color32 key = color;
            if (!Paints.TryGetValue(key, out Texture2D texture))
            {
                texture = new Texture2D(6, 6, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
                };
                var pixels = new Color32[36];
                Color32 edge = Decorations.Settings.frames ? Edge(color) : color;
                for (int y = 0; y < 6; y++)
                    for (int x = 0; x < 6; x++)
                        pixels[y * 6 + x] = (x == 0 || y == 0 || x == 5 || y == 5) ? edge : key;
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                Paints.Add(key, texture);
            }
            if (Decorations.Settings.frames && !Insets.ContainsKey(style))
            {
                RectOffset original = style.border;
                Insets.Add(style, new RectOffset(original.left, original.right, original.top, original.bottom));
                style.border = new RectOffset(1, 1, 1, 1);
            }
            if (state.background == texture) return;
            Backgrounds.Add(new Background {
                owner = style, state = state, original = state.background, originalScaled = state.scaledBackgrounds, applied = texture
            });
            state.background = texture;
            state.scaledBackgrounds = Array.Empty<Texture2D>();
        }

        private static void SetFont(GUIStyle style, Font font)
        {
            if (style == null || Fonts.ContainsKey(style)) return;
            Fonts.Add(style, new TypeFace { original = style.font, applied = font });
            style.font = font;
        }

        private static void Shutdown()
        {
            Restore();
            SugarbellFonts.Dispose();
        }

        private static void Restore()
        {
            for (int i = Backgrounds.Count - 1; i >= 0; i--)
            {
                var item = Backgrounds[i];
                if (item.state.background != item.applied) continue;
                item.state.background = item.original;
                item.state.scaledBackgrounds = item.originalScaled ?? Array.Empty<Texture2D>();
            }
            Backgrounds.Clear();
            foreach (var pair in Insets) pair.Key.border = pair.Value;
            Insets.Clear();
            foreach (var pair in Fonts)
                if (pair.Key.font == pair.Value.applied) pair.Key.font = pair.Value.original;
            Fonts.Clear();
            CurrentElements.Clear();
            RestoreUnusedElements();
            foreach (Texture2D texture in Paints.Values) if (texture != null) Object.DestroyImmediate(texture);
            Paints.Clear();
            ProjectGridPainted = false;
            projectBarsApplied = false;
        }
    }
}











