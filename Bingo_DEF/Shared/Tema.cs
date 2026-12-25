namespace Bingo_DEF;

/// <summary>
/// Aspecto de la partida. Se manda tal cual a los móviles y a la tele,
/// así que para añadir un tema basta con una línea más en <see cref="Todos"/>.
/// </summary>
/// <param name="Fondo">Tres colores del degradado, oscuros para que se lea el texto blanco.</param>
/// <param name="Cae">Dibujos que caen por la pantalla. "•" es un copo de nieve.</param>
/// <param name="Confeti">Colores del confeti; vacío para usar los de las bolas.</param>
/// <param name="Sube">Los dibujos suben en vez de caer (globos).</param>
public sealed record Tema(string Id, string Emoji, string Nombre, string[] Fondo, string[] Cae, string[] Confeti, bool Sube = false)
{
    public static readonly Tema[] Todos =
    [
        new("", "🎱", "Clásico", ["#06131A", "#0B3948", "#173F52"], [], []),
        new("navidad", "🎄", "Navidad", ["#2B0710", "#6B1420", "#0F4A2C"], ["•"], ["#E63946", "#2A9D4A", "#FFD700", "#FFFFFF"]),
        new("nochevieja", "🥂", "Nochevieja", ["#08080F", "#2A2210", "#5C4710"], ["✨", "🥂", "🍇"], ["#FFD700", "#F5E6A8", "#FFFFFF", "#C0C0C0"]),
        new("reyes", "👑", "Reyes Magos", ["#140D38", "#43227A", "#6E5518"], ["⭐", "👑", "🐪", "🎁"], ["#FFD700", "#8338EC", "#3A86FF", "#FFFFFF"]),
        new("sanvalentin", "💘", "San Valentín", ["#33051A", "#7D1540", "#A33A5C"], ["❤️", "💘", "🌹"], ["#FF4D6D", "#FF8FA3", "#FFFFFF", "#C9184A"]),
        new("carnaval", "🎭", "Carnaval", ["#3A0B52", "#0B5566", "#7A3B0B"], ["🎭", "🎉", "🎊"], ["#FF4FA3", "#FFD23F", "#2EC4B6", "#8338EC"]),
        new("verano", "🏖️", "Verano", ["#06364F", "#0A6C7C", "#A05A22"], ["☀️", "🍉", "🌴", "🍦"], ["#FFD23F", "#FF9F1C", "#2EC4B6", "#FFFFFF"]),
        new("otono", "🍂", "Otoño", ["#2A1408", "#6B3410", "#6B4E10"], ["🍂", "🍁", "🌰"], ["#D2691E", "#FF9F1C", "#8B4513", "#FFD23F"]),
        new("halloween", "🎃", "Halloween", ["#120818", "#3B1054", "#8A3B08"], ["🎃", "👻", "🦇", "🕷️"], ["#FF7B00", "#8338EC", "#5BBF4A", "#111111"]),
        new("cumple", "🎂", "Cumpleaños", ["#1B1450", "#7A1E63", "#A0461A"], ["🎈", "🎁", "🎂"], [], Sube: true),
        new("futbol", "⚽", "Fútbol", ["#06250F", "#0F5A2A", "#0A3A1C"], ["⚽", "🏆"], ["#FFFFFF", "#5BBF4A", "#FFD700"]),
    ];

    /// <summary>El que toca por la fecha.</summary>
    public static Tema DeHoy(DateTime hoy) => Todos.First(t => t.Id == (hoy.Month, hoy.Day) switch
    {
        (12, 31) or (1, 1) => "nochevieja",
        (12, _) => "navidad",
        (1, <= 6) => "reyes",
        (2, 14) => "sanvalentin",
        (7 or 8, _) => "verano",
        (10, >= 25) or (11, 1) => "halloween",
        _ => ""
    });

    public object Estilo => new { fondo = Fondo, cae = Cae, colores = Confeti, sube = Sube, emoji = Emoji };
}
