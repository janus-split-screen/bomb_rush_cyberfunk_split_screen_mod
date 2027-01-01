using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SplitScreen;

/// The crown: thick, jagged and a little too large, drawn like the game's characters, with a black outline and hard shadows.
static class CrownModel
{
    static readonly Color[] paint =
    {
        new(1f, 0.74f, 0.05f),      // gold
        new(1f, 0.89f, 0.33f),      // light gold
        new(0.95f, 0.5f, 0.05f),    // dark gold
        new(0.93f, 0.12f, 0.3f),    // red
        new(0.1f, 0.83f, 0.9f),     // blue
        new(0.5f, 0.07f, 0.3f),     // the cloth
    };
    const int Points = 5, Around = 60;

    static readonly List<Vector3> v = new(), n = new();
    static readonly List<Vector2> uv = new();
    static readonly List<int> tri = new();

    /// A sheet of so many by so many squares, smooth all over, in one colour.
    static void Sheet(int across, int up, int color, Func<float, float, Vector3> at)
    {
        int b = v.Count, w = across + 1;
        for (int j = 0; j <= up; j++)
            for (int i = 0; i <= across; i++)
            {
                float s = (float)i / across, t = (float)j / up;
                v.Add(at(s, t)); uv.Add(new Vector2((color + 0.5f) / paint.Length, 0.5f));
                const float e = 0.002f;
                var normal = Vector3.Cross(at(s, Mathf.Min(1, t + e)) - at(s, Mathf.Max(0, t - e)), at(s + e, t) - at(s - e, t)) * 1e5f;
                n.Add(normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.zero);
            }
        for (int j = 0; j < up; j++)
            for (int i = 0; i < across; i++)
            {
                int k = b + j * w + i;
                tri.AddRange(new[] { k, k + w, k + 1, k + 1, k + w, k + w + 1 });
            }
    }

    static Vector3 Round(float turn, float r, float y) => new(Mathf.Cos(turn * 2 * Mathf.PI) * r, y, Mathf.Sin(turn * 2 * Mathf.PI) * r);

    static void Ring(float radius, float y, float thick, float high, int color)
        => Sheet(Around, 12, color, (s, t) => Round(s, radius + Mathf.Cos(t * 2 * Mathf.PI) * thick, y + Mathf.Sin(t * 2 * Mathf.PI) * high));

    static void Ball(Vector3 at, Quaternion turned, Vector3 size, int color)
    {
        int from = n.Count;
        Sheet(14, 10, color, (s, t) =>
        {
            float up = (t - 0.5f) * Mathf.PI;
            return at + turned * Vector3.Scale(size, new Vector3(Mathf.Cos(s * 2 * Mathf.PI) * Mathf.Cos(up), Mathf.Sin(up), Mathf.Sin(s * 2 * Mathf.PI) * Mathf.Cos(up)));
        });
        for (int i = from; i < n.Count; i++) if (n[i] == Vector3.zero) n[i] = (v[i] - at).normalized;
    }

    /// How high the wall is there: five points with deep gaps.
    static float Top(float turn)
    {
        float x = Mathf.Repeat(turn * Points, 1);
        return Mathf.Lerp(0.5f, 0.2f, Mathf.Min(x, 1 - x) * 2);
    }
    /// It opens upwards.
    static float Wide(float y) => 0.33f + 0.3f * y * y;

    static Mesh Build()
    {
        v.Clear(); n.Clear(); uv.Clear(); tri.Clear();
        const float thick = 0.03f;
        Sheet(Around, 6, 0, (s, t) => Round(s, Wide(t * Top(s)) + thick * (1 - 0.6f * t), t * Top(s)));
        Sheet(Around, 6, 2, (s, t) => Round(-s, Wide(t * Top(-s)) - thick * (1 - 0.6f * t), t * Top(-s)));
        Sheet(Around, 1, 1, (s, t) => Round(s, Wide(Top(s)) + thick * Mathf.Lerp(0.4f, -0.4f, t), Top(s)));
        Ring(0.345f, 0.02f, 0.055f, 0.04f, 1);
        Ring(0.35f, 0.16f, 0.045f, 0.025f, 1);
        // The cloth inside.
        Sheet(Around, 8, 5, (s, t) => Round(s, 0.32f * Mathf.Cos(t * Mathf.PI / 2), 0.08f + 0.2f * Mathf.Sin(t * Mathf.PI / 2)));
        for (int i = 0; i < Points; i++)
        {
            float tip = (float)i / Points, gap = (i + 0.5f) / Points;
            Ball(Round(tip, Wide(0.5f), 0.52f), Quaternion.identity, Vector3.one * 0.062f, 1);
            Ball(Round(tip, 0.375f, 0.09f), Quaternion.LookRotation(Round(tip, 1, 0)), new Vector3(0.065f, 0.045f, 0.035f), 3);
            Ball(Round(gap, 0.37f, 0.09f), Quaternion.LookRotation(Round(gap, 1, 0)), new Vector3(0.035f, 0.035f, 0.03f), 4);
        }
        var m = new Mesh();
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
        return m;
    }

    public static GameObject Make()
    {
        var go = new GameObject("SplitScreenCrown");
        go.AddComponent<MeshFilter>().mesh = Build();
        var r = go.AddComponent<MeshRenderer>();
        var colors = new Texture2D(paint.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        colors.SetPixels(paint); colors.Apply();
        var shader = Shader.Find("Reptile/Ambient Character") ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == "Reptile/Ambient Character") ?? Shader.Find("Unlit/Texture");
        r.material = new Material(shader) { mainTexture = colors };
        return go;
    }
}
