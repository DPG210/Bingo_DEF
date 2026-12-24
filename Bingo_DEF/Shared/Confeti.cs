namespace Bingo_DEF;

/// <summary>Dibuja una lluvia de confeti en un GraphicsView.</summary>
public sealed class Confeti : IDrawable
{
    private sealed class Papel
    {
        public float X, Y, VelX, VelY, Giro, VelGiro, Tam;
        public Color Color = Colors.White;
    }

    private static readonly Color[] ColoresNavidad = new[] { "#E63946", "#2A9D4A", "#FFD700", "#FFFFFF" }
        .Select(c => Color.FromArgb(c)).ToArray();

    private readonly List<Papel> _papeles = new();

    // Posiciones y velocidades en proporción al tamaño de la pantalla
    public void Lanzar(int cantidad, bool navidad)
    {
        var r = Random.Shared;
        _papeles.Clear();
        for (int i = 0; i < cantidad; i++)
        {
            _papeles.Add(new Papel
            {
                X = r.NextSingle(),
                Y = -r.NextSingle() * 1.2f,
                VelX = (r.NextSingle() - 0.5f) * 0.08f,
                VelY = 0.25f + r.NextSingle() * 0.25f,
                Giro = r.NextSingle() * 360,
                VelGiro = (r.NextSingle() - 0.5f) * 500,
                Tam = 10 + r.NextSingle() * 12,
                Color = navidad ? ColoresNavidad[r.Next(ColoresNavidad.Length)] : ColoresBola.Para(r.Next(1, 91))
            });
        }
    }

    /// <returns>false cuando ya ha caído todo.</returns>
    public bool Avanzar(float segundos)
    {
        foreach (var p in _papeles)
        {
            p.X += p.VelX * segundos;
            p.Y += p.VelY * segundos;
            p.Giro += p.VelGiro * segundos;
        }
        _papeles.RemoveAll(p => p.Y > 1.1f);
        return _papeles.Count > 0;
    }

    public void Parar() => _papeles.Clear();

    public void Draw(ICanvas canvas, RectF area)
    {
        foreach (var p in _papeles)
        {
            canvas.SaveState();
            canvas.Translate(p.X * area.Width, p.Y * area.Height);
            canvas.Rotate(p.Giro);
            canvas.FillColor = p.Color;
            canvas.FillRectangle(-p.Tam / 2, -p.Tam / 4, p.Tam, p.Tam / 2);
            canvas.RestoreState();
        }
    }
}

/// <summary>Un color por decena, igual en la bola, el historial y el confeti.</summary>
public static class ColoresBola
{
    private static readonly Color[] Colores = new[]
    {
        "#FF5A5F", "#FF9F1C", "#FFD23F", "#2EC4B6", "#3A86FF", "#8338EC", "#FF4FA3", "#5BBF4A", "#A97155"
    }.Select(c => Color.FromArgb(c)).ToArray();

    public static Color Para(int numero) => Colores[Math.Min(numero / 10, 8)];
}
