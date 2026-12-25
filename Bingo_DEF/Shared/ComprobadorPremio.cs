using Newtonsoft.Json.Linq;

namespace Bingo_DEF;

/// <param name="Correcto">null si no se pudo comprobar.</param>
/// <param name="Filas">Las 3 filas del cartón que se comprobó.</param>
/// <param name="Numeros">Los números que forman el premio.</param>
public sealed record ResultadoPremio(bool? Correcto, string Texto, int[][] Filas, int[] Numeros, int[] Faltan);

/// <summary>Comprueba si un premio cantado es correcto con las bolas que ya han salido.</summary>
public static class ComprobadorPremio
{
    /// <param name="cartones">Lista de cartones; cada cartón son 3 filas de 5 números.</param>
    public static ResultadoPremio Comprobar(string premio, JToken? cartones, IReadOnlyCollection<int> bolas)
    {
        var leidos = LeerCartones(cartones);
        if (leidos is null)
            return new(null, "⚠️ No se pudo comprobar solo: mira el cartón.", [], [], []);

        // Para línea basta una fila; para bingo hace falta el cartón entero
        var mejor = Opciones(premio, leidos)
            .Select(x => (x.Carton, x.Numeros, Faltan: x.Numeros.Where(n => !bolas.Contains(n)).Order().ToArray()))
            .MinBy(x => x.Faltan.Length);

        string texto;
        if (mejor.Faltan.Length == 0)
            texto = premio == "BINGO"
                ? $"✅ Correcto: cartón {mejor.Carton} completo."
                : $"✅ Correcta: cartón {mejor.Carton} ({string.Join(", ", mejor.Numeros)}).";
        else
            texto = mejor.Faltan.Length <= 5
                ? $"❌ Cartón {mejor.Carton}: falta {string.Join(", ", mejor.Faltan)}."
                : $"❌ Cartón {mejor.Carton}: faltan {mejor.Faltan.Length} números.";

        return new(mejor.Faltan.Length == 0, texto, leidos[mejor.Carton - 1], mejor.Numeros, mejor.Faltan);
    }

    /// <summary>La bola con la que se completó el premio por primera vez. null si no está completo o no se sabe.</summary>
    /// <param name="bolas">En el orden en que han salido.</param>
    public static int? BolaDelPremio(string premio, JToken? cartones, IReadOnlyList<int> bolas)
    {
        if (LeerCartones(cartones) is not { } leidos) return null;

        var orden = bolas.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        var completas = Opciones(premio, leidos)
            .Where(x => x.Numeros.All(orden.ContainsKey))
            .Select(x => x.Numeros.Max(n => orden[n]))
            .ToList();
        return completas.Count > 0 ? bolas[completas.Min()] : null;
    }

    private static IEnumerable<(int Carton, int[] Numeros)> Opciones(string premio, List<int[][]> cartones) => cartones
        .SelectMany((filas, i) => premio == "BINGO"
            ? new[] { (Carton: i + 1, Numeros: filas.SelectMany(f => f).ToArray()) }
            : filas.Select(f => (Carton: i + 1, Numeros: f)).ToArray());

    private static List<int[][]>? LeerCartones(JToken? cartones)
    {
        try
        {
            var leidos = cartones?.ToObject<List<int[][]>>();
            bool validos = leidos is { Count: > 0 } && leidos.All(c =>
                c is { Length: 3 }
                && c.All(f => f is { Length: 5 })
                && c.SelectMany(f => f).Distinct().Count() == 15);
            return validos ? leidos : null;
        }
        catch
        {
            return null;
        }
    }
}
