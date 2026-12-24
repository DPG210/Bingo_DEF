namespace Bingo_DEF;

/// <summary>Sale al abrir la app si quedó una partida a medias.</summary>
public sealed class InicioPage : ContentPage
{
    public InicioPage(PartidaGuardada guardada, Action<PartidaGuardada?> elegir)
    {
        BackgroundColor = Color.FromArgb("#081A22");

        Button Boton(string texto, string fondo, string letra, PartidaGuardada? partida)
        {
            var b = new Button
            {
                Text = texto, BackgroundColor = Color.FromArgb(fondo), TextColor = Color.FromArgb(letra),
                FontAttributes = FontAttributes.Bold, FontSize = 18, CornerRadius = 18, HeightRequest = 64
            };
            b.Clicked += (_, _) => elegir(partida);
            return b;
        }

        Label Texto(string texto, double tam, string color) => new()
        {
            Text = texto, FontSize = tam, TextColor = Color.FromArgb(color), HorizontalTextAlignment = TextAlignment.Center
        };

        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 420,
            Padding = 24,
            Spacing = 20,
            Children =
            {
                Texto("Hay una partida a medias", 28, "#FFD700"),
                Texto($"Partida {guardada.Ronda} · {guardada.Bolas.Count} bolas · {guardada.Fecha:HH:mm}", 18, "#A7D8E8"),
                Texto("Si continúas, nadie tiene que volver a escanear el QR.", 16, "#FFFFFF"),
                Boton("CONTINUAR PARTIDA", "#00D27B", "#06131A", guardada),
                Boton("EMPEZAR OTRA SALA", "#1E5B6E", "#FFFFFF", null)
            }
        };
    }
}
