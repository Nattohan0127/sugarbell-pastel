using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SugarbellStudio
{
    internal static class SugarbellFonts
    {
        private static string activeName, activeGuid;
        private static Font font, generated;
        private static readonly List<Font> Retired = new List<Font>();
        private static string[] names;

        internal static string[] Names
        {
            get
            {
                if (names != null) return names;
                names = Font.GetOSInstalledFontNames();
                Array.Sort(names, StringComparer.CurrentCultureIgnoreCase);
                return names;
            }
        }

        internal static Font Current
        {
            get
            {
                var s = Decorations.Settings;
                if (activeName == s.fontName && activeGuid == s.fontGuid) return font;
                activeName = s.fontName;
                activeGuid = s.fontGuid;
                if (generated != null) Retired.Add(generated);
                generated = null;
                font = ProjectFont(activeGuid);
                if (font != null || string.IsNullOrEmpty(activeName)) return font;
                if (!Array.Exists(Names, name => string.Equals(name, activeName, StringComparison.OrdinalIgnoreCase)))
                    return null;
                font = generated = Font.CreateDynamicFontFromOSFont(
                    new[] { activeName, "Yu Gothic UI", "Meiryo", "Hiragino Sans", "Noto Sans CJK JP" }, 15);
                if (generated != null) generated.hideFlags = HideFlags.HideAndDontSave;
                return font;
            }
        }

        internal static Font ProjectFont(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            var path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Font>(path);
        }

        internal static void ReleaseRetired()
        {
            foreach (var old in Retired)
                if (old != null) Object.DestroyImmediate(old);
            Retired.Clear();
        }

        internal static void Dispose()
        {
            ReleaseRetired();
            if (generated != null) Object.DestroyImmediate(generated);
            generated = font = null;
            activeName = activeGuid = null;
        }
    }
}


