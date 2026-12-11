using Godot;
using System;
using System.Collections.Generic;

// 선전 포스터·현수막의 글자는 실제 언어가 아니라 이 세계의 가상 문자다.
// 원·마름모·톱니·꺾쇠·점 조합의 글리프를 같은 체계로 반복해 절차적으로 그린다.
// 실제 알파벳·한글·한자·가나와 닮은 모양은 쓰지 않는다(docs/art-direction.md).
public static class PropagandaPoster
{
    private static readonly Dictionary<string, ImageTexture> Cache = new();
    private static readonly Color Paper = new("e8dcc0");
    private static readonly Color Ink = new("2a2622");
    private static readonly Color Brass = new("a88349");

    public static MeshInstance3D Create(Vector2 size, bool banner, int seed, out StandardMaterial3D material)
    {
        material = new StandardMaterial3D
        {
            AlbedoTexture = Texture(banner, seed, friendly: true),
            Roughness = .9f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
        };
        return new MeshInstance3D
        {
            Name = banner ? "PropagandaBanner" : "PropagandaPoster",
            Mesh = new QuadMesh { Size = size },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    public static void SetTeam(StandardMaterial3D material, bool banner, int seed, bool friendly)
        => material.AlbedoTexture = Texture(banner, seed, friendly);

    private static ImageTexture Texture(bool banner, int seed, bool friendly)
    {
        string key = $"{banner}-{seed}-{friendly}";
        if (Cache.TryGetValue(key, out ImageTexture cached)) return cached;
        Color team = friendly ? TeamMaterials.FriendlyColor : TeamMaterials.EnemyColor;
        Image image = banner ? DrawBanner(seed, team) : DrawPoster(seed, team);
        image.GenerateMipmaps();
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        Cache[key] = texture;
        return texture;
    }

    private static Image DrawPoster(int seed, Color team)
    {
        var image = Image.CreateEmpty(128, 192, false, Image.Format.Rgba8);
        image.Fill(Paper);
        Rect(image, 0, 0, 128, 192, Brass);
        Rect(image, 5, 5, 118, 182, Paper);
        Rect(image, 5, 5, 118, 34, team);
        GlyphRow(image, 14, 12, 5, 20, seed, Colors.White);
        // 가운데 문장: 톱니 고리 안에 마름모.
        Gear(image, 64, 78, 27, team);
        Diamond(image, 64, 78, 13, Brass, filled: true);
        Diamond(image, 64, 78, 6, Paper, filled: true);
        GlyphRow(image, 16, 118, 4, 22, seed + 7, Ink);
        GlyphRow(image, 24, 146, 3, 22, seed + 13, Ink);
        Rect(image, 5, 176, 118, 11, team);
        Soot(image, seed);
        return image;
    }

    private static Image DrawBanner(int seed, Color team)
    {
        var image = Image.CreateEmpty(256, 64, false, Image.Format.Rgba8);
        image.Fill(team);
        Rect(image, 0, 0, 256, 64, Brass);
        Rect(image, 4, 4, 248, 56, team);
        Gear(image, 34, 32, 17, Paper);
        Diamond(image, 34, 32, 7, Brass, filled: true);
        GlyphRow(image, 64, 16, 6, 32, seed + 3, Paper);
        Soot(image, seed + 5);
        return image;
    }

    // 같은 글리프 체계를 순서만 바꿔 반복한다. 씨앗이 같으면 항상 같은 문장이다.
    private static void GlyphRow(Image image, int x, int y, int count, int cell, int seed, Color color)
    {
        uint state = (uint)(seed * 2654435761u + 97);
        for (int i = 0; i < count; i++)
        {
            state = state * 1664525u + 1013904223u;
            Glyph(image, x + i * (cell + 4) + cell / 2, y + cell / 2, cell / 2 - 2, (int)(state >> 24) % 8, color);
        }
    }

    private static void Glyph(Image image, int cx, int cy, int r, int kind, Color color)
    {
        switch (kind)
        {
            case 0: Ring(image, cx, cy, r, color); Dot(image, cx, cy, 2, color); break;
            case 1: Diamond(image, cx, cy, r, color, filled: false); break;
            case 2: // 겹고리
                Ring(image, cx - r / 2, cy, r - 2, color);
                Ring(image, cx + r / 2, cy, r - 2, color);
                break;
            case 3: // 물결 점줄
                for (int i = -2; i <= 2; i++)
                    Dot(image, cx + i * r / 2, cy + (i % 2 == 0 ? -r / 3 : r / 3), 3, color);
                break;
            case 4: // 점 셋 삼각
                Dot(image, cx, cy - r + 3, 3, color);
                Dot(image, cx - r + 3, cy + r - 3, 3, color);
                Dot(image, cx + r - 3, cy + r - 3, 3, color);
                break;
            case 5: Gear(image, cx, cy, r, color); break;
            case 6: // 반고리와 가로획
                for (int a = 0; a <= 180; a += 6)
                {
                    double rad = a * Math.PI / 180;
                    Dot(image, cx + (int)(Math.Cos(rad) * r), cy - (int)(Math.Sin(rad) * r), 2, color);
                }
                Rect(image, cx - r, cy + r - 3, r * 2, 4, color);
                break;
            default: // 높이가 다른 눈금 셋
                Rect(image, cx - r, cy - r / 2, 4, r + r / 2, color);
                Rect(image, cx - 2, cy - r, 4, r * 2, color);
                Rect(image, cx + r - 4, cy, 4, r, color);
                break;
        }
    }

    private static void Gear(Image image, int cx, int cy, int r, Color color)
    {
        for (int i = 0; i < 8; i++)
        {
            double rad = i * Math.PI / 4;
            Dot(image, cx + (int)(Math.Cos(rad) * r), cy + (int)(Math.Sin(rad) * r), Math.Max(2, r / 5), color);
        }
        Ring(image, cx, cy, r - 2, color);
    }

    private static void Ring(Image image, int cx, int cy, int r, Color color)
    {
        for (int a = 0; a < 360; a += 4)
        {
            double rad = a * Math.PI / 180;
            Dot(image, cx + (int)(Math.Cos(rad) * r), cy + (int)(Math.Sin(rad) * r), 2, color);
        }
    }

    private static void Diamond(Image image, int cx, int cy, int r, Color color, bool filled)
    {
        for (int dy = -r; dy <= r; dy++)
        {
            int half = r - Math.Abs(dy);
            if (filled) Rect(image, cx - half, cy + dy, half * 2 + 1, 1, color);
            else
            {
                Dot(image, cx - half, cy + dy, 2, color);
                Dot(image, cx + half, cy + dy, 2, color);
            }
        }
    }

    private static void Soot(Image image, int seed)
    {
        uint state = (uint)(seed * 40503u + 17);
        for (int i = 0; i < 26; i++)
        {
            state = state * 1664525u + 1013904223u;
            int x = (int)(state >> 16) % image.GetWidth();
            state = state * 1664525u + 1013904223u;
            int y = (int)(state >> 16) % image.GetHeight();
            Dot(image, x, y, 2, new Color(Ink, .16f));
        }
    }

    private static void Rect(Image image, int x, int y, int width, int height, Color color)
    {
        for (int py = Math.Max(0, y); py < Math.Min(image.GetHeight(), y + height); py++)
            for (int px = Math.Max(0, x); px < Math.Min(image.GetWidth(), x + width); px++)
                Blend(image, px, py, color);
    }

    private static void Dot(Image image, int cx, int cy, int radius, Color color)
    {
        for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
                if (dx * dx + dy * dy <= radius * radius) Blend(image, cx + dx, cy + dy, color);
    }

    private static void Blend(Image image, int x, int y, Color color)
    {
        if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) return;
        if (color.A >= .999f) { image.SetPixel(x, y, color); return; }
        Color under = image.GetPixel(x, y);
        image.SetPixel(x, y, under.Lerp(color, color.A));
    }
}
