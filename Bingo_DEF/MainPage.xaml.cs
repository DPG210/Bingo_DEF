using Firebase.Database;
using Firebase.Database.Query;
using SkiaSharp;
using SkiaSharp.QrCode;
using Microsoft.Maui.Dispatching;
using Newtonsoft.Json.Linq;

namespace Bingo_DEF;

public partial class MainPage : ContentPage
{
    private readonly string _idSala;
    private List<int> _bombo = Enumerable.Range(1, 90).ToList();
    private List<int> _ultimasBolas = new List<int>();
    private int _contadorBolas = 0;
    private readonly Random _rnd = new Random();
    private readonly IDispatcherTimer _timer;
    private readonly Dictionary<int, Border> _celdasTablero = new Dictionary<int, Border>();
    private IDisposable? _escuchaAvisos;
    private TaskCompletionSource<bool>? _validacionTcs; // Variable para controlar la alerta personalizada
    private bool _isCompactLayout;
    private bool _lineaHabilitada = true;

    private const string TextoEsperando = "Esperando avisos...";
    private const string TextoSinConexion = "⚠️ Sin conexión: los móviles no reciben las bolas. Reintentando...";

    // Avisos pendientes de validar: se atienden de uno en uno, por orden de llegada
    private readonly Queue<(string Clave, string Nick, string Emoji, string Premio, JToken? Cartones)> _avisosPendientes = new();
    private readonly SemaphoreSlim _turnoDialogo = new(1, 1);
    private TaskCompletionSource<bool>? _victoriaTcs;
    private bool _procesandoAvisos;
    private bool _reanudarTrasAvisos;

    private readonly HashSet<string> _premiosDados = new(); // Quien canta dos veces el mismo premio puntúa una
    private readonly HashSet<string> _avisosVistos = new(); // Al reconectar, Firebase repite los antiguos

    // Estado de la partida que ven los móviles
    private int _ronda = 1;
    private readonly List<int> _bolasSalidas = new();
    private bool _partidaPorPublicar;
    private bool _publicandoPartida;

    private readonly Confeti _confeti = new();
    private readonly IDispatcherTimer _confetiTimer;

    private readonly Nieve _nieve = new();
    private readonly IDispatcherTimer _nieveTimer;

    // Sala de espera: un cartelito por jugador
    private IDisposable? _escuchaJugadores;
    private readonly Dictionary<string, Jugador> _jugadores = new();

    private sealed class Jugador
    {
        public required Label Etiqueta { get; init; }
        public string Nick = string.Empty;
        public string Emoji = string.Empty;
        public string? Ronda;
        public JToken? Cartones;
    }

    private readonly Marcador _marcador = new(Path.Combine(FileSystem.AppDataDirectory, "marcador.json"));
    private readonly HashSet<string> _bingoAnunciado = new(); // A quién ya se le anunció "le falta 1" en esta ronda

    private readonly FirebaseClient _fb = new FirebaseClient("https://bingov3-1ec3a-default-rtdb.europe-west1.firebasedatabase.app/");

    // Tele conectada con un código: muestra la partida en bingo/tv
    private string? _codigoTele;
    private byte[]? _qrPng;
    private object? _premioTele;
    private string? _ultimoEstadoTele;
    private bool _enviandoTele;
    private readonly IDispatcherTimer _teleTimer;
    private bool _cerrada;
    private bool _cantando;
    private bool _bolaPendiente;
    private int _siguiente; // Se elige antes para tener la voz preparada
#if ANDROID
    private PantallaTele? _pantallaTele;
    private readonly string _codigoPantalla = Random.Shared.Next(1000, 10000).ToString();
#endif

    public MainPage(string idRecibido, PartidaGuardada? guardada = null)
    {
        InitializeComponent();
        _idSala = idRecibido;
        if (guardada != null)
        {
            _ronda = guardada.Ronda;
            _bolasSalidas.AddRange(guardada.Bolas);
            _bombo.RemoveAll(guardada.Bolas.Contains);
            _contadorBolas = guardada.Bolas.Count;
            _lineaHabilitada = !guardada.LineaCerrada;
            _avisosVistos.UnionWith(guardada.AvisosVistos);
            _premiosDados.UnionWith(guardada.PremiosDados);
            _codigoTele = guardada.CodigoTele;
        }

        _teleTimer = Dispatcher.CreateTimer();
        _teleTimer.Interval = TimeSpan.FromMilliseconds(250);
        _teleTimer.Tick += (s, e) => _ = ActualizarTeleAsync();
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(4);
        _timer.Tick += (s, e) =>
        {
            if (_cantando) _bolaPendiente = true; // Espera a que acabe la voz
            else SacarBola();
        };

        ConfetiView.Drawable = _confeti;
        _confetiTimer = Dispatcher.CreateTimer();
        _confetiTimer.Interval = TimeSpan.FromMilliseconds(33);
        _confetiTimer.Tick += (s, e) =>
        {
            if (!_confeti.Avanzar(0.033f)) _confetiTimer.Stop();
            ConfetiView.Invalidate();
        };

        if (BtnVel1 != null) BtnVel1.BackgroundColor = Color.FromArgb("#C648FF");

        NieveView.Drawable = _nieve;
        _nieveTimer = Dispatcher.CreateTimer();
        _nieveTimer.Interval = TimeSpan.FromMilliseconds(50);
        _nieveTimer.Tick += (s, e) =>
        {
            _nieve.Avanzar(0.05f);
            NieveView.Invalidate();
        };

        TemaPicker.ItemsSource = Tema.Todos.Select(t => $"{t.Emoji} {t.Nombre}").ToList();
        TemaPicker.SelectedIndex = Array.IndexOf(Tema.Todos, TemaInicial());
        FrasesCantor.CargarPropias(Path.Combine(FileSystem.AppDataDirectory, "frases.json"));
        FrasesPicker.ItemsSource = FrasesCantor.Todos.Select(p => p.Nombre).ToList();
        FrasesPicker.SelectedIndex = Array.IndexOf(FrasesCantor.Todos, FrasesIniciales());

#if ANDROID
        // Con cada animación Android vuelve a dibujar las sombras, y eso cortaba la voz
        foreach (var elemento in this.GetVisualTreeDescendants().OfType<VisualElement>())
            elemento.Shadow = null!;
#endif

#if ANDROID
        VolumenVoz.Value = Voz.Barra;
#endif
        ActualizarBarraMusica();

        BuildBoard();
        RestaurarPantalla();
        _ = CargarVoces();
        IniciarEscuchaJugadores();
        if (_bolasSalidas.Count == 0) _ = AbrirSalaEsperaAsync();
        else _ = GenerarCodigoQR();
        if (_codigoTele != null) _ = EnlazarTeleAsync(_codigoTele);
        IniciarEscuchaAvisos();
        _ = PublicarPartidaAsync();

        bool esMovil = DeviceInfo.Current.Platform == DevicePlatform.Android || DeviceInfo.Current.Platform == DevicePlatform.iOS;
        BarraPestanas.IsVisible = esMovil;
        BtnElegirCartones.IsVisible = esMovil;
        AjusteSonido.IsVisible = BtnMusica.IsVisible = AjusteVolumen.IsVisible = DeviceInfo.Current.Platform == DevicePlatform.Android;
        if (esMovil) CargarCartones();
        else IniciarEscuchaReacciones();
        ActualizarNieve();

        SizeChanged += (_, _) => AplicarLayoutResponsive();
        Loaded += (_, _) =>
        {
            AplicarLayoutResponsive();
            try { DeviceDisplay.Current.KeepScreenOn = true; } catch { } // Si se apaga, se para el juego
#if ANDROID
            if (_pantallaTele is null && Platform.CurrentActivity is { } actividad)
            {
                Window.Stopped += (_, _) => Musica.Pausar(true);
                Window.Resumed += (_, _) => { Musica.Pausar(false); ActualizarBarraMusica(); };
                _pantallaTele = new PantallaTele(actividad, $"https://dpg210.github.io/bingo/tv/?codigo={_codigoPantalla}", OnSegundaPantalla);
            }
#endif
        };
    }

    private void AplicarLayoutResponsive()
    {
        if (Width <= 0)
            return;

        bool compact = Width < 950;
        double boardHeight = compact
            ? Math.Max(300, Math.Min(420, Width * 0.9))
            : 450;

        BingoBoardGrid.HeightRequest = boardHeight;

        AjustarMedidas(compact);

        if (_isCompactLayout == compact)
            return;

        _isCompactLayout = compact;

        MainContentGrid.ColumnDefinitions.Clear();
        MainContentGrid.RowDefinitions.Clear();

        if (compact)
        {
            MainContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            MainContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            MainContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetColumn(LeftPanel, 0);
            Grid.SetRow(LeftPanel, 0);
            Grid.SetColumn(RightPanel, 0);
            Grid.SetRow(RightPanel, 1);

            MainScroll.Orientation = ScrollOrientation.Vertical;
            SalaPanel.Orientation = StackOrientation.Vertical;
        }
        else
        {
            MainContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 320 });
            MainContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            MainContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });

            Grid.SetColumn(LeftPanel, 0);
            Grid.SetRow(LeftPanel, 0);
            Grid.SetColumn(RightPanel, 1);
            Grid.SetRow(RightPanel, 0);

            MainScroll.Orientation = ScrollOrientation.Vertical;
            SalaPanel.Orientation = StackOrientation.Horizontal;
        }
    }

    public void Cerrar()
    {
        _cerrada = true;
        _timer.Stop();
        _teleTimer.Stop();
        _nieveTimer.Stop();
        _confetiTimer.Stop();
        _escuchaAvisos?.Dispose();
        _escuchaJugadores?.Dispose();
        _escuchaReacciones?.Dispose();
#if ANDROID
        _pantallaTele?.Cerrar();
        Musica.Parar();
#endif
    }

#if ANDROID
    private async void OnSegundaPantalla(bool conectada)
    {
        if (!conectada)
        {
            if (_codigoTele != _codigoPantalla) return;
            _teleTimer.Stop();
            _codigoTele = null;
            BtnTele.Text = "📺 CONECTAR TELE";
            _ = PublicarPartidaAsync();
            return;
        }

        while (!_cerrada && !await EnlazarTeleAsync(_codigoPantalla))
            await Task.Delay(3000);
        BtnTele.Text = "📺 TELE CONECTADA";
        _ = PublicarPartidaAsync();
    }
#endif

    private void RestaurarPantalla()
    {
        BallCounterLabel.Text = $"Bolas: {_contadorBolas}/90";
        LineaStatusLabel.Text = "LÍNEA ya validada";
        LineaStatusLabel.IsVisible = !_lineaHabilitada;
        ActualizarRepetir();

        foreach (var bola in _bolasSalidas)
        {
            MarcarTablero(bola);
            ActualizarHistorial(bola);
        }

        if (_bolasSalidas.Count > 0)
        {
            CurrentNumberLabel.Text = _bolasSalidas[^1].ToString();
            BolaBorder.BackgroundColor = ColoresBola.Para(_bolasSalidas[^1]);
            NotificationLabel.Text = TextoEsperando;
        }
    }

    private void GuardarPartida() => new PartidaGuardada
    {
        Sala = _idSala,
        Ronda = _ronda,
        Bolas = _bolasSalidas.ToList(),
        LineaCerrada = !_lineaHabilitada,
        AvisosVistos = _avisosVistos.ToList(),
        PremiosDados = _premiosDados.ToList(),
        CodigoTele = _codigoTele
    }.Guardar();

    private async void OnConectarTeleClicked(object? sender, EventArgs e)
    {
#if ANDROID
        const string sinNavegador = "Smart View, Miracast o cable";
        string? modo = await DisplayActionSheetAsync("¿Cómo conectas la tele?", "Cancelar", null, "La tele tiene navegador (código)", sinNavegador);
        if (modo is null or "Cancelar") return;
        if (modo == sinNavegador)
        {
            await DisplayAlertAsync("Conectar tele",
                "Con cable: enchúfalo y espera unos segundos.\n\nSin cable: busca tu tele en la pantalla que se abre ahora, o usa Smart View / Enviar pantalla en los ajustes rápidos. Después vuelve al bingo.\n\nLa tele enseñará solo el tablero. Si ves tu móvil duplicado, esa conexión no sirve: usa el código.", "Vale");
            if (Platform.CurrentActivity is { } actividad) PantallaTele.AbrirAjustes(actividad);
            return;
        }

#endif
        string anterior = Preferences.Get("codigo_tele", string.Empty);
        string? codigo = await DisplayPromptAsync("Conectar tele",
            "Abre en el navegador de la tele:\n\ndpg210.github.io/bingo/tv\n\ny escribe aquí el código que salga.",
            "Conectar", "Cancelar", "1234", 4, Keyboard.Numeric, anterior);
        codigo = codigo?.Trim();
        if (string.IsNullOrEmpty(codigo))
            return;

        string? error = null;
        try
        {
            var viva = await _fb.Child("Salas").Child("TV" + codigo).Child("Viva").OnceSingleAsync<JObject>();
            if (viva is null) error = "No encuentro ninguna tele con ese código. ¿Está abierta la página?";
        }
        catch { error = "No hay conexión con la tele. Inténtalo otra vez."; }

        if (error is null && !await EnlazarTeleAsync(codigo))
            error = "No se pudo conectar. Inténtalo otra vez.";
        if (error != null)
        {
            await DisplayAlertAsync("Conectar tele", error, "Vale");
            return;
        }

        Preferences.Set("codigo_tele", codigo);
        _ = PublicarPartidaAsync();
    }

    private async Task<bool> EnlazarTeleAsync(string codigo)
    {
        try
        {
            if (_qrPng is null) await GenerarCodigoQR();
            await _fb.Child("Salas").Child("TV" + codigo).Child("Enlace").PutAsync(new
            {
                sala = _idSala,
                t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                enlace = EnlaceVisible,
                qr = "data:image/png;base64," + Convert.ToBase64String(_qrPng!)
            });

            _codigoTele = codigo;
            BtnTele.Text = $"📺 TELE {codigo} CONECTADA";
            _ultimoEstadoTele = null;
            _teleTimer.Start();
            return true;
        }
        catch { return false; }
    }

    private object EstadoTele() => new
    {
        tema = _tema.Id,
        estilo = _tema.Estilo,
        pantalla = VictoryOverlay.IsVisible ? "victoria" : MarcadorOverlay.IsVisible ? "marcador" : QRModal.IsVisible ? "qr" : "juego",
        bolas = _bolasSalidas.ToArray(),
        frase = FraseLabel.Text ?? "",
        titulo = TableroTitulo.Text,
        apunto = TableroTitulo.Text.StartsWith("😱"),
        aviso = _procesandoAvisos && !VictoryOverlay.IsVisible ? NotificationLabel.Text : "",
        jugadores = _jugadores.Values.Select(j => j.Etiqueta.Text).ToArray(),
        premio = VictoryOverlay.IsVisible ? _premioTele : null,
        marcador = MarcadorOverlay.IsVisible
            ? FilasMarcador.Select(p => new { nombre = $"{p.Emoji} {p.Nick}", p.Bingos, p.Lineas, p.Puntos }).ToArray()
            : null,
        cierre = MarcadorOverlay.IsVisible && _vistaMarcador != VistaMarcador.Noche
            ? new { titulo = MarcadorTitulo.Text, texto = MarcadorSubtitulo.Text, fiesta = _vistaMarcador == VistaMarcador.Cierre }
            : null
    };

    // Compara varias veces por segundo y solo envía si algo ha cambiado
    private async Task ActualizarTeleAsync()
    {
        if (_enviandoTele || _cerrada) return;

        var estado = EstadoTele();
        string texto = Newtonsoft.Json.JsonConvert.SerializeObject(estado);
        if (texto == _ultimoEstadoTele) return;

        _enviandoTele = true;
        try
        {
            await _fb.Child("Salas").Child(_idSala).Child("Tele").PutAsync(estado);
            _ultimoEstadoTele = texto;
        }
        catch { await Task.Delay(2000); }
        finally { _enviandoTele = false; }
    }

    // En pantallas estrechas los diálogos deben caber a lo ancho
    private void AjustarMedidas(bool compact)
    {
        QRCodeImage.WidthRequest = QRCodeImage.HeightRequest = compact ? Math.Min(215, Width - 110) : 430;
        SalaPanel.Padding = compact ? 16 : 30;
        SalaPanel.Spacing = compact ? 20 : 50;
        SalaTexto.WidthRequest = Math.Min(560, Width - 32);
        SalaTitulo.FontSize = compact ? 32 : 48;

        MarcadorCaja.WidthRequest = Math.Min(760, Width - 8);
        MarcadorTitulo.FontSize = compact ? 23 : 42;
        MarcadorScroll.MaximumHeightRequest = Math.Clamp(Height - 430, 160, 480);
        BtnVolverJuego.WidthRequest = compact ? 165 : 240;
        BtnBorrarMarcador.WidthRequest = compact ? 125 : 180;

        ValidationCaja.WidthRequest = Math.Min(450, Width - 24);
        BtnSi.WidthRequest = BtnNo.WidthRequest = compact ? 120 : 150;

        VictoryTitle.FontSize = compact ? 28 : 40;
        VictoryMessage.FontSize = compact ? 22 : 28;
        BtnNuevaPartida.WidthRequest = compact ? 145 : 200;

        BoardBorder.Padding = compact ? 10 : 22;
        BingoBoardGrid.ColumnSpacing = BingoBoardGrid.RowSpacing = compact ? 3 : 6;
        HistorialBorder.HeightRequest = compact ? 146 : 96;
        BallHistoryContainer.Spacing = compact ? 6 : 15;
        HistorialGrid.RowDefinitions = compact ? [new(GridLength.Auto), new(GridLength.Auto)] : [];
        Grid.SetColumnSpan(BallHistoryContainer, compact ? 3 : 1);
        Grid.SetRow(BtnMarcador, compact ? 1 : 0);
        Grid.SetRow(BtnQR, compact ? 1 : 0);

        AjustesGrid.RowDefinitions = [.. Enumerable.Range(0, compact ? 6 : 2).Select(_ => new RowDefinition(GridLength.Auto))];
        Grid.SetRow(AjusteVolumen, compact ? 5 : 1);
        Grid.SetColumnSpan(VoicePicker, compact ? 5 : 1);
        ColocarAjuste(AjusteFrases, compact, 1);
        ColocarAjuste(TemaPicker, compact, 2);
        ColocarAjuste(AjusteSonido, compact, 3);
        ColocarAjuste(BtnMusica, compact, 4);

        static void ColocarAjuste(View ajuste, bool compact, int orden)
        {
            Grid.SetRow(ajuste, compact ? orden : 0);
            Grid.SetColumn(ajuste, compact ? 0 : orden);
            Grid.SetColumnSpan(ajuste, compact ? 5 : 1);
        }
    }

    private bool _cartonesCargados;

    private void CargarCartones()
    {
        _cartonesCargados = true;
        CartonesWeb.Source = new UrlWebViewSource { Url = UrlSala };
    }

    private void MostrarPestana(bool cartones)
    {
        if (cartones && !_cartonesCargados)
            CargarCartones();

        CartonesWeb.IsVisible = cartones;
        MainScroll.IsVisible = !cartones;
        BtnMando.BackgroundColor = Color.FromArgb(cartones ? "#1E5B6E" : "#C648FF");
        BtnCartones.BackgroundColor = Color.FromArgb(cartones ? "#C648FF" : "#1E5B6E");
        ActualizarNieve();
    }

    // En el móvil solo nieva hasta la primera bola: durante el juego gasta mucho y molesta a la voz
    private void ActualizarNieve()
    {
        bool nieva = _tema.Cae.Length > 0 && !CartonesWeb.IsVisible && !(BarraPestanas.IsVisible && _contadorBolas > 0);
        NieveView.IsVisible = nieva;
        if (nieva) _nieveTimer.Start();
        else _nieveTimer.Stop();
    }

    private void OnMandoClicked(object? sender, EventArgs e) => MostrarPestana(false);
    private void OnCartonesClicked(object? sender, EventArgs e) => MostrarPestana(true);

    private void OnElegirCartonesClicked(object? sender, EventArgs e)
    {
        QRModal.IsVisible = false;
        MostrarPestana(true);
    }

    // Si no había red, se vuelve a intentar al pulsar la pestaña
    private void OnCartonesNavigated(object? sender, WebNavigatedEventArgs e) =>
        _cartonesCargados = e.Result == WebNavigationResult.Success;

    // El botón atrás de Android cerraría la app y se perdería la partida
    protected override bool OnBackButtonPressed()
    {
        if (FrasesOverlay.IsVisible) FrasesOverlay.IsVisible = false;
        else if (MarcadorOverlay.IsVisible) MarcadorOverlay.IsVisible = false;
        else if (QRModal.IsVisible) QRModal.IsVisible = false;
        else MostrarPestana(false);
        return true;
    }

    private void OnSonidoMovilChanged(object? sender, CheckedChangedEventArgs e)
    {
#if ANDROID
        Voz.SonidoPorMovil = e.Value;
#endif
    }

    private Tema _tema = Tema.Todos[0];

    // Lo elegido vale para esa noche; otro día manda la fecha
    private static Tema TemaInicial()
    {
        string hoy = DateTime.Today.ToString("yyyyMMdd");
        if (Preferences.Get("tema_dia", "") == hoy && Tema.Todos.FirstOrDefault(t => t.Id == Preferences.Get("tema", "")) is { } elegido)
            return elegido;
        return Tema.DeHoy(DateTime.Today);
    }

    private void OnTemaChanged(object? sender, EventArgs e)
    {
        if (TemaPicker.SelectedIndex < 0) return;
        _tema = Tema.Todos[TemaPicker.SelectedIndex];
        Preferences.Set("tema", _tema.Id);
        Preferences.Set("tema_dia", DateTime.Today.ToString("yyyyMMdd"));

        Fondo1.Color = Color.FromArgb(_tema.Fondo[0]);
        Fondo2.Color = Color.FromArgb(_tema.Fondo[1]);
        Fondo3.Color = Color.FromArgb(_tema.Fondo[2]);
        BolaEnganche.IsVisible = _tema.Id == "navidad";
        _nieve.Cambiar(_tema);
        ActualizarTension();
        ActualizarNieve();
#if ANDROID
        if (Musica.Activa) { Musica.Poner(_tema); ActualizarBarraMusica(); } // Sin canción se queda en silencio, y sigue al volver a un tema que tenga
#endif

        _ = PublicarPartidaAsync();
    }

    private FrasesCantor.Paquete _frases = FrasesCantor.Todos[1];

    // Como el tema: vale para esa noche. Así las picantes no aparecen solas otro día con niños delante
    private static FrasesCantor.Paquete FrasesIniciales()
    {
        bool deHoy = Preferences.Get("frases_dia", "") == DateTime.Today.ToString("yyyyMMdd");
        string id = deHoy ? Preferences.Get("frases", "clasicas") : "clasicas";
        return FrasesCantor.Todos.FirstOrDefault(p => p.Id == id) ?? FrasesCantor.Todos[1];
    }

    private void OnFrasesChanged(object? sender, EventArgs e)
    {
        if (FrasesPicker.SelectedIndex < 0) return;
        _frases = FrasesCantor.Todos[FrasesPicker.SelectedIndex];
        Preferences.Set("frases", _frases.Id);
        Preferences.Set("frases_dia", DateTime.Today.ToString("yyyyMMdd"));
        PrepararSiguiente();
    }

    private bool _volumenListo; // Al crear la pantalla, los mandos avisan sin que nadie los toque

    private void OnVolumenVozChanged(object? sender, ValueChangedEventArgs e)
    {
#if ANDROID
        if (_volumenListo) Voz.Barra = e.NewValue;
#endif
    }

    private void OnVolumenMusicaChanged(object? sender, ValueChangedEventArgs e)
    {
#if ANDROID
        if (!_volumenListo) return;
        // El oído no nota igual todo el recorrido: con el cuadrado, a la mitad suena a la mitad
        if (Musica.Sonando) Musica.Volumen = (float)(e.NewValue * e.NewValue);
        else VolumenMovil.Poner(e.NewValue);
#endif
    }

    private void OnVolumenMusicaSoltado(object? sender, EventArgs e) => ActualizarBarraMusica();

    // Mueve la canción del bingo si está puesta y, si no, la de otra app
    private void ActualizarBarraMusica()
    {
#if ANDROID
        _volumenListo = false;
        VolumenMusicaTexto.Text = Musica.Sonando ? "🎵 Música" : "🎵 Otra app";
        VolumenMusica.Value = Musica.Sonando ? Math.Sqrt(Musica.Volumen) : VolumenMovil.Barra;
        _volumenListo = true;
#endif
    }

    // Una muestra, para no esperar a la bola siguiente
    private async void OnVolumenVozSoltado(object? sender, EventArgs e)
    {
        if (!_cantando && !_procesandoAvisos) await HablarAsync("Así se me oye", OpcionesVoz());
    }

    private int UltimaBola => _bolasSalidas.Count > 0 ? _bolasSalidas[^1] : 0;

    private void OnNuestrasFrasesClicked(object? sender, EventArgs e)
    {
        PintarFrases();
        FrasesOverlay.IsVisible = true;
    }

    private void OnCerrarFrasesClicked(object? sender, EventArgs e)
    {
        FraseTexto.Unfocus();
        FraseNumero.Unfocus();
        FrasesOverlay.IsVisible = false;
        PrepararSiguiente();
    }

    private async void OnAnadirFraseClicked(object? sender, EventArgs e)
    {
        string texto = FraseTexto.Text?.Trim() ?? "", numero = FraseNumero.Text?.Trim() ?? "";
        int n = 0;
        string? error = texto.Length == 0 ? "Escribe la frase."
            : numero.Length > 0 && (!int.TryParse(numero, out n) || n is < 1 or > 90) ? "El número tiene que ser del 1 al 90, o quedar vacío."
            : null;
        if (error != null)
        {
            await DisplayAlertAsync("Nuestras frases", error, "Vale");
            return;
        }

        FrasesCantor.AñadirPropia(new(numero.Length > 0 ? n : null, texto), UltimaBola);
        FraseTexto.Text = FraseNumero.Text = "";
        PintarFrases();
    }

    private void PintarFrases()
    {
        FrasesPanel.Children.Clear();
        if (FrasesCantor.Propias.Count == 0)
            FrasesPanel.Children.Add(new Label
            {
                Text = "Todavía no hay ninguna. Empieza por la edad de alguien de la mesa.",
                TextColor = Colors.White, FontSize = 18, HorizontalTextAlignment = TextAlignment.Center, Margin = 24
            });

        foreach (var frase in FrasesCantor.Propias.OrderBy(f => f.Numero ?? 100))
        {
            var quitar = new Button { Text = "QUITAR", BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#FF9C9C"), HeightRequest = 48, Padding = new Thickness(8, 0) };
            quitar.Clicked += (_, _) =>
            {
                FrasesCantor.QuitarPropia(frase, UltimaBola);
                // Vuelve arriba: sirve para corregirla o si se ha quitado sin querer
                FraseNumero.Text = frase.Numero?.ToString() ?? "";
                FraseTexto.Text = frase.Texto;
                PintarFrases();
            };

            var fila = new Grid { ColumnDefinitions = { new(44), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(12, 4), BackgroundColor = Color.FromArgb("#17303D") };
            fila.Add(new Label { Text = frase.Numero?.ToString() ?? "—", TextColor = Color.FromArgb("#FFD700"), FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
            fila.Add(new Label { Text = frase.Texto, TextColor = Colors.White, FontSize = 17, VerticalOptions = LayoutOptions.Center }, 1);
            fila.Add(quitar, 2);
            FrasesPanel.Children.Add(fila);
        }
    }

    private async void OnMusicaClicked(object? sender, EventArgs e)
    {
#if ANDROID
        string elegir = $"Elegir canción para {_tema.Nombre}";
        const string poner = "Poner música", parar = "Parar música", otraApp = "Usar Spotify u otra app";
        var opciones = new List<string>();
        if (Musica.Sonando) opciones.Add(parar);
        else if (Musica.Cancion(_tema) != null) opciones.Add(poner);
        opciones.Add(elegir);
        opciones.Add(otraApp);

        string? opcion = await DisplayActionSheetAsync($"Música: {_tema.Emoji} {_tema.Nombre}", "Cerrar", null, [.. opciones]);
        switch (opcion)
        {
            case parar: Musica.Parar(); ActualizarBarraMusica(); break;
            case otraApp:
                Musica.Parar();
                ActualizarBarraMusica();
                await DisplayAlertAsync("Música de otra app", "Pon la música en Spotify, YouTube Music u otra app y vuelve al bingo. Bajará sola cuando hable el cantor.", "Vale");
                break;
        }
        if (opcion != poner && opcion != elegir) return;

        try
        {
            if (opcion == elegir)
            {
                var audio = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.Android] = ["audio/*"] });
                var archivo = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Elige una canción", FileTypes = audio });
                if (archivo is null) return;
                await Musica.GuardarAsync(_tema, archivo);
            }
            bool suena = Musica.Poner(_tema);
            ActualizarBarraMusica();
            if (suena) return;
        }
        catch { }
        await DisplayAlertAsync("Música", "No se puede reproducir esa canción. Prueba con otra, mejor en MP3.", "Vale");
#else
        await Task.CompletedTask;
#endif
    }

    private void IniciarEscuchaJugadores()
    {
        _escuchaJugadores?.Dispose();

        _escuchaJugadores = _fb.Child("Salas").Child(_idSala).Child("Jugadores")
            .AsObservable<JObject>()
            .Subscribe(notif =>
            {
                if (notif?.Object == null) return;
                var clave = notif.Key;
                var nick = notif.Object["nick"]?.ToString() ?? "Alguien";
                var emoji = notif.Object["emoji"]?.ToString() ?? "🙂";
                var ronda = notif.Object["ronda"]?.ToString();
                var cartones = LeerJson(notif.Object["cartones"]?.ToString());
                MainThread.BeginInvokeOnMainThread(() => MostrarJugador(clave, nick, emoji, ronda, cartones));
            }, _ => MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Task.Delay(3000);
                if (!_cerrada) IniciarEscuchaJugadores();
            }));
    }

    private IDisposable? _escuchaReacciones;
    private int _reaccionActual;

    private void IniciarEscuchaReacciones()
    {
        _escuchaReacciones?.Dispose();
        var inicio = Environment.TickCount64;

        _escuchaReacciones = _fb.Child("Salas").Child(_idSala).Child("Reacciones")
            .AsObservable<JObject>()
            .Subscribe(notif =>
            {
                // Al conectar, Firebase repite las antiguas
                if (notif?.Object?["r"] is not { } reaccion || Environment.TickCount64 - inicio < 3000) return;
                string texto = $"{reaccion}\n{notif.Object["emoji"]} {notif.Object["nick"]}";
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    int esta = ++_reaccionActual;
                    ReaccionLabel.Text = texto;
                    ReaccionLabel.IsVisible = true;
                    await Task.Delay(3500);
                    if (esta == _reaccionActual) ReaccionLabel.IsVisible = false;
                });
            }, _ => MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Task.Delay(10000);
                if (!_cerrada) IniciarEscuchaReacciones();
            }));
    }

    private static JToken? LeerJson(string? texto)
    {
        try { return string.IsNullOrEmpty(texto) ? null : JToken.Parse(texto); }
        catch { return null; }
    }

    private void MostrarJugador(string clave, string nick, string emoji, string? ronda, JToken? cartones)
    {
        if (nick.Length > 14) nick = nick[..14] + "…";
        string texto = $"{emoji} {nick}";

        if (_jugadores.TryGetValue(clave, out var existente))
        {
            existente.Etiqueta.Text = texto;
            existente.Nick = nick;
            existente.Emoji = emoji;
            existente.Ronda = ronda;
            existente.Cartones = cartones;
            ActualizarTension();
            return;
        }

        var etiqueta = new Label { Text = texto, TextColor = Colors.White, FontSize = 24, FontAttributes = FontAttributes.Bold };
        var cartel = new Border
        {
            BackgroundColor = Color.FromArgb("#1E5B6E"),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            Padding = new Thickness(18, 8),
            Margin = 6,
            Scale = 0.3,
            Content = etiqueta
        };
        _jugadores[clave] = new Jugador { Etiqueta = etiqueta, Nick = nick, Emoji = emoji, Ronda = ronda, Cartones = cartones };
        ActualizarTension();
        FlexLayout.SetShrink(cartel, 0); // Que no recorte los nombres
        JugadoresPanel.Children.Add(cartel);
        JugadoresLabel.Text = $"Jugadores: {_jugadores.Count}";
        _ = cartel.ScaleToAsync(1, 450, Easing.SpringOut);
    }

    // Jugadores a los que les falta un número (o ninguno, pero aún no han cantado)
    private List<KeyValuePair<string, Jugador>> JugadoresApunto(string premio) => _jugadores
        .Where(j => j.Value.Ronda == _ronda.ToString())
        .Where(j =>
        {
            var r = ComprobadorPremio.Comprobar(premio, j.Value.Cartones, _bolasSalidas);
            return r.Correcto != null && r.Faltan.Length <= 1;
        })
        .ToList();

    /// <returns>Quienes acaban de quedarse a un número del bingo.</returns>
    private List<string> ActualizarTension()
    {
        var bingo = JugadoresApunto("BINGO");
        var linea = bingo.Count == 0 && _lineaHabilitada ? JugadoresApunto("LÍNEA") : new();
        var apunto = bingo.Count > 0 ? bingo : linea;

        string titulo = apunto.Count == 0
            ? (_tema.Id == "" ? "TABLERO GENERAL" : $"{_tema.Emoji} TABLERO GENERAL {_tema.Emoji}")
            : $"😱 A 1 {(bingo.Count > 0 ? "DEL BINGO" : "DE LA LÍNEA")}: {string.Join(", ", apunto.Select(j => $"{j.Value.Emoji} {j.Value.Nick}"))}";

        if (TableroTitulo.Text != titulo)
        {
            TableroTitulo.Text = titulo;
            TableroTitulo.TextColor = Color.FromArgb(apunto.Count > 0 ? "#FFD700" : "#F3F7FA");
            if (apunto.Count > 0)
            {
                TableroTitulo.Scale = 0.8;
                _ = TableroTitulo.ScaleToAsync(1, 400, Easing.SpringOut);
            }
        }

        return bingo.Where(j => !_bingoAnunciado.Contains(j.Key)).Select(j => j.Key).ToList();
    }

    private async Task AnunciarTensionAsync(List<string> claves)
    {
        foreach (var clave in claves) _bingoAnunciado.Add(clave);
        var nicks = claves.Select(c => _jugadores[c].Nick).ToList();
        await Fanfarria.Redoble();

        if (!_procesandoAvisos)
            await HablarAsync(nicks.Count == 1
                ? $"¡Atención! A {nicks[0]} le falta uno para el bingo"
                : $"¡Atención! A {string.Join(" y a ", nicks)} les falta uno para el bingo");
    }

    private enum VistaMarcador { Noche, Cierre, Historial }
    private VistaMarcador _vistaMarcador;

    private IReadOnlyList<Puntuacion> FilasMarcador =>
        _vistaMarcador == VistaMarcador.Historial ? _marcador.Total : _marcador.Clasificacion;

    private void OnMarcadorClicked(object? sender, EventArgs e) => AbrirMarcador(VistaMarcador.Noche);

    private void OnHistorialClicked(object? sender, EventArgs e) =>
        AbrirMarcador(_vistaMarcador == VistaMarcador.Historial ? VistaMarcador.Noche : VistaMarcador.Historial);

    private void AbrirMarcador(VistaMarcador vista)
    {
        var noche = _marcador.Clasificacion;
        if (vista == VistaMarcador.Cierre && noche.Count == 0) vista = VistaMarcador.Noche;
        _vistaMarcador = vista;

        BtnHistorial.Text = vista == VistaMarcador.Historial ? "🏆 ESTA NOCHE" : "📅 HISTORIAL";
        BtnDeshacer.IsVisible = vista == VistaMarcador.Noche && _premiosPorDeshacer.Count > 0;
        BtnCierre.IsVisible = vista == VistaMarcador.Noche && noche.Count > 0;
        BtnBorrarMarcador.IsVisible = vista != VistaMarcador.Historial;

        switch (vista)
        {
            case VistaMarcador.Cierre:
                MarcadorTitulo.Text = "👑 " + TextoGanadores(noche, " GANA LA NOCHE");
                MarcadorSubtitulo.Text = (_marcador.Partidas > 0 ? Contar(_marcador.Partidas, "partida") + " · " : "")
                    + Contar(noche.Sum(p => p.Bingos + p.Lineas), "premio");
                break;
            case VistaMarcador.Historial:
                var noches = _marcador.Noches;
                MarcadorTitulo.Text = "📅 HISTORIAL";
                MarcadorSubtitulo.Text = noches.Count == 0 ? "Aquí quedarán los premios de cada noche"
                    : $"{Contar(noches.Count, "noche")} · Desde el {Fecha(noches[^1].Noche)}";
                break;
            default:
                MarcadorTitulo.Text = "🏆 MARCADOR DE LA NOCHE";
                MarcadorSubtitulo.Text = "Bingo: 3 puntos · Línea: 1 punto";
                break;
        }

        PintarMarcador();
        MarcadorOverlay.IsVisible = true;
    }

    private static string Contar(int n, string cosa) => $"{n} {cosa}{(n == 1 ? "" : "s")}";

    private static string Fecha(DateTime dia) => dia.ToString("d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));

    private static string TextoGanadores(IReadOnlyCollection<Puntuacion> lista, string gana)
    {
        var primeros = Marcador.Ganadores(lista);
        return primeros.Count switch
        {
            1 => $"{primeros[0].Emoji} {primeros[0].Nick}{gana}",
            <= 3 => $"EMPATE: {string.Join(", ", primeros.Select(p => $"{p.Emoji} {p.Nick}"))}",
            _ => $"EMPATE ENTRE {primeros.Count}"
        };
    }

    private readonly Stack<(string Nick, string Emoji, string Premio, int Ronda, bool PrimerBingo)> _premiosPorDeshacer = new();

    private async void OnDeshacerPremioClicked(object? sender, EventArgs e)
    {
        if (!_turnoDialogo.Wait(0)) return; // Ya hay otro diálogo abierto

        try
        {
            if (!_premiosPorDeshacer.TryPeek(out var p)) return;
            bool reabrir = p.Premio == "LÍNEA" && p.Ronda == _ronda
                && _premiosDados.Count(x => x.EndsWith("|LÍNEA")) == 1;
            if (!await MostrarValidacionPersonalizada($"¿Quitar {(p.Premio == "BINGO" ? "el BINGO" : "la LÍNEA")} a {p.Emoji} {p.Nick}?"
                + (reabrir ? "\nLa línea se podrá volver a cantar." : "")))
                return;

            _premiosPorDeshacer.Pop();
            _compartido = null;
            _marcador.Restar(p.Nick, p.Premio == "BINGO", p.PrimerBingo);
            if (p.Ronda == _ronda) _premiosDados.Remove($"{p.Emoji} {p.Nick}|{p.Premio}");
            if (reabrir)
            {
                _lineaHabilitada = true;
                LineaStatusLabel.IsVisible = false;
                ActualizarTension();
            }
            _ = PublicarPartidaAsync();
            AbrirMarcador(VistaMarcador.Noche);
        }
        finally { _turnoDialogo.Release(); }
    }

    private async void OnCierreClicked(object? sender, EventArgs e)
    {
        if (_procesandoAvisos) return; // Hay un premio por validar, y podría cambiar al ganador

        OnPauseClicked(this, e);
        AbrirMarcador(VistaMarcador.Cierre);
        var nicks = Marcador.Ganadores(_marcador.Clasificacion).Select(p => p.Nick).ToList();
        await Fanfarria.Sonar(true, _tema.Id == "navidad");
        await HablarAsync(nicks.Count switch
        {
            1 => $"¡{nicks[0]} gana la noche!",
            <= 3 => $"¡Empate! Ganan la noche {string.Join(" y ", nicks)}",
            _ => $"¡Empate entre {nicks.Count}!"
        });
    }

    private void OnCerrarMarcadorClicked(object? sender, EventArgs e) => MarcadorOverlay.IsVisible = false;

    private async void OnBorrarMarcadorClicked(object? sender, EventArgs e)
    {
        if (!_turnoDialogo.Wait(0)) return; // Ya hay otro diálogo abierto

        try
        {
            if (await MostrarValidacionPersonalizada("¿Borrar todos los premios de esta noche? Tampoco quedarán en el historial."))
            {
                _marcador.Borrar();
                _premiosPorDeshacer.Clear();
                AbrirMarcador(VistaMarcador.Noche);
            }
        }
        finally { _turnoDialogo.Release(); }
    }

    private void PintarMarcador()
    {
        MarcadorPanel.Children.Clear();
        var lista = FilasMarcador;
        bool historial = _vistaMarcador == VistaMarcador.Historial;

        if (lista.Count == 0)
            MarcadorPanel.Children.Add(new Label
            {
                Text = "Todavía no ha ganado nadie. ¡A por la primera línea!",
                TextColor = Colors.White, FontSize = 22, HorizontalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center, Margin = 30
            });

        foreach (var p in lista)
        {
            int puesto = 1 + lista.Count(x => x.Puntos > p.Puntos); // Los empates comparten medalla
            string medalla = puesto switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => $"{puesto}." };

            var fila = new Grid { ColumnDefinitions = { new(_isCompactLayout ? 34 : 60), new(GridLength.Star), new(GridLength.Auto), new(_isCompactLayout ? 50 : 130) }, ColumnSpacing = _isCompactLayout ? 6 : 14 };
            void Poner(string texto, int columna, Color color, LayoutOptions lado) => fila.Add(new Label
            {
                Text = texto, TextColor = color, FontSize = _isCompactLayout ? 17 : puesto == 1 ? 30 : 24, FontAttributes = FontAttributes.Bold,
                HorizontalOptions = lado, VerticalOptions = LayoutOptions.Center
            }, columna);

            Poner(medalla, 0, Colors.White, LayoutOptions.Center);
            Poner($"{p.Emoji} {p.Nick}", 1, Colors.White, LayoutOptions.Start);
            Poner((historial ? $"🏆 {p.NochesGanadas}  " : "") + $"👑 {p.Bingos}   ⭐ {p.Lineas}", 2, Color.FromArgb("#A7D8E8"), LayoutOptions.End);
            Poner($"{p.Puntos} pt", 3, Color.FromArgb("#FFD700"), LayoutOptions.End);

            MarcadorPanel.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb(puesto == 1 ? "#5A4A10" : "#17303D"),
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(18, 10),
                Content = fila
            });
        }

        if (!historial) return;
        foreach (var noche in _marcador.Noches)
            MarcadorPanel.Children.Add(new Label
            {
                Text = $"{Fecha(noche.Noche)}: {TextoGanadores(noche.Lista, "")} ({noche.Lista.Max(p => p.Puntos)} pt)",
                TextColor = Color.FromArgb("#A7D8E8"), FontSize = 16, Margin = new Thickness(18, 4)
            });
    }

    private async Task AbrirSalaEsperaAsync()
    {
        BtnJugar.Text = _bolasSalidas.Count == 0 ? "¡A JUGAR!" : "VOLVER";
        EnlaceLabel.Text = EnlaceVisible;
        QRModal.IsVisible = true;
        await GenerarCodigoQR();
    }

    private void IniciarEscuchaAvisos()
    {
        _escuchaAvisos?.Dispose();

        _escuchaAvisos = _fb.Child("Salas").Child(_idSala).Child("Avisos")
           .AsObservable<JObject>()
           .Subscribe(notif => {
               if (notif?.Object != null)
               {
                   var clave = notif.Key;
                   var ronda = notif.Object["ronda"]?.ToString();
                   var cartones = notif.Object["cartones"];
                   var nick = notif.Object["jugador"]?.ToString() ?? "Alguien";
                   var emoji = notif.Object["emoji"]?.ToString() ?? "🙂";
                   var premioRaw = notif.Object["tipo"]?.ToString() ?? "Premio";
                   var premio = premioRaw.ToUpper().Trim();

                   MainThread.BeginInvokeOnMainThread(() => {
                       if (!_avisosVistos.Add(clave)) return;
                       if (ronda != null && ronda != _ronda.ToString()) return; // Aviso de una partida anterior
                       _avisosPendientes.Enqueue((clave, nick, emoji, premio, cartones));
                       _ = ProcesarAvisosAsync();
                   });
               }
           }, _ => MainThread.BeginInvokeOnMainThread(async () => {
               await Task.Delay(3000);
               if (!_cerrada) IniciarEscuchaAvisos();
           }));
    }

    private async Task ProcesarAvisosAsync()
    {
        if (_procesandoAvisos)
            return;

        _procesandoAvisos = true;
        _reanudarTrasAvisos = _timer.IsRunning;
        _timer.Stop();

        await _turnoDialogo.WaitAsync();
        try
        {
            while (_avisosPendientes.TryDequeue(out var aviso))
            {
                var (clave, nick, emoji, premio, cartones) = aviso;
                string premiado = $"{emoji} {nick}|{premio}";
                if (_premiosDados.Contains(premiado))
                {
                    // Su móvil dejó de esperar y ha vuelto a cantar: se le confirma sin puntuar otra vez
                    _ = ResponderJugadorAsync(clave, true, ComprobadorPremio.Comprobar(premio, cartones, _bolasSalidas));
                    continue;
                }

                NotificationLabel.Text = $"📢 {nick.ToUpper()} CANTA {premio} 📢";
                await HablarAsync($"Atención, {nick} ha cantado {premio}");

                var resultado = ComprobadorPremio.Comprobar(premio, cartones, _bolasSalidas);
                string textoAlerta = (premio == "BINGO")
                    ? $"🔥 ¡{nick} dice tener BINGO!\n{resultado.Texto}\n¿Lo das por bueno?"
                    : $"⭐ {nick} dice tener LÍNEA.\n{resultado.Texto}\n¿La das por buena?";

                bool aceptado = await MostrarValidacionPersonalizada(textoAlerta);
                _ = ResponderJugadorAsync(clave, aceptado, resultado);

                if (aceptado)
                {
                    bool primerBingo = premio == "BINGO" && !_premiosDados.Any(p => p.EndsWith("|BINGO"));
                    _premiosDados.Add(premiado);
                    _marcador.Sumar(nick, emoji, premio == "BINGO", primerBingo);
                    _premiosPorDeshacer.Push((nick, emoji, premio, _ronda, primerBingo));

                    var tambien = await PreguntarCompartidoAsync(nick, emoji, premio, cartones);
                    foreach (var (_, j) in tambien)
                    {
                        // Si además ha cantado, su aviso se confirma solo al llegarle el turno
                        _premiosDados.Add($"{j.Emoji} {j.Nick}|{premio}");
                        _marcador.Sumar(j.Nick, j.Emoji, premio == "BINGO", primerBingo: false);
                        _premiosPorDeshacer.Push((j.Nick, j.Emoji, premio, _ronda, false));
                    }
                    if (tambien.Count > 0)
                        _compartido = new { tipo = premio, bolas = _contadorBolas, ids = tambien.Select(j => j.Key).ToArray() };

                    if (premio == "LÍNEA")
                        DeshabilitarLinea();
                    else if (tambien.Count > 0)
                        _ = PublicarPartidaAsync();

                    await MostrarAnimacionVictoria([nick, .. tambien.Select(j => j.Value.Nick)], premio, resultado);
                }
            }
        }
        finally
        {
            _turnoDialogo.Release();
            _procesandoAvisos = false;
            NotificationLabel.Text = TextoEsperando;
            GuardarPartida();

            // Solo sigue sacando bolas si no estaba en pausa
            if (_reanudarTrasAvisos)
                _timer.Start();
        }
    }

    private object? _compartido; // Para avisar a quien comparte premio sin haber cantado

    /// <returns>Quienes completaron el mismo premio con la misma bola, si el anfitrión lo da por compartido.</returns>
    private async Task<List<KeyValuePair<string, Jugador>>> PreguntarCompartidoAsync(string nick, string emoji, string premio, JToken? cartones)
    {
        if (ComprobadorPremio.BolaDelPremio(premio, cartones, _bolasSalidas) is not { } bola) return [];

        var tambien = _jugadores
            .Where(j => j.Value.Ronda == _ronda.ToString()
                && (j.Value.Nick, j.Value.Emoji) != (nick, emoji)
                && !_premiosDados.Contains($"{j.Value.Emoji} {j.Value.Nick}|{premio}")
                && ComprobadorPremio.BolaDelPremio(premio, j.Value.Cartones, _bolasSalidas) == bola)
            .DistinctBy(j => (j.Value.Nick, j.Value.Emoji))
            .ToList();
        if (tambien.Count == 0) return [];

        string quienes = Unir(tambien.Select(j => $"{j.Value.Emoji} {j.Value.Nick}"));
        string que = premio == "BINGO" ? "BINGO" : "LÍNEA";
        return await MostrarValidacionPersonalizada($"🤝 Con el {bola} también {(tambien.Count == 1 ? "tiene" : "tienen")} {que}: {quienes}.\n¿Premio compartido?")
            ? tambien : [];
    }

    private static string Unir(IEnumerable<string> nombres)
    {
        var lista = nombres.ToList();
        return lista.Count < 2 ? string.Concat(lista) : $"{string.Join(", ", lista.SkipLast(1))} y {lista[^1]}";
    }

    // El móvil que ha cantado espera esta respuesta
    private async Task ResponderJugadorAsync(string clave, bool aceptado, ResultadoPremio resultado)
    {
        string detalle = aceptado || resultado.Correcto != false ? string.Empty
            : resultado.Faltan.Length <= 5 ? $"Te falta: {string.Join(", ", resultado.Faltan)}"
            : $"Te faltan {resultado.Faltan.Length} números";

        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                await _fb.Child("Salas").Child(_idSala).Child("Respuestas").Child(clave)
                    .PutAsync(new { valido = aceptado, detalle });
                return;
            }
            catch
            {
                await Task.Delay(2000);
            }
        }
    }

    private static async Task HablarAsync(string texto, SpeechOptions? opciones = null)
    {
        try
        {
#if ANDROID
            if (await Voz.HablarAsync(texto)) return;
            Musica.Hablando(true); // La voz de reserva no pasa por Voz.ReproducirAsync
            try { await HablarReservaAsync(texto, opciones); }
            finally { Musica.Hablando(false); }
#else
            await HablarReservaAsync(texto, opciones);
#endif
        }
        catch { } // Sin voz se puede seguir jugando
    }

    // Si la voz se cuelga, los premios se tienen que poder validar igual
    private static async Task HablarReservaAsync(string texto, SpeechOptions? opciones)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
#if ANDROID
        opciones ??= new SpeechOptions();
        opciones.Volume = Voz.Volumen;
#endif
        await TextToSpeech.Default.SpeakAsync(texto, opciones, limite.Token).WaitAsync(limite.Token);
    }

    private void DeshabilitarLinea()
    {
        if (!_lineaHabilitada)
            return;

        _lineaHabilitada = false;
        LineaStatusLabel.Text = "LÍNEA ya validada";
        LineaStatusLabel.IsVisible = true;

        var btnLinea = this.FindByName<Button>("BtnLinea");
        if (btnLinea != null)
        {
            btnLinea.IsEnabled = false;
            btnLinea.Opacity = 0.45;
        }

        ActualizarTension();
        _ = PublicarPartidaAsync();
    }

    private async Task MostrarAnimacionVictoria(List<string> nicks, string premio, ResultadoPremio resultado)
    {
        string premioLimpio = premio.ToUpper().Trim();
        bool compartido = nicks.Count > 1;
        VictoryTitle.Text = compartido ? "¡PREMIO COMPARTIDO!" : "¡TENEMOS GANADOR!";
        VictoryMessage.Text = $"¡{Unir(nicks.Select(n => n.ToUpper()))} {(compartido ? "comparten" : "ha ganado")} {(premioLimpio == "BINGO" ? "el BINGO" : "la LÍNEA")}!";
        VictoryEmoji.Text = premioLimpio == "BINGO" ? "👑" : "⭐";

        // Tras el bingo, seguir jugando es otra partida, con cartones a elegir
        BtnNuevaPartida.IsVisible = (premioLimpio == "BINGO");
        BtnSeguirPartida.Text = premioLimpio == "BINGO" ? "MISMAS BOLAS" : "SEGUIR JUGANDO";
        BtnSeguirPartida.WidthRequest = (premioLimpio, _isCompactLayout) switch
        {
            ("BINGO", true) => 145,
            ("BINGO", false) => 200,
            (_, true) => 260,
            _ => 350
        };

        _premioTele = new
        {
            titulo = VictoryTitle.Text,
            texto = VictoryMessage.Text,
            emoji = VictoryEmoji.Text,
            filas = resultado.Correcto == true ? resultado.Filas : [],
            numeros = resultado.Numeros
        };
        PintarCartonGanador(resultado);

        var cerrada = new TaskCompletionSource<bool>();
        _victoriaTcs = cerrada;
        VictoryOverlay.IsVisible = true;
        VictoryOverlay.Opacity = 0;
        _confeti.Lanzar(premioLimpio == "BINGO" ? 260 : 110, _tema);
        _confetiTimer.Start();
        var musica = Fanfarria.Sonar(premioLimpio == "BINGO", _tema.Id == "navidad");
        await VictoryOverlay.FadeTo(1, 500);
        _ = VictoryTitle.ScaleTo(1.2, 500).ContinueWith(t => MainThread.BeginInvokeOnMainThread(() => VictoryTitle.ScaleTo(1.0, 500)));
        await musica;
        await HablarAsync($"¡Felicidades, {Unir(nicks)}!");
        await cerrada.Task; // El siguiente aviso espera a que se cierre esta pantalla
    }

    private void CerrarVictoria()
    {
        VictoryOverlay.IsVisible = false;
        _confetiTimer.Stop();
        _confeti.Parar();
        _victoriaTcs?.TrySetResult(true);
    }

    private void PintarCartonGanador(ResultadoPremio resultado)
    {
        double celda = Math.Min(66, (Width - 100) / 9);
        VictoryCartonGrid.ColumnDefinitions = [.. Enumerable.Range(0, 9).Select(_ => new ColumnDefinition(celda))];
        VictoryCartonGrid.RowDefinitions = [.. Enumerable.Range(0, 3).Select(_ => new RowDefinition(Math.Min(56, celda * 1.2)))];
        VictoryCartonGrid.ColumnSpacing = VictoryCartonGrid.RowSpacing = celda < 50 ? 3 : 5;
        VictoryCartonGrid.Children.Clear();
        VictoryCarton.IsVisible = resultado.Correcto == true;
        if (resultado.Correcto != true)
            return;

        for (int fila = 0; fila < 3; fila++)
        {
            for (int col = 0; col < 9; col++)
            {
                int numero = resultado.Filas[fila].FirstOrDefault(n => Math.Min(n / 10, 8) == col);
                bool premiado = resultado.Numeros.Contains(numero);
                VictoryCartonGrid.Add(new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                    BackgroundColor = numero == 0 ? Color.FromArgb("#3A5163") : premiado ? Color.FromArgb("#FFD700") : Colors.White,
                    Content = numero == 0 ? null : new Label
                    {
                        Text = numero.ToString(),
                        TextColor = Colors.Black,
                        FontSize = Math.Min(28, celda * 0.55),
                        FontAttributes = FontAttributes.Bold,
                        HorizontalOptions = LayoutOptions.Center,
                        VerticalOptions = LayoutOptions.Center
                    }
                }, col, fila);
            }
        }
    }

    private async Task AnimarBolaAsync(int n)
    {
        BolaConjunto.CancelAnimations();
        BolaBorder.BackgroundColor = ColoresBola.Para(n);
        BolaConjunto.TranslationX = -260;
        BolaConjunto.Rotation = -360;
        BolaConjunto.Scale = 0.6;
        await Task.WhenAll(
            BolaConjunto.TranslateToAsync(0, 0, 650, Easing.CubicOut),
            BolaConjunto.RotateToAsync(0, 650, Easing.CubicOut),
            BolaConjunto.ScaleToAsync(1, 650, Easing.SpringOut));
    }

    private void MarcarTablero(int n)
    {
        if (_celdasTablero.TryGetValue(n, out var b))
        {
            b.BackgroundColor = Color.FromArgb("#FFD700");
            if (b.Content is Label l) l.TextColor = Colors.Black;

#if !ANDROID
            b.Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Color.FromArgb("#FFD700")),
                Radius = 15,
                Opacity = 0.8f
            };
#endif

            _ = b.ScaleTo(1.3, 300).ContinueWith(t => MainThread.BeginInvokeOnMainThread(() => b.ScaleTo(1.0, 300)));
        }
    }

    private async void SacarBola()
    {
        if (_bombo.Count == 0) return;
        int ronda = _ronda;
        int n = _bombo.Contains(_siguiente) ? _siguiente : ElegirBola();
        _bombo.Remove(n);
        _contadorBolas++;
        _bolasSalidas.Add(n);
        _cantando = true;
        _bolaPendiente = false;

        BallCounterLabel.Text = $"Bolas: {_contadorBolas}/90";
        CurrentNumberLabel.Text = n.ToString();
        FraseLabel.Text = FrasesCantor.Para(_frases, n);
        FraseLabel.FontSize = FraseLabel.Text.Length > 45 ? 15 : 20;
        ActualizarRepetir();
        _ = AnimarBolaAsync(n);
        MarcarTablero(n);
        ActualizarHistorial(n);
        ActualizarNieve();

        var nuevosApunto = ActualizarTension();
        _ = PublicarPartidaAsync();

        try
        {
            var hablar = HablarAsync(TextoBola(n), OpcionesVoz());
            PrepararSiguiente();
            await hablar.WaitAsync(TimeSpan.FromSeconds(20)); // Si la voz se cuelga, el juego sigue

            // Tras hablar puede haber cambiado la partida
            nuevosApunto.RemoveAll(c => _bingoAnunciado.Contains(c));
            if (nuevosApunto.Count > 0 && ronda == _ronda && !_procesandoAvisos)
                await AnunciarTensionAsync(nuevosApunto);
        }
        catch (TimeoutException) { }
        finally { _cantando = false; }

        await SacarPendienteAsync(ronda);
    }

    // Sin voz elegida se usa la que tenga el dispositivo por defecto
    private SpeechOptions? OpcionesVoz() => VoicePicker.SelectedItem is Locale voz ? new SpeechOptions { Locale = voz } : null;

    private void ActualizarRepetir()
    {
        BtnRepetir.IsEnabled = _bolasSalidas.Count > 0;
        BtnRepetir.Opacity = BtnRepetir.IsEnabled ? 1 : 0.45;
    }

    private async void OnRepetirBolaClicked(object? sender, EventArgs e)
    {
        if (_bolasSalidas.Count == 0 || _cantando || _procesandoAvisos) return;

        int ronda = _ronda;
        _cantando = true; // La bola siguiente espera
        try { await HablarAsync(TextoBola(_bolasSalidas[^1]), OpcionesVoz()).WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { }
        finally { _cantando = false; }

        await SacarPendienteAsync(ronda);
    }

    // La bola que tocaba mientras hablaba el cantor
    private async Task SacarPendienteAsync(int ronda)
    {
        if (!_bolaPendiente) return;
        await Task.Delay(300);
        if (!_bolaPendiente || !_timer.IsRunning || _cantando || ronda != _ronda) return;
        _timer.Stop(); // Cuenta el intervalo desde esta bola
        _timer.Start();
        SacarBola();
    }

    private int ElegirBola() => _bombo[_rnd.Next(_bombo.Count)];

    // En x1.5 y x2 la frase se lee pero no se dice: la voz se quedaría atrás
    private string TextoBola(int n)
    {
        string frase = FrasesCantor.Para(_frases, n);
        return frase.Length > 0 && _timer.Interval >= TimeSpan.FromSeconds(4) ? $"{n}. {frase}" : n.ToString();
    }

    private void PrepararSiguiente()
    {
        if (_bombo.Count == 0) return;
        if (!_bombo.Contains(_siguiente)) _siguiente = ElegirBola();
#if ANDROID
        _ = Voz.PrepararAsync(TextoBola(_siguiente));
#endif
    }

    // Envía el estado completo a los móviles y reintenta si falla la red
    private async Task PublicarPartidaAsync()
    {
        GuardarPartida();
        _partidaPorPublicar = true;
        if (_publicandoPartida)
            return;

        _publicandoPartida = true;
        try
        {
            while (_partidaPorPublicar && !_cerrada)
            {
                _partidaPorPublicar = false;
                try
                {
                    await _fb.Child("Salas").Child(_idSala).Child("Partida").PutAsync(new
                    {
                        ronda = _ronda,
                        bolas = _bolasSalidas.ToArray(),
                        linea = !_lineaHabilitada,
                        compartido = _compartido,
                        tema = _tema.Id,
                        estilo = _tema.Estilo,
                        tele = _codigoTele != null || !BarraPestanas.IsVisible // En PC, la tele es la propia app
                    });

                    if (NotificationLabel.Text == TextoSinConexion)
                        NotificationLabel.Text = TextoEsperando;
                }
                catch
                {
                    _partidaPorPublicar = true;
                    if (!_procesandoAvisos)
                        NotificationLabel.Text = TextoSinConexion;
                    await Task.Delay(3000);
                }
            }
        }
        finally
        {
            _publicandoPartida = false;
        }
    }

    private void BuildBoard()
    {
        BingoBoardGrid.Children.Clear();
        _celdasTablero.Clear(); 
        for (int i = 1; i <= 90; i++)
        {
            var b = new Border
            {
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                BackgroundColor = Color.FromArgb("#11White"),
                Content = new Label { Text = i.ToString(), TextColor = Color.FromArgb("#48CAE4"), HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, FontAttributes = FontAttributes.Bold }
            };
            _celdasTablero[i] = b;
            BingoBoardGrid.Add(b, (i - 1) % 10, (i - 1) / 10);
        }
    }

    private void OnCloseVictoryClicked(object sender, EventArgs e) => CerrarVictoria();

    private void OnVictoryResetClicked(object sender, EventArgs e)
    {
        OnReiniciarClicked(null, EventArgs.Empty);
        CerrarVictoria();
    }

    private async void OnReiniciarClicked(object? sender, EventArgs e)
    {
        if (sender is Button)
        {
            if (!_turnoDialogo.Wait(0)) return; // Ya hay otro diálogo abierto

            bool confirmar;
            try { confirmar = await MostrarValidacionPersonalizada("¿Empezar una partida nueva? Cada uno podrá mantener o cambiar sus cartones."); }
            finally { _turnoDialogo.Release(); }
            if (!confirmar) return;
        }

        _timer.Stop();
        _avisosPendientes.Clear();
        _reanudarTrasAvisos = false;
        _bolaPendiente = false;
        _ronda++; // Misma sala: los móviles cambian de cartones sin volver a escanear el QR
        _bolasSalidas.Clear();
        _premiosDados.Clear();
        _compartido = null;
        FrasesCantor.Reiniciar();
        ActualizarRepetir();
        _lineaHabilitada = true;
        _bingoAnunciado.Clear();
        ActualizarTension();
        LineaStatusLabel.IsVisible = false;
        LineaStatusLabel.Text = string.Empty;

        _bombo = Enumerable.Range(1, 90).ToList();
        _ultimasBolas.Clear();
        _contadorBolas = 0;

        BallCounterLabel.Text = "Bolas: 0/90";
        CurrentNumberLabel.Text = "--";
        FraseLabel.Text = string.Empty;
        BolaBorder.BackgroundColor = Color.FromArgb("#5CD1E6");
        NotificationLabel.Text = TextoEsperando;
        BallHistoryContainer.Children.Clear();

        BuildBoard();
        ActualizarNieve();
        _ = PublicarPartidaAsync();
        if (BarraPestanas.IsVisible) MostrarPestana(true); // Quien lleva el mando también elige sus cartones
    }

    private string UrlSala => $"https://dpg210.github.io/bingo/?sala={_idSala}";
    private string EnlaceVisible => $"dpg210.github.io/bingo/?sala={_idSala}";

    private async Task GenerarCodigoQR()
    {
        string url = UrlSala;
        byte[] imageBytes = await Task.Run(() => {
            var qr = QRCodeGenerator.CreateQrCode(url, ECCLevel.Q);
            using var surface = SKSurface.Create(new SKImageInfo(600, 600));
            surface.Canvas.Clear(SKColors.White);
            surface.Canvas.Render(qr, 600, 600, SKColors.White, SKColors.Black);
            using var img = surface.Snapshot();
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        });
        _qrPng = imageBytes;
        QRCodeImage.Source = ImageSource.FromStream(() => new MemoryStream(imageBytes));
    }

    private void OnStartClicked(object sender, EventArgs e)
    {
        if (_procesandoAvisos) _reanudarTrasAvisos = true;
        else _timer.Start();
    }

    private void OnPauseClicked(object sender, EventArgs e)
    {
        _reanudarTrasAvisos = false;
        _timer.Stop();
    }

    private void OnCloseQRClicked(object sender, EventArgs e)
    {
        QRModal.IsVisible = false;
        if (_bolasSalidas.Count == 0)
            OnStartClicked(sender, e);
    }

    private async void OnGenerateQRClicked(object sender, EventArgs e) => await AbrirSalaEsperaAsync();
    private void SetVel0_75(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(5.3); ActualizarEstiloBotonesVelocidad((Button)sender); }
    private void SetVel1(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(4); ActualizarEstiloBotonesVelocidad((Button)sender); }
    private void SetVel1_5(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(2.6); ActualizarEstiloBotonesVelocidad((Button)sender); }
    private void SetVel2(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(2); ActualizarEstiloBotonesVelocidad((Button)sender); }

    private void ActualizarEstiloBotonesVelocidad(Button botonActivo)
    {
        BtnVel0_75.BackgroundColor = Color.FromArgb("#1E5B6E");
        BtnVel1.BackgroundColor = Color.FromArgb("#1E5B6E");
        BtnVel1_5.BackgroundColor = Color.FromArgb("#1E5B6E");
        BtnVel2.BackgroundColor = Color.FromArgb("#1E5B6E");
        botonActivo.BackgroundColor = Color.FromArgb("#C648FF");
    }

    private async Task CargarVoces()
    {
#if ANDROID
        // Si la voz en español no está instalada (o aún se está instalando) se usa una de internet,
        // y se cambia a la instalada en cuanto aparezca
        VoicePicker.ItemDisplayBinding = null;
        VoicePicker.SelectedIndexChanged += (s, e) =>
        {
            Voz.Elegir(VoicePicker.SelectedIndex);
            PrepararSiguiente();
        };

        for (int intento = 0; intento < 60 && !_cerrada; intento++)
        {
            try
            {
                var instaladas = await Voz.CargarVocesAsync(soloInstaladas: true);
                var nombres = instaladas.Count > 0 || VoicePicker.ItemsSource != null ? instaladas : await Voz.CargarVocesAsync(soloInstaladas: false);
                if (nombres.Count > 0)
                {
                    VoicePicker.ItemsSource = nombres;
                    VoicePicker.SelectedIndex = 0;
                }
                if (instaladas.Count > 0) return;
            }
            catch { }
            await Task.Delay(intento < 4 ? 2000 : 10000);
        }
#else
        // El motor de voz puede tardar unos segundos en estar listo
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                var locales = await TextToSpeech.Default.GetLocalesAsync();
                var voces = locales.Where(l => l.Language.StartsWith("es")).ToList();
                if (voces.Count > 0)
                {
                    VoicePicker.ItemsSource = voces;
                    VoicePicker.SelectedIndex = Math.Max(0, voces.FindIndex(l => l.Country is "ES" or "ESP"));
                    return;
                }
            }
            catch { }
            await Task.Delay(2000);
        }
#endif
    }

    private void ActualizarHistorial(int n)
    {
        _ultimasBolas.Insert(0, n);
        if (_ultimasBolas.Count > 5) _ultimasBolas.RemoveAt(5);
        BallHistoryContainer.Children.Clear();
        foreach (var bola in _ultimasBolas)
        {
            var b = new Border
            {
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 25 },
                BackgroundColor = Colors.White,
                WidthRequest = 55,
                HeightRequest = 55,
                Content = new Label { Text = bola.ToString(), TextColor = Colors.Black, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, FontAttributes = FontAttributes.Bold, FontSize = 18 }
            };
            b.Stroke = ColoresBola.Para(bola);
            b.StrokeThickness = 6;
            BallHistoryContainer.Children.Add(b);
        }
    }

    private Task<bool> MostrarValidacionPersonalizada(string mensaje)
    {
        ValidationMessage.Text = mensaje;
        ValidationOverlay.IsVisible = true;
        _validacionTcs = new TaskCompletionSource<bool>();
        return _validacionTcs.Task;
    }

    private void OnValidationYesClicked(object sender, EventArgs e)
    {
        ValidationOverlay.IsVisible = false;
        _validacionTcs?.TrySetResult(true);
    }

    private void OnValidationNoClicked(object sender, EventArgs e)
    {
        ValidationOverlay.IsVisible = false;
        _validacionTcs?.TrySetResult(false);
    }
}