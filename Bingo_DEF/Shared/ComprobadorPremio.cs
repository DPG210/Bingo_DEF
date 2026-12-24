using Newtonsoft.Json.Linq;

namespace Bingo_DEF;

/// <summary>Comprueba si un premio cantado es correcto con las bolas que ya han salido.</summary>
public static class ComprobadorPremio
{
    /// <param name="cartones">Lista de cartones; cada cartón son 3 filas de 5 números.</param>
    public static string Comprobar(string premio, JToken? cartones, IReadOnlyCollection<int> bolas)
    {
        var leidos = LeerCartones(cartones);
        if (leidos is null)
            return "⚠️ No se pudo comprobar solo: mira el cartón.";

        // Para línea basta una fila; para bingo hace falta el cartón entero
        var mejor = leidos
            .SelectMany((filas, i) => premio == "BINGO"
                ? new[] { (Carton: i + 1, Numeros: filas.SelectMany(f => f).ToArray()) }
                : filas.Select(f => (Carton: i + 1, Numeros: f)).ToArray())
            .Select(x => (x.Carton, x.Numeros, Faltan: x.Numeros.Where(n => !bolas.Contains(n)).Order().ToArray()))
            .MinBy(x => x.Faltan.Length);

        if (mejor.Faltan.Length == 0)
            return premio == "BINGO"
                ? $"✅ Correcto: cartón {mejor.Carton} completo."
                : $"✅ Correcta: cartón {mejor.Carton} ({string.Join(", ", mejor.Numeros)}).";

        return mejor.Faltan.Length <= 5
            ? $"❌ Cartón {mejor.Carton}: falta {string.Join(", ", mejor.Faltan)}."
            : $"❌ Cartón {mejor.Carton}: faltan {mejor.Faltan.Length} números.";
    }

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
