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
    private sealed record Guardado(DateTime Noche, List<Puntuacion> Lista);

    private readonly string _archivo;
    private List<Puntuacion> _lista = new();

    public Marcador(string archivo)
    {
        _archivo = archivo;
        try
        {
            var guardado = JsonConvert.DeserializeObject<Guardado>(File.ReadAllText(archivo));
            if (guardado?.Noche == Noche)
                _lista = guardado.Lista;
        }
        catch { } // Primera vez o archivo dañado: se empieza de cero
    }

    // La noche acaba a las 8 de la mañana, no a medianoche
    private static DateTime Noche => DateTime.Now.AddHours(-8).Date;

    public IReadOnlyList<Puntuacion> Clasificacion => _lista
        .OrderByDescending(p => p.Puntos).ThenByDescending(p => p.Bingos).ToList();

    public void Sumar(string nick, string emoji, bool bingo)
    {
        var p = _lista.Find(x => string.Equals(x.Nick, nick, StringComparison.CurrentCultureIgnoreCase));
        if (p is null)
            _lista.Add(p = new Puntuacion { Nick = nick });

        p.Emoji = emoji;
        if (bingo) p.Bingos++;
        else p.Lineas++;
        Guardar();
    }

    public void Borrar()
    {
        _lista.Clear();
        Guardar();
    }

    private void Guardar()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_archivo)!);
            File.WriteAllText(_archivo, JsonConvert.SerializeObject(new Guardado(Noche, _lista)));
        }
        catch { } // Sin guardar, el marcador sigue en pantalla
    }
}
