using Newtonsoft.Json;

namespace Bingo_DEF;

public sealed class Puntuacion
{
    public string Nick { get; set; } = string.Empty;
    public string Emoji { get; set; } = string.Empty;
    public int Lineas { get; set; }
    public int Bingos { get; set; }
    public int Puntos => Bingos * 3 + Lineas;

    /// <summary>Solo en el historial.</summary>
    [JsonIgnore] public int NochesGanadas { get; set; }
}

/// <summary>
/// Premios de la noche por persona. Se guarda en disco por si se cierra la app,
/// y cada noche queda además en el historial.
/// </summary>
public sealed class Marcador
{
    public sealed record Guardado(DateTime Noche, List<Puntuacion> Lista, int Partidas = 0);

    private readonly string _archivo;
    private readonly string _archivoHistorial;
    private readonly List<Guardado> _historial = new();
    private List<Puntuacion> _lista = new();
    private DateTime _noche = Noche;

    public Marcador(string archivo)
    {
        _archivo = archivo;
        _archivoHistorial = Path.Combine(Path.GetDirectoryName(archivo)!, "historial.json");
        LeerHistorial();
        try
        {
            var guardado = JsonConvert.DeserializeObject<Guardado>(File.ReadAllText(archivo));
            if (guardado != null)
                Apuntar(guardado); // La última noche de antes de haber historial
            if (guardado?.Noche == _noche)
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
        if (_noche != Noche)
        {
            // La app se quedó abierta desde otra noche, que ya está en el historial
            _noche = Noche;
            _lista = new();
            Partidas = 0;
        }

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
            var noche = new Guardado(_noche, _lista, Partidas);
            File.WriteAllText(_archivo, JsonConvert.SerializeObject(noche));
            Apuntar(noche);
            // Se escribe aparte y se cambia de golpe: un cierre a medias no borra las noches anteriores
            File.WriteAllText(_archivoHistorial + ".tmp", JsonConvert.SerializeObject(_historial));
            File.Move(_archivoHistorial + ".tmp", _archivoHistorial, true);
        }
        catch { } // Sin guardar, el marcador sigue en pantalla
    }

    private void Apuntar(Guardado noche)
    {
        _historial.RemoveAll(n => n.Noche == noche.Noche);
        if (noche.Lista.Count > 0)
            _historial.Add(noche with { Lista = [.. noche.Lista] });
    }

    private void LeerHistorial()
    {
        if (!File.Exists(_archivoHistorial)) return;
        try
        {
            _historial.AddRange(JsonConvert.DeserializeObject<List<Guardado>>(File.ReadAllText(_archivoHistorial))!);
        }
        catch
        {
            // Dañado: se aparta en vez de escribir encima
            try { File.Move(_archivoHistorial, _archivoHistorial + ".roto", true); } catch { }
        }
    }

    /// <summary>Todas las noches con algún premio, la última primero.</summary>
    public IReadOnlyList<Guardado> Noches => _historial.OrderByDescending(n => n.Noche).ToList();

    public static List<Puntuacion> Ganadores(IReadOnlyCollection<Puntuacion> lista) =>
        lista.Where(p => p.Puntos == lista.Max(x => x.Puntos)).ToList();

    /// <summary>La suma de todas las noches, por persona.</summary>
    public IReadOnlyList<Puntuacion> Total => _historial
        .OrderBy(n => n.Noche)
        .SelectMany(n => n.Lista.Select(p => (Persona: p, Gana: Ganadores(n.Lista).Contains(p))))
        .GroupBy(x => x.Persona.Nick, StringComparer.CurrentCultureIgnoreCase)
        .Select(g => new Puntuacion
        {
            Nick = g.Last().Persona.Nick,
            Emoji = g.Last().Persona.Emoji,
            Bingos = g.Sum(x => x.Persona.Bingos),
            Lineas = g.Sum(x => x.Persona.Lineas),
            NochesGanadas = g.Count(x => x.Gana)
        })
        .OrderByDescending(p => p.Puntos).ThenByDescending(p => p.NochesGanadas).ToList();
}
