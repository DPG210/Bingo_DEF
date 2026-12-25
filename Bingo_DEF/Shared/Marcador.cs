using Newtonsoft.Json;

namespace Bingo_DEF;

public sealed class Puntuacion
{
    public string Nick { get; set; } = string.Empty;
    public string Emoji { get; set; } = string.Empty;
    public int Lineas { get; set; }
    public int Bingos { get; set; }
    public int Puntos => Bingos * 3 + Lineas;
}

/// <summary>Premios de la noche por persona. Se guarda en disco por si se cierra la app.</summary>
public sealed class Marcador
{
    private sealed record Guardado(DateTime Noche, List<Puntuacion> Lista, int Partidas = 0);

    private readonly string _archivo;
    private List<Puntuacion> _lista = new();

    public Marcador(string archivo)
    {
        _archivo = archivo;
        try
        {
            var guardado = JsonConvert.DeserializeObject<Guardado>(File.ReadAllText(archivo));
            if (guardado?.Noche == Noche)
            {
                _lista = guardado.Lista;
                Partidas = guardado.Partidas;
            }
        }
        catch { } // Primera vez o archivo dañado: se empieza de cero
    }

    // La noche acaba a las 8 de la mañana, no a medianoche
    private static DateTime Noche => DateTime.Now.AddHours(-8).Date;

    /// <summary>Partidas de la noche que han acabado en bingo.</summary>
    public int Partidas { get; private set; }

    public IReadOnlyList<Puntuacion> Clasificacion => _lista
        .OrderByDescending(p => p.Puntos).ThenByDescending(p => p.Bingos).ToList();

    /// <param name="primerBingo">El primero de la partida: si hay varios, la partida cuenta una vez.</param>
    public void Sumar(string nick, string emoji, bool bingo, bool primerBingo)
    {
        if (primerBingo) Partidas++;
        var p = _lista.Find(x => string.Equals(x.Nick, nick, StringComparison.CurrentCultureIgnoreCase));
        if (p is null)
            _lista.Add(p = new Puntuacion { Nick = nick });

        p.Emoji = emoji;
        if (bingo) p.Bingos++;
        else p.Lineas++;
        Guardar();
    }

    /// <summary>Quita un premio dado por error.</summary>
    public void Restar(string nick, bool bingo, bool primerBingo)
    {
        var p = _lista.Find(x => string.Equals(x.Nick, nick, StringComparison.CurrentCultureIgnoreCase));
        if (p is null) return;

        if (bingo) p.Bingos = Math.Max(0, p.Bingos - 1);
        else p.Lineas = Math.Max(0, p.Lineas - 1);
        if (primerBingo) Partidas = Math.Max(0, Partidas - 1);
        if (p.Puntos == 0) _lista.Remove(p);
        Guardar();
    }

    public void Borrar()
    {
        _lista.Clear();
        Partidas = 0;
        Guardar();
    }

    private void Guardar()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_archivo)!);
            File.WriteAllText(_archivo, JsonConvert.SerializeObject(new Guardado(Noche, _lista, Partidas)));
        }
        catch { } // Sin guardar, el marcador sigue en pantalla
    }
}
