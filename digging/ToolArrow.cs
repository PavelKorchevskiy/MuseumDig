using Godot;

/// <summary>
/// Зелёная стрелка над плиткой, к которой можно применить выбранный
/// инструмент. Нарисована кодом (пиксель-арт 15x19, без внешних картинок):
/// зелёная заливка, тёмно-зелёный контур, по стрелке сверху вниз бежит
/// светлая полоса. Стрелка слегка покачивается вверх-вниз.
/// </summary>
public partial class ToolArrow : Sprite2D
{
    private const int W = 15, H = 19;
    private const int FrameCount = 10;
    private const float FrameTime = 0.07f;
    private const float PixelScale = 2f;

    private static readonly Color Fill = new Color(0.36f, 0.84f, 0.32f);
    private static readonly Color Shade = new Color(0.22f, 0.62f, 0.22f);
    private static readonly Color Shine = new Color(0.78f, 1.00f, 0.66f);
    private static readonly Color Outline = new Color(0.06f, 0.30f, 0.10f);

    private static Texture2D[] _frames;
    private float _time;

    public override void _Ready()
    {
        _frames ??= BuildFrames();
        Texture = _frames[0];
        TextureFilter = TextureFilterEnum.Nearest;
        Scale = new Vector2(PixelScale, PixelScale);
        Offset = new Vector2(0, -H / 2f);   // низ (остриё) стрелки — в точке Position
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _time += (float)delta;

        // Полоса блика проходит сверху вниз, затем короткая пауза
        int cycle = FrameCount + 6;
        int step = (int)(_time / FrameTime) % cycle;
        Texture = _frames[step < FrameCount ? step : 0];

        // Покачивание: остриё "кивает" в плитку
        Offset = new Vector2(0, -H / 2f - 1.5f - 1.5f * Mathf.Sin(_time * 5f));
    }

    /// <summary>Маска стрелки: 0 — пусто, 1 — тело. Древко 5px, наконечник шириной 13px.</summary>
    private static bool Inside(int x, int y)
    {
        int cx = W / 2;
        if (y >= 1 && y <= 9) return x >= cx - 2 && x <= cx + 2;      // древко
        if (y >= 10 && y <= 17)                                        // наконечник
        {
            int half = 6 - (y - 10) * 6 / 7;
            return x >= cx - half && x <= cx + half;
        }
        return false;
    }

    private static Texture2D[] BuildFrames()
    {
        var frames = new Texture2D[FrameCount];
        for (int f = 0; f < FrameCount; f++)
        {
            var img = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
            int band = -3 + f * (H + 4) / FrameCount;   // позиция блика

            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (Inside(x, y))
                    {
                        Color c = x > W / 2 + 1 ? Shade : Fill;               // правая сторона в тени
                        if (y >= band && y <= band + 2) c = Shine;            // бегущий блик
                        img.SetPixel(x, y, c);
                    }
                    else if (Inside(x - 1, y) || Inside(x + 1, y) || Inside(x, y - 1) || Inside(x, y + 1))
                    {
                        img.SetPixel(x, y, Outline);
                    }
                }
            }
            frames[f] = ImageTexture.CreateFromImage(img);
        }
        return frames;
    }
}
