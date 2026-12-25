namespace Bingo_DEF;

/// <summary>Nieve o dibujos del tema que caen sin parar, en un GraphicsView.</summary>
public sealed class Nieve : IDrawable
{
    private sealed class Copo
    {
        public float X, Y, Vel, Radio, Fase;
    }

    private Copo[] _copos = [];
    private string[] _dibujos = [];
    private bool _sube;

    public void Cambiar(Tema tema)
    {
        _dibujos = tema.Cae;
        _sube = tema.Sube;
        _copos = Enumerable.Range(0, EsNieve ? 60 : 18).Select(_ => new Copo
        {
            X = Random.Shared.NextSingle(),
            Y = Random.Shared.NextSingle(),
            Vel = 0.03f + Random.Shared.NextSingle() * 0.06f,
            Radio = 2 + Random.Shared.NextSingle() * 4,
            Fase = Random.Shared.NextSingle() * 6.28f
        }).ToArray();
    }

    private bool EsNieve => _dibujos is ["•"];

    public void Avanzar(float segundos)
    {
        foreach (var c in _copos)
        {
            c.Y += c.Vel * segundos;
            c.Fase += segundos;
            if (c.Y > 1.05f)
            {
                c.Y = -0.05f;
                c.X = Random.Shared.NextSingle();
            }
        }
    }

    public void Draw(ICanvas canvas, RectF area)
    {
        if (_dibujos.Length == 0) return;
        canvas.FillColor = Colors.White.WithAlpha(0.6f);
        canvas.Alpha = EsNieve ? 1 : 0.75f;
        for (int i = 0; i < _copos.Length; i++)
        {
            var c = _copos[i];
            float x = (c.X + MathF.Sin(c.Fase) * 0.01f) * area.Width;
            float y = (_sube ? 1 - c.Y : c.Y) * area.Height;
            if (EsNieve)
            {
                canvas.FillCircle(x, y, c.Radio);
                continue;
            }
            canvas.FontSize = 16 + c.Radio * 2.5f;
            canvas.DrawString(_dibujos[i % _dibujos.Length], x, y, HorizontalAlignment.Center);
        }
    }
}
