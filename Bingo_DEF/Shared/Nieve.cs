namespace Bingo_DEF;

/// <summary>Nieve que cae sin parar, dibujada en un GraphicsView.</summary>
public sealed class Nieve : IDrawable
{
    private sealed class Copo
    {
        public float X, Y, Vel, Radio, Fase;
    }

    private readonly Copo[] _copos = Enumerable.Range(0, 60).Select(_ => new Copo
    {
        X = Random.Shared.NextSingle(),
        Y = Random.Shared.NextSingle(),
        Vel = 0.03f + Random.Shared.NextSingle() * 0.06f,
        Radio = 2 + Random.Shared.NextSingle() * 4,
        Fase = Random.Shared.NextSingle() * 6.28f
    }).ToArray();

    public void Avanzar(float segundos)
    {
        foreach (var c in _copos)
        {
            c.Y += c.Vel * segundos;
            c.Fase += segundos;
            if (c.Y > 1.02f)
            {
                c.Y = -0.02f;
                c.X = Random.Shared.NextSingle();
            }
        }
    }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = Colors.White.WithAlpha(0.6f);
        foreach (var c in _copos)
            canvas.FillCircle((c.X + MathF.Sin(c.Fase) * 0.01f) * area.Width, c.Y * area.Height, c.Radio);
    }
}
