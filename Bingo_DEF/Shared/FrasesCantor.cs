using Newtonsoft.Json;

namespace Bingo_DEF;

/// <summary>
/// Lo que dice el cantor con cada bola, en paquetes. Se pueden cambiar o añadir libremente:
/// mejor de menos de 75 letras, para que quepan en la tele.
/// </summary>
public static class FrasesCantor
{
    /// <param name="PorNumero">Se dicen siempre que sale ese número.</param>
    /// <param name="Sueltas">Valen para cualquier número. Salen en la mitad de los que no tienen frase propia.</param>
    public sealed record Paquete(string Id, string Nombre, Dictionary<int, string> PorNumero, string[] Sueltas);

    private static readonly Dictionary<int, string> Clasicas = new()
    {
        [1] = "el primero de la fila",
        [2] = "el patito solo",
        [3] = "a la tercera va la vencida",
        [4] = "las patas de la silla",
        [5] = "choca esos cinco",
        [7] = "el de la suerte",
        [8] = "las gafas del abuelo",
        [9] = "las vidas... y las que le quedan al gato",
        [10] = "sobresaliente",
        [11] = "los dos palillos",
        [12] = "las campanadas",
        [13] = "¡lagarto, lagarto!",
        [14] = "el de los enamorados",
        [15] = "la niña bonita",
        [18] = "ya puede votar",
        [20] = "¡veinte de veinte!",
        [21] = "¡blackjack!",
        [22] = "los dos patitos",
        [24] = "Nochebuena",
        [25] = "Navidad",
        [28] = "¡inocente, inocente!",
        [30] = "días trae noviembre",
        [31] = "Nochevieja",
        [33] = "la edad de Cristo",
        [40] = "los cuarenta principales",
        [44] = "las dos sillas",
        [48] = "dos días enteros",
        [50] = "medio siglo",
        [52] = "las semanas del año",
        [55] = "choca los diez",
        [60] = "un minuto justo",
        [65] = "¡a jubilarse!",
        [66] = "las dos cerezas",
        [69] = "del derecho y del revés",
        [70] = "¡qué bien los lleva!",
        [77] = "las dos banderas",
        [80] = "la vuelta al mundo",
        [88] = "los dos muñecos de nieve",
        [89] = "¡casi, casi el último!",
        [90] = "el abuelo",
    };

    private static readonly Dictionary<int, string> Cunado = new()
    {
        [1] = "como yo, ninguno",
        [2] = "dos cañas, jefe, y algo de picar",
        [4] = "cuatro duros me costó a mí",
        [5] = "en cinco minutos te lo arreglo yo",
        [7] = "como el siete de España, pero de los de antes",
        [10] = "los que le echo yo a la barbacoa",
        [11] = "once tíos corriendo, y yo lo haría mejor",
        [12] = "las doce, hora del vermut",
        [16] = "válvulas, eso sí que era un coche",
        [18] = "hoyos, y el diecinueve es el bar",
        [20] = "duros, y te invitabas a una ronda",
        [23] = "de febrero, yo me acuerdo perfectamente",
        [25] = "grados, el aire ni tocarlo",
        [33] = "un tercio bien frío, por favor",
        [40] = "a los cuarenta estaba yo hecho un toro",
        [47] = "esto me lo ha dicho uno que entiende",
        [50] = "eso con cincuenta euros lo tenías hecho",
        [55] = "la jubilación buena, la de antes",
        [66] = "la ruta, la hice yo en moto... casi",
        [82] = "el Mundial de Naranjito, eso era fútbol",
        [90] = "a noventa por la izquierda, y que esperen",
    };

    private static readonly string[] CunadoSueltas =
    [
        "eso te lo consigo yo a mitad de precio",
        "¿cuánto te ha costado? Te han timado",
        "yo de esto entiendo un rato",
        "tú hazme caso a mí",
        "esto antes no pasaba",
        "el mejor jamón, el que compro yo",
        "ya te lo dije yo",
        "eso se arregla con un poco de cinta",
        "¿instrucciones? Eso es para cobardes",
        "por ahí no, que yo conozco un atajo",
        "yo no digo nada, pero ya lo digo todo",
        "en mi pueblo eso es gratis",
        "a mí no me engañan, que tengo mucha calle",
        "la tortilla, con cebolla, y no hay más que hablar",
        "tengo un colega que te lo deja tirado",
        "esa barbacoa no la enciendas tú, trae",
        "yo controlo, yo controlo",
        "eso lo hago yo con los ojos cerrados",
        "si yo fuera el entrenador, otro gallo cantaría",
        "donde esté un diésel...",
        "el truco está en el carbón",
        "no es por presumir, pero presumo",
        "yo es que soy muy de campo",
        "ese bar era bueno cuando lo conocía yo solo",
        "dame el mando, que tú no sabes",
        "aparta, que esto lo aparco yo a la primera",
        "¿vino? Este de tres euros da mil vueltas a los caros",
        "lo leí en internet, así que es verdad",
        "a esta ronda invito yo... la próxima",
        "madrugar es de listos, por eso me levanto a las once",
    ];

    // Doble sentido, para adultos
    private static readonly Dictionary<int, string> Picantes = new()
    {
        [2] = "dos no riñen si uno está debajo",
        [6] = "le falta un nueve para pasarlo bien",
        [9] = "este va buscando un seis",
        [20] = "centímetros, dice él",
        [22] = "los dos patitos, y sin bañador",
        [30] = "segundos, y se quedó tan ancho",
        [50] = "y sin necesidad de pastillita",
        [66] = "casi, casi... date la vuelta",
        [68] = "a uno de la felicidad",
        [69] = "¡aquí nadie pasa hambre!",
        [70] = "uno más, y sin mirarse a la cara",
        [80] = "despacito, que cruje la cadera",
        [88] = "dos gorditas bien puestas",
        [90] = "ya no se levanta, pero sale",
    };

    private static readonly string[] PicantesSueltas =
    [
        "entra solo, pero con cariño",
        "mételo tú, que a mí me da la risa",
        "¡qué bola más gorda!",
        "sácala despacio, que la disfrute",
        "más fuerte, que no lo he sentido",
        "no pares ahora, que estoy a punto",
        "con luz o sin luz, tú márcalo",
        "el tamaño no importa... mentira",
        "agárralo bien, que se te escapa",
        "otra vez a medias, como mi ex",
        "ha salido mojada, qué alegría",
        "quien no la mete, no canta",
        "tócalo, que no muerde",
        "ya está dentro, ¿lo notas?",
        "dura poco, pero con qué ganas",
        "ponte cómodo, que esto va para largo",
        "si te gusta, gime; si no, disimula",
        "qué manos tienes, sigue removiendo",
        "por detrás también cuenta",
        "a mi vecina la oigo cantar bingo cada noche",
        "la primera vez siempre duele un poco",
        "no es la bola, es cómo la mueves",
        "abre bien el cartón, que voy",
        "hoy mojas... el churro en el chocolate",
        "de rodillas también se puede marcar",
        "¿ya? Si acababa de empezar",
        "se me ha puesto dura... la silla",
        "con ese movimiento de muñeca, llegas al bingo",
        "sin prisa, que lo bueno es el roce",
        "esto con los calcetines puestos no luce",
    ];

    private static readonly string[] Chistes =
    [
        "¿Qué hace una abeja en el gimnasio? Zumba",
        "¿Qué le dice un pez a otro? Nada",
        "¿El colmo de un jardinero? Que lo dejen plantado",
        "¿Qué le dice un gusano a otro? Me voy a dar una vuelta a la manzana",
        "¿Cuál es el café más peligroso? El ex preso",
        "¿Qué hace un perro con un taladro? Ta-ladrando",
        "¿Cuál es el animal más antiguo? La cebra, que va en blanco y negro",
        "¿Qué le dice un techo a otro? Techo de menos",
        "¿Cómo se despiden los químicos? Ácido un placer",
        "¿Cuál es el último animal del mundo? El del fin",
        "¿Qué le dice el cero al ocho? Bonito cinturón",
        "¿Qué hace una vaca al sol? Leche en polvo",
        "¿Qué le dice una impresora a otra? ¿Esa hoja es tuya o es impresión mía?",
        "¿Por qué el libro de mates está triste? Tiene muchos problemas",
        "¿Cuál es el colmo de un electricista? Que no le sigan la corriente",
        "¿Qué hace un pez mago? Nada por aquí, nada por allá",
        "¿Cuál es la fruta más paciente? Es pera",
        "¿Cuál es la fruta más divertida? La naranja ja ja",
        "¿Dónde cuelga Superman la capa? En su-perchero",
        "¿Qué le dice un semáforo a otro? No me mires, que me estoy cambiando",
        "Tengo un perro que se llama Wifi, y no siempre lo encuentro",
        "¿Cómo se queda un mago después de comer? Magordito",
        "Iba a contar un chiste de vacas, pero es muuuy malo",
        "¿Qué le dice una pared a otra? Nos vemos en la esquina",
        "¿El colmo de un astronauta? Que le falte espacio",
        "¿Qué pasa si tiras un pato al agua? Nada",
        "Ayer me tiraron un piano. Qué suerte, casi me toca",
        "¿Cuál es el colmo de Aladino? Tener mal genio",
        "¿Qué le dice el tomate a la nevera? Cierra, que me estoy poniendo rojo",
        "Estoy a dieta de bingo: solo como líneas",
        "¿Cuál es el colmo de un panadero? Que le salga un hijo muy tostón",
        "Me gustan las matemáticas... menos",
        "¿Qué hace un mudo bailando? Una mudanza",
        "¿Qué hace un podólogo enfadado? Se levanta con mal pie",
        "He hecho dieta dos semanas y solo he perdido catorce días",
        "Mi cartón es como mi cuenta: todo vacío",
    ];

    public static readonly Paquete[] Todos =
    [
        new("", "Sin frases", [], []),
        new("clasicas", "Clásicas", Clasicas, []),
        new("cunado", "De cuñao", Cunado, CunadoSueltas),
        new("chistes", "Chistes malos", [], Chistes),
        new("picantes", "Picantes (+18)", Picantes, PicantesSueltas),
        new("mezcla", "Todo mezclado (+18)", [], []),
        new(SoloPropias, "Solo las nuestras", [], []),
    ];

    private static readonly Dictionary<(string, int), string> _dichas = new();
    private static readonly Dictionary<string, List<string>> _porDecir = new();

    private const string SoloPropias = "propias";

    /// <param name="Numero">null si vale para cualquier número.</param>
    public sealed record Propia(int? Numero, string Texto);

    private static readonly List<Propia> _propias = new();
    private static string? _archivo;

    /// <summary>Las escritas en la app. Se mezclan con el paquete elegido y mandan sobre él.</summary>
    public static IReadOnlyList<Propia> Propias => _propias;

    public static void CargarPropias(string archivo)
    {
        _archivo = archivo;
        _propias.Clear();
        if (!File.Exists(archivo)) return;
        try { _propias.AddRange(JsonConvert.DeserializeObject<List<Propia>>(File.ReadAllText(archivo))!); }
        catch { try { File.Move(archivo, archivo + ".roto", true); } catch { } } // Se aparta en vez de escribir encima
    }

    /// <param name="ultimaBola">Conserva su frase, por si se repite.</param>
    public static void AñadirPropia(Propia frase, int ultimaBola)
    {
        _propias.Add(frase);
        GuardarPropias(ultimaBola);
    }

    public static void QuitarPropia(Propia frase, int ultimaBola)
    {
        _propias.Remove(frase);
        GuardarPropias(ultimaBola);
    }

    private static void GuardarPropias(int ultimaBola)
    {
        _porDecir.Remove(SoloPropias);
        foreach (var clave in _dichas.Keys.Where(k => k.Item2 != ultimaBola).ToList()) _dichas.Remove(clave);
        try
        {
            File.WriteAllText(_archivo + ".tmp", JsonConvert.SerializeObject(_propias));
            File.Move(_archivo + ".tmp", _archivo!, true);
        }
        catch { } // Valen hasta cerrar la app
    }

    /// <summary>La misma para cada bola durante toda la partida: se prepara antes de que salga y se puede repetir.</summary>
    public static string Para(Paquete paquete, int numero)
    {
        if (!_dichas.TryGetValue((paquete.Id, numero), out var frase))
            _dichas[(paquete.Id, numero)] = frase = Elegir(paquete, numero);
        return frase;
    }

    /// <summary>Partida nueva, frases nuevas.</summary>
    public static void Reiniciar() => _dichas.Clear();

    private static string Elegir(Paquete paquete, int numero)
    {
        if (paquete.Id == "") return string.Empty;

        var suyas = _propias.Where(p => p.Numero == numero).ToArray();
        if (suyas.Length > 0) return suyas[Random.Shared.Next(suyas.Length)].Texto;

        // Las nuestras sin número: una de cada cuatro bolas, o la mitad si solo se quieren esas
        var sueltas = _propias.Where(p => p.Numero is null).Select(p => p.Texto).ToArray();
        if (sueltas.Length > 0 && Random.Shared.Next(paquete.Id == SoloPropias ? 2 : 4) == 0)
            return DeLaBolsa(SoloPropias, sueltas);

        if (paquete.Id == "mezcla")
        {
            var conFrases = Todos.Where(p => p.PorNumero.Count + p.Sueltas.Length > 0).ToArray();
            paquete = conFrases[Random.Shared.Next(conFrases.Length)];
        }

        if (paquete.PorNumero.TryGetValue(numero, out var propia)) return propia;
        if (paquete.Sueltas.Length == 0 || Random.Shared.Next(2) == 0) return string.Empty;

        return DeLaBolsa(paquete.Id, paquete.Sueltas);
    }

    // No se repite ninguna hasta que han salido todas
    private static string DeLaBolsa(string id, string[] frases)
    {
        if (!_porDecir.TryGetValue(id, out var quedan) || quedan.Count == 0)
        {
            quedan = [.. frases];
            Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(quedan));
            _porDecir[id] = quedan;
        }
        string frase = quedan[^1];
        quedan.RemoveAt(quedan.Count - 1);
        return frase;
    }
}
