using UnityEditor;
using UnityEngine;

namespace SugarbellStudio
{
    internal enum FolderLook { Simple, Ribbon, Blossom, Star, Unity }

    internal static class SugarbellFolders
    {
        private const int Size = 64;
        private static readonly Texture2D[] Icons = new Texture2D[(int)FolderLook.Unity];
        private static Color32 currentColor;

        internal static void Release()
        {
            for (int i = 0; i < Icons.Length; i++)
            {
                if (Icons[i] != null) Object.DestroyImmediate(Icons[i]);
                Icons[i] = null;
            }
        }

        internal static void Draw(Rect rect, FolderLook look, Color color)
        {
            int index = (int)look;
            if (index < 0 || index >= Icons.Length) return;
            if (!currentColor.Equals((Color32)color))
            {
                Release();
                currentColor = color;
            }
            if (Icons[index] == null) Icons[index] = Render(look, color);
            GUI.DrawTexture(rect, Icons[index], ScaleMode.ScaleToFit, true);
        }

        private static Texture2D Render(FolderLook look, Color accent)
        {
            Color outline = Color.Lerp(accent, new Color32(66, 31, 80, 255), 0.64f);
            Color back = Color.Lerp(accent, Color.white, 0.18f);
            Color front = Color.Lerp(accent, Color.white, 0.44f);
            Color detail = Color.Lerp(accent, Color.white, 0.84f);
            var image = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f);
                float outer = Mathf.Min(RoundedDistance(point, 4, 7, 60, 46, 8),
                    RoundedDistance(point, 4, 34, 32, 55, 6));
                float face = RoundedDistance(point, 5, 8, 59, 43, 7);
                Color color = Color.Lerp(outline, back, Coverage(outer + 1.7f));
                color = Color.Lerp(color, front, Coverage(face + 1.4f));
                float along = RoundedDistance(point, 11, 35, 53, 39, 2);
                color = Color.Lerp(color, Color.Lerp(front, Color.white, 0.65f), Coverage(along) * 0.8f);
                float mark = MotifDistance(point - new Vector2(32, 23), look);
                color = Color.Lerp(color, outline, Coverage(mark - 0.9f));
                color = Color.Lerp(color, detail, Coverage(mark));
                color.a = Coverage(outer);
                image[y * Size + x] = color;
            }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(image);
            texture.Apply(false, true);
            return texture;
        }

        private static float RoundedDistance(Vector2 p, float left, float bottom, float right, float top, float radius)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - (left + right) * 0.5f) - (right - left) * 0.5f + radius,
                Mathf.Abs(p.y - (bottom + top) * 0.5f) - (top - bottom) * 0.5f + radius);
            return new Vector2(Mathf.Max(0, d.x), Mathf.Max(0, d.y)).magnitude
                + Mathf.Min(Mathf.Max(d.x, d.y), 0) - radius;
        }

        private static float Coverage(float distance) => Mathf.Clamp01(0.5f - distance);

        private static float MotifDistance(Vector2 p, FolderLook look)
        {
            if (look == FolderLook.Ribbon)
            {
                float side = Mathf.Abs(p.x);
                float lobe = Mathf.Max(side - 9, Mathf.Abs(p.y) - (1.5f + side * 0.55f));
                return Mathf.Min(lobe, p.magnitude - 2.8f);
            }
            if (look == FolderLook.Blossom)
            {
                float result = p.magnitude - 3;
                for (int i = 0; i < 5; i++)
                {
                    float angle = i * Mathf.PI * 2 / 5 + Mathf.PI / 2;
                    var petal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 4.5f;
                    result = Mathf.Min(result, (p - petal).magnitude - 3.6f);
                }
                return result;
            }
            if (look == FolderLook.Star)
            {
                float angle = Mathf.Atan2(p.y, p.x);
                return p.magnitude - (4.6f + 3.7f * Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 2)), 0.35f));
            }
            return 100;
        }
    }
}


