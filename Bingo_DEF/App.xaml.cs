namespace Bingo_DEF;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    private MainPage? _partida;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Android puede recrear la ventana sin cerrar la app: la partida anterior deja de escuchar
        _partida?.Cerrar();
        _partida = null;

        var guardada = PartidaGuardada.Cargar();
        if (guardada is null)
            return new Window(CrearPartida(null));

        var ventana = new Window();
        ventana.Page = new InicioPage(guardada, elegida => ventana.Page = CrearPartida(elegida));
        return ventana;
    }

    private MainPage CrearPartida(PartidaGuardada? guardada)
    {
        string sala = guardada?.Sala ?? Guid.NewGuid().ToString("N").Substring(0, 6).ToUpper();
        return _partida = new MainPage(sala, guardada);
    }
}
