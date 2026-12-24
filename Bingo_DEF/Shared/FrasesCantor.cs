namespace Bingo_DEF;

/// <summary>Frases que acompañan a algunos números. Se pueden cambiar o añadir libremente.</summary>
public static class FrasesCantor
{
    private static readonly Dictionary<int, string> Frases = new()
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

    public static string Para(int numero) => Frases.GetValueOrDefault(numero, string.Empty);
}
