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
    private readonly Queue<(string Nick, string Premio, JToken? Cartones)> _avisosPendientes = new();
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

    private readonly FirebaseClient _fb = new FirebaseClient("https://bingov3-1ec3a-default-rtdb.europe-west1.firebasedatabase.app/");

    public MainPage(string idRecibido)
    {
        InitializeComponent();
        _idSala = idRecibido;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(4);
        _timer.Tick += (s, e) => SacarBola();

        if (BtnVel1 != null) BtnVel1.BackgroundColor = Color.FromArgb("#C648FF");

        BuildBoard();
        _ = CargarVoces();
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
        }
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
                   var premioRaw = notif.Object["tipo"]?.ToString() ?? "Premio";
                   var premio = premioRaw.ToUpper().Trim();

                   MainThread.BeginInvokeOnMainThread(() => {
                       if (!_avisosVistos.Add(clave)) return;
                       if (ronda != null && ronda != _ronda.ToString()) return; // Aviso de una partida anterior
                       _avisosPendientes.Enqueue((nick, premio, cartones));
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
                var (nick, premio, cartones) = aviso;
                NotificationLabel.Text = $"📢 {nick.ToUpper()} CANTA {premio} 📢";
                await HablarAsync($"Atención, {nick} ha cantado {premio}");

                string comprobacion = ComprobadorPremio.Comprobar(premio, cartones, _bolasSalidas);
                string textoAlerta = (premio == "BINGO")
                    ? $"🔥 ¡{nick} dice tener BINGO!\n{comprobacion}\n¿Lo das por bueno?"
                    : $"⭐ {nick} dice tener LÍNEA.\n{comprobacion}\n¿La das por buena?";

                if (await MostrarValidacionPersonalizada(textoAlerta))
                {
                    if (premio == "LÍNEA")
                        DeshabilitarLinea();

                    await MostrarAnimacionVictoria(nick, premio);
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

        _ = PublicarPartidaAsync();
    }

    private async Task MostrarAnimacionVictoria(string nick, string premio)
    {
        string premioLimpio = premio.ToUpper().Trim();
        VictoryMessage.Text = $"¡{nick.ToUpper()} ha ganado {(premioLimpio == "BINGO" ? "el BINGO" : "la LÍNEA")}!";
        VictoryEmoji.Text = premioLimpio == "BINGO" ? "👑" : "⭐";

        BtnNuevaPartida.IsVisible = (premioLimpio == "BINGO");
        BtnSeguirPartida.WidthRequest = (premioLimpio == "BINGO") ? 200 : 350;

        var cerrada = new TaskCompletionSource<bool>();
        _victoriaTcs = cerrada;
        VictoryOverlay.IsVisible = true;
        VictoryOverlay.Opacity = 0;
        await VictoryOverlay.FadeTo(1, 500);
        _ = VictoryTitle.ScaleTo(1.2, 500).ContinueWith(t => MainThread.BeginInvokeOnMainThread(() => VictoryTitle.ScaleTo(1.0, 500)));
        await HablarAsync($"Felicidades {nick}!");
        await cerrada.Task; // El siguiente aviso espera a que se cierre esta pantalla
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
        int n = _bombo[_rnd.Next(_bombo.Count)];
        _bombo.Remove(n);
        _contadorBolas++;
        _bolasSalidas.Add(n);

        BallCounterLabel.Text = $"Bolas: {_contadorBolas}/90";
        CurrentNumberLabel.Text = n.ToString();
        MarcarTablero(n);
        ActualizarHistorial(n);

        _ = PublicarPartidaAsync();

        if (VoicePicker.SelectedItem is Locale voz)
            await HablarAsync(n.ToString(), new SpeechOptions { Locale = voz });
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
                        linea = !_lineaHabilitada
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

    private void OnCloseVictoryClicked(object sender, EventArgs e) { VictoryOverlay.IsVisible = false; _victoriaTcs?.TrySetResult(true); }

    private void OnVictoryResetClicked(object sender, EventArgs e)
    {
        VictoryOverlay.IsVisible = false;
        OnReiniciarClicked(null, EventArgs.Empty);
        _victoriaTcs?.TrySetResult(true);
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
        LineaStatusLabel.IsVisible = false;
        LineaStatusLabel.Text = string.Empty;

        _bombo = Enumerable.Range(1, 90).ToList();
        _ultimasBolas.Clear();
        _contadorBolas = 0;

        BallCounterLabel.Text = "Bolas: 0/90";
        CurrentNumberLabel.Text = "--";
        NotificationLabel.Text = TextoEsperando;
        BallHistoryContainer.Children.Clear();

        BuildBoard();
        _ = PublicarPartidaAsync();
    }

    private async Task GenerarCodigoQR()
    {
        string url = $"https://dpg210.github.io/bingo/?sala={_idSala}";
        byte[] imageBytes = await Task.Run(() => {
            var qr = QRCodeGenerator.CreateQrCode(url, ECCLevel.L);
            using var surface = SKSurface.Create(new SKImageInfo(300, 300));
            surface.Canvas.Clear(SKColors.White);
            surface.Canvas.Render(qr, 300, 300, SKColors.White, SKColors.Black);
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

    private void OnCloseQRClicked(object sender, EventArgs e) => QRModal.IsVisible = false;
    private async void OnGenerateQRClicked(object sender, EventArgs e) { await GenerarCodigoQR(); QRModal.IsVisible = true; }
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
            if (bola == n) b.Stroke = Color.FromArgb("#C648FF");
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