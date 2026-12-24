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

    public MainPage(string idRecibido)
    {
        InitializeComponent();
        _idSala = idRecibido;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(4);
        _timer.Tick += (s, e) => SacarBola();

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

        // Del 1 de diciembre al 6 de enero se activa solo
        var hoy = DateTime.Today;
        NavidadCheck.IsChecked = hoy.Month == 12 || (hoy.Month == 1 && hoy.Day <= 6);

        BuildBoard();
        _ = CargarVoces();
        IniciarEscuchaJugadores();
        _ = AbrirSalaEsperaAsync();
        IniciarEscuchaAvisos();
        _ = PublicarPartidaAsync();

        SizeChanged += (_, _) => AplicarLayoutResponsive();
        Loaded += (_, _) => AplicarLayoutResponsive();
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

    private void OnNavidadChanged(object? sender, CheckedChangedEventArgs e)
    {
        bool navidad = e.Value;
        Fondo1.Color = Color.FromArgb(navidad ? "#2B0710" : "#06131A");
        Fondo2.Color = Color.FromArgb(navidad ? "#6B1420" : "#0B3948");
        Fondo3.Color = Color.FromArgb(navidad ? "#0F4A2C" : "#173F52");
        ActualizarTension();
        BolaEnganche.IsVisible = navidad;
        NieveView.IsVisible = navidad;
        if (navidad) _nieveTimer.Start();
        else _nieveTimer.Stop();

        _ = PublicarPartidaAsync();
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
                IniciarEscuchaJugadores();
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
            ? (NavidadCheck.IsChecked ? "🎄 TABLERO GENERAL 🎄" : "TABLERO GENERAL")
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
        Fanfarria.Redoble();
        await Task.Delay(900);

        if (!_procesandoAvisos)
            await HablarAsync(nicks.Count == 1
                ? $"¡Atención! A {nicks[0]} le falta uno para el bingo"
                : $"¡Atención! A {string.Join(" y a ", nicks)} les falta uno para el bingo");
    }

    private void OnMarcadorClicked(object? sender, EventArgs e)
    {
        PintarMarcador();
        MarcadorOverlay.IsVisible = true;
    }

    private void OnCerrarMarcadorClicked(object? sender, EventArgs e) => MarcadorOverlay.IsVisible = false;

    private async void OnBorrarMarcadorClicked(object? sender, EventArgs e)
    {
        if (!_turnoDialogo.Wait(0)) return; // Ya hay otro diálogo abierto

        try
        {
            if (await MostrarValidacionPersonalizada("¿Borrar todos los premios de la noche?"))
            {
                _marcador.Borrar();
                PintarMarcador();
            }
        }
        finally { _turnoDialogo.Release(); }
    }

    private void PintarMarcador()
    {
        MarcadorPanel.Children.Clear();
        var lista = _marcador.Clasificacion;

        if (lista.Count == 0)
            MarcadorPanel.Children.Add(new Label
            {
                Text = "Todavía no ha ganado nadie. ¡A por la primera línea!",
                TextColor = Colors.White, FontSize = 22, HorizontalOptions = LayoutOptions.Center, Margin = 30
            });

        foreach (var p in lista)
        {
            int puesto = 1 + lista.Count(x => x.Puntos > p.Puntos); // Los empates comparten medalla
            string medalla = puesto switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => $"{puesto}." };

            var fila = new Grid { ColumnDefinitions = { new(60), new(GridLength.Star), new(GridLength.Auto), new(130) }, ColumnSpacing = 14 };
            void Poner(string texto, int columna, Color color, LayoutOptions lado) => fila.Add(new Label
            {
                Text = texto, TextColor = color, FontSize = puesto == 1 ? 30 : 24, FontAttributes = FontAttributes.Bold,
                HorizontalOptions = lado, VerticalOptions = LayoutOptions.Center
            }, columna);

            Poner(medalla, 0, Colors.White, LayoutOptions.Center);
            Poner($"{p.Emoji} {p.Nick}", 1, Colors.White, LayoutOptions.Start);
            Poner($"👑 {p.Bingos}   ⭐ {p.Lineas}", 2, Color.FromArgb("#A7D8E8"), LayoutOptions.End);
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
    }

    private async Task AbrirSalaEsperaAsync()
    {
        BtnJugar.Text = _bolasSalidas.Count == 0 ? "¡A JUGAR!" : "VOLVER";
        EnlaceLabel.Text = $"dpg210.github.io/bingo/?sala={_idSala}";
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
               IniciarEscuchaAvisos();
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
                    _marcador.Sumar(nick, emoji, premio == "BINGO");
                    if (premio == "LÍNEA")
                        DeshabilitarLinea();

                    await MostrarAnimacionVictoria(nick, premio, resultado);
                }
            }
        }
        finally
        {
            _turnoDialogo.Release();
            _procesandoAvisos = false;
            NotificationLabel.Text = TextoEsperando;

            // Solo sigue sacando bolas si no estaba en pausa
            if (_reanudarTrasAvisos)
                _timer.Start();
        }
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
            await TextToSpeech.Default.SpeakAsync(texto, opciones);
        }
        catch { } // Sin voz se puede seguir jugando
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

    private async Task MostrarAnimacionVictoria(string nick, string premio, ResultadoPremio resultado)
    {
        string premioLimpio = premio.ToUpper().Trim();
        VictoryMessage.Text = $"¡{nick.ToUpper()} ha ganado {(premioLimpio == "BINGO" ? "el BINGO" : "la LÍNEA")}!";
        VictoryEmoji.Text = premioLimpio == "BINGO" ? "👑" : "⭐";

        BtnNuevaPartida.IsVisible = (premioLimpio == "BINGO");
        BtnSeguirPartida.WidthRequest = (premioLimpio == "BINGO") ? 200 : 350;

        PintarCartonGanador(resultado);

        var cerrada = new TaskCompletionSource<bool>();
        _victoriaTcs = cerrada;
        VictoryOverlay.IsVisible = true;
        VictoryOverlay.Opacity = 0;
        _confeti.Lanzar(premioLimpio == "BINGO" ? 260 : 110, NavidadCheck.IsChecked);
        _confetiTimer.Start();
        Fanfarria.Sonar(premioLimpio == "BINGO", NavidadCheck.IsChecked);
        await VictoryOverlay.FadeTo(1, 500);
        _ = VictoryTitle.ScaleTo(1.2, 500).ContinueWith(t => MainThread.BeginInvokeOnMainThread(() => VictoryTitle.ScaleTo(1.0, 500)));
        await HablarAsync($"Felicidades {nick}!");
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
                        FontSize = 28,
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

            b.Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Color.FromArgb("#FFD700")),
                Radius = 15,
                Opacity = 0.8f
            };

            _ = b.ScaleTo(1.3, 300).ContinueWith(t => MainThread.BeginInvokeOnMainThread(() => b.ScaleTo(1.0, 300)));
        }
    }

    private async void SacarBola()
    {
        if (_bombo.Count == 0) return;
        int ronda = _ronda;
        int n = _bombo[_rnd.Next(_bombo.Count)];
        _bombo.Remove(n);
        _contadorBolas++;
        _bolasSalidas.Add(n);

        BallCounterLabel.Text = $"Bolas: {_contadorBolas}/90";
        CurrentNumberLabel.Text = n.ToString();
        string frase = FrasesCantor.Para(n);
        FraseLabel.Text = FrasesCheck.IsChecked ? frase : string.Empty;
        _ = AnimarBolaAsync(n);
        MarcarTablero(n);
        ActualizarHistorial(n);

        var nuevosApunto = ActualizarTension();
        _ = PublicarPartidaAsync();

        // En x1.5 y x2 la frase se lee pero no se dice: la voz se quedaría atrás
        bool decirFrase = FrasesCheck.IsChecked && frase.Length > 0 && _timer.Interval >= TimeSpan.FromSeconds(4);
        if (VoicePicker.SelectedItem is Locale voz)
            await HablarAsync(decirFrase ? $"{n}. {frase}" : n.ToString(), new SpeechOptions { Locale = voz });

        // Tras hablar puede haber cambiado la partida
        nuevosApunto.RemoveAll(c => _bingoAnunciado.Contains(c));
        if (nuevosApunto.Count > 0 && ronda == _ronda && !_procesandoAvisos)
            await AnunciarTensionAsync(nuevosApunto);
    }

    // Envía el estado completo a los móviles y reintenta si falla la red
    private async Task PublicarPartidaAsync()
    {
        _partidaPorPublicar = true;
        if (_publicandoPartida)
            return;

        _publicandoPartida = true;
        try
        {
            while (_partidaPorPublicar)
            {
                _partidaPorPublicar = false;
                try
                {
                    await _fb.Child("Salas").Child(_idSala).Child("Partida").PutAsync(new
                    {
                        ronda = _ronda,
                        bolas = _bolasSalidas.ToArray(),
                        linea = !_lineaHabilitada,
                        tema = NavidadCheck.IsChecked ? "navidad" : ""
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
        if (sender is Button b && b.Text == "RESET")
        {
            if (!_turnoDialogo.Wait(0)) return; // Ya hay otro diálogo abierto

            bool confirmar;
            try { confirmar = await MostrarValidacionPersonalizada("¿Empezar una partida nueva? Todos recibirán cartones nuevos."); }
            finally { _turnoDialogo.Release(); }
            if (!confirmar) return;
        }

        _timer.Stop();
        _avisosPendientes.Clear();
        _reanudarTrasAvisos = false;
        _ronda++; // Misma sala: los móviles cambian de cartones sin volver a escanear el QR
        _bolasSalidas.Clear();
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
        _ = PublicarPartidaAsync();
    }

    private async Task GenerarCodigoQR()
    {
        string url = $"https://dpg210.github.io/bingo/?sala={_idSala}";
        byte[] imageBytes = await Task.Run(() => {
            var qr = QRCodeGenerator.CreateQrCode(url, ECCLevel.Q);
            using var surface = SKSurface.Create(new SKImageInfo(600, 600));
            surface.Canvas.Clear(SKColors.White);
            surface.Canvas.Render(qr, 600, 600, SKColors.White, SKColors.Black);
            using var img = surface.Snapshot();
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        });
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
    private void SetVel1(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(4); ActualizarEstiloBotonesVelocidad((Button)sender); }
    private void SetVel1_5(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(2.6); ActualizarEstiloBotonesVelocidad((Button)sender); }
    private void SetVel2(object sender, EventArgs e) { _timer.Interval = TimeSpan.FromSeconds(2); ActualizarEstiloBotonesVelocidad((Button)sender); }

    private void ActualizarEstiloBotonesVelocidad(Button botonActivo)
    {
        BtnVel1.BackgroundColor = Color.FromArgb("#1E5B6E");
        BtnVel1_5.BackgroundColor = Color.FromArgb("#1E5B6E");
        BtnVel2.BackgroundColor = Color.FromArgb("#1E5B6E");
        botonActivo.BackgroundColor = Color.FromArgb("#C648FF");
    }

    private async Task CargarVoces()
    {
        try
        {
            var locales = await TextToSpeech.Default.GetLocalesAsync();
            VoicePicker.ItemsSource = locales.Where(l => l.Language.StartsWith("es")).ToList();
            if (VoicePicker.ItemsSource.Count > 0) VoicePicker.SelectedIndex = 0;
        }
        catch { }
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