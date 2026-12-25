using Android.Content;
using Android.Media;
using Android.Net.Wifi;
using Android.OS;
using Android.Speech.Tts;
using AVoz = Android.Speech.Tts.Voice;
using TextToSpeech = Android.Speech.Tts.TextToSpeech;

namespace Bingo_DEF;

/// <summary>
/// Voz del cantor en Android. Primero genera el audio en un archivo y luego lo reproduce:
/// así la bola siguiente ya está lista cuando sale y no hay cortes.
/// </summary>
public static class Voz
{
    private static readonly SemaphoreSlim _turno = new(1, 1); // Nunca suenan dos cosas a la vez
    private static readonly Dictionary<string, Task<string?>> _preparados = new();
    private static readonly string _carpeta = Path.Combine(FileSystem.CacheDirectory, "voz");
    private static Task<TextToSpeech?>? _motor;
    private static List<AVoz> _voces = new();
    private static AVoz? _voz;
    private static int _contador;

    private static bool _teleConectada;
    private static bool _sonidoPorMovil;
    private static AudioTrack? _silencio;
    private static WifiManager.WifiLock? _wifi;

    private const double SubidaMaxima = 12; // dB por encima de lo normal, con la barra al final
    private static MediaPlayer? _sonando;
    private static Android.Media.Audiofx.LoudnessEnhancer? _refuerzo;

    /// <summary>
    /// Barra del cantor, el redoble y la fanfarria, de 0 a 1. A la mitad suena normal, y por encima se refuerza:
    /// Android no deja pasar del 100 % de otra forma, y la música de otras apps la tapaba.
    /// </summary>
    public static double Barra
    {
        get => Preferences.Get("voz_barra", 0.5);
        set { Preferences.Set("voz_barra", value); AplicarVolumen(); }
    }

    private static double Decibelios => 40 * Math.Log10(Math.Max(Barra, 0.001)) + SubidaMaxima + VolumenMovil.Compensacion;

    /// <summary>Sin refuerzo, para la voz de reserva. De 0 a 1.</summary>
    public static float Volumen => (float)Math.Min(1, Math.Pow(10, Decibelios / 20));

    public static void AplicarVolumen()
    {
        if (_sonando is not { } reproductor) return;
        try
        {
            reproductor.SetVolume(Volumen, Volumen);
            int refuerzo = (int)(Math.Clamp(Decibelios, 0, 24) * 100); // En centésimas de dB
            if (refuerzo > 0) _refuerzo ??= new(reproductor.AudioSessionId);
            _refuerzo?.SetTargetGain(refuerzo);
            _refuerzo?.SetEnabled(refuerzo > 0);
        }
        catch { } // Justo acababa de sonar, o el móvil no tiene refuerzo
    }

    private static void SoltarRefuerzo()
    {
        try { _refuerzo?.Release(); } catch { }
        _refuerzo = null;
    }

    /// <summary>Hay una tele por Miracast o cable.</summary>
    public static bool TeleConectada
    {
        get => _teleConectada;
        set { if (_teleConectada != value) { _teleConectada = value; PrepararConexion(); } }
    }

    /// <summary>Con la tele conectada, el sonido sale por el móvil. Útil si por Miracast llega a tirones.</summary>
    public static bool SonidoPorMovil
    {
        get => _sonidoPorMovil;
        set { if (_sonidoPorMovil != value) { _sonidoPorMovil = value; PrepararConexion(); } }
    }

    /// <summary>Voces en español, las de España primero. Las instaladas en el móvil no usan internet.</summary>
    /// <param name="soloInstaladas">false para aceptar también las que van por internet.</param>
    public static async Task<List<string>> CargarVocesAsync(bool soloInstaladas)
    {
        if (await (_motor ??= CrearMotorAsync()) is not { } tts)
        {
            _motor = null; // El próximo intento empieza de cero
            return new();
        }

        var voces = (tts.Voices ?? new List<AVoz>())
            .Where(v => v.Locale?.Language is "es" or "spa" && (!soloInstaladas || !v.IsNetworkConnectionRequired
                        && v.Features?.Contains(TextToSpeech.Engine.KeyFeatureNotInstalled) != true))
            .OrderByDescending(v => v.Locale!.Country is "ES" or "ESP")
            .ThenByDescending(v => (int)v.Quality)
            .ThenBy(v => v.Name)
            .ToList();
        if (voces.Count == 0) return new();
        _voces = voces;

        var cuenta = new Dictionary<string, int>();
        return _voces.Select(v =>
        {
            string pais = v.Locale!.DisplayCountry is { Length: > 0 } p ? p : "Español";
            cuenta[pais] = cuenta.GetValueOrDefault(pais) + 1;
            return $"{pais} {cuenta[pais]}";
        }).ToList();
    }

    public static void Elegir(int indice)
    {
        _voz = indice >= 0 && indice < _voces.Count ? _voces[indice] : null;
        _preparados.Clear();
    }

    /// <summary>Genera el audio sin que suene. Devuelve null si el motor no puede.</summary>
    public static Task<string?> PrepararAsync(string texto)
    {
        if (_preparados.Count > 60) _preparados.Clear();
        if (!_preparados.TryGetValue(texto, out var tarea) || tarea is { IsCompletedSuccessfully: true, Result: null })
            _preparados[texto] = tarea = GenerarAsync(texto);
        return tarea;
    }

    /// <returns>false si no se ha podido usar esta voz.</returns>
    public static async Task<bool> HablarAsync(string texto)
    {
        if (await PrepararAsync(texto) is not { } archivo) return false;
        await ReproducirAsync(archivo);
        return true;
    }

    public static async Task ReproducirAsync(string archivo)
    {
        await _turno.WaitAsync();
        try
        {
            await Task.Run(async () =>
            {
                using var reproductor = new MediaPlayer();
                var fin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                reproductor.Completion += (s, e) => fin.TrySetResult();
                reproductor.Error += (s, e) => { e.Handled = true; fin.TrySetResult(); };
                reproductor.SetDataSource(archivo);
                reproductor.Prepare();
                ElegirSalida(reproductor);
                Musica.Hablando(true);
                _sonando = reproductor;
                AplicarVolumen();
                reproductor.Start();
                await Task.WhenAny(fin.Task, Task.Delay(reproductor.Duration + 1500));
                _sonando = null;
                SoltarRefuerzo();
                reproductor.Release();
            });
        }
        catch { } // Sin sonido se puede seguir jugando
        finally
        {
            _sonando = null;
            SoltarRefuerzo();
            Musica.Hablando(false);
            _turno.Release();
        }
    }

    // Con la tele por Miracast: wifi sin ahorro de energía y canal de sonido siempre abierto,
    // porque abrirlo y cerrarlo con cada bola da chasquidos
    private static void PrepararConexion()
    {
        try
        {
            if (_teleConectada && _wifi is null)
            {
                var wifi = (WifiManager)Android.App.Application.Context.GetSystemService(Context.WifiService)!;
                _wifi = wifi.CreateWifiLock(Android.Net.WifiMode.FullHighPerf, "bingo-tele");
                _wifi?.Acquire();
            }
            else if (!_teleConectada && _wifi != null)
            {
                if (_wifi.IsHeld) _wifi.Release();
                _wifi = null;
            }
        }
        catch { _wifi = null; } // Es una ayuda: sin ella también funciona

        try
        {
            bool abrir = _teleConectada && !_sonidoPorMovil;
            if (abrir && _silencio is null) _silencio = CrearSilencio();
            else if (!abrir && _silencio != null)
            {
                _silencio.Stop();
                _silencio.Release();
                _silencio = null;
            }
        }
        catch { _silencio = null; }

        Musica.CambiarSalida();
    }

    // Un segundo de silencio que se repite sin parar
    private static AudioTrack? CrearSilencio()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23)) return null;

        const int frecuencia = 48000;
        var vacio = new byte[frecuencia * 4];
        var pista = new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build()!)
            .SetAudioFormat(new AudioFormat.Builder().SetSampleRate(frecuencia)!.SetEncoding(Android.Media.Encoding.Pcm16bit)!.SetChannelMask(ChannelOut.Stereo)!.Build()!)
            .SetBufferSizeInBytes(vacio.Length)
            .SetTransferMode(AudioTrackMode.Static)
            .Build();
        pista.Write(vacio, 0, vacio.Length);
        pista.SetLoopPoints(0, frecuencia, -1);
        pista.Play();
        return pista;
    }

    public static void ElegirSalida(MediaPlayer reproductor)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return;
        if (!TeleConectada || !SonidoPorMovil)
        {
            // La que elija Android: tele, Bluetooth, auriculares... Solo si antes se forzó otra
            if (reproductor.PreferredDevice != null) reproductor.SetPreferredDevice(null);
            return;
        }

        var audio = (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;
        var altavoz = audio.GetDevices(GetDevicesTargets.Outputs)?.FirstOrDefault(d => d.Type == AudioDeviceType.BuiltinSpeaker);
        if (altavoz != null) reproductor.SetPreferredDevice(altavoz);
    }

    private static async Task<TextToSpeech?> CrearMotorAsync()
    {
        try
        {
            if (Directory.Exists(_carpeta)) Directory.Delete(_carpeta, true);
            Directory.CreateDirectory(_carpeta);

            var listo = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tts = new TextToSpeech(Android.App.Application.Context, new AlIniciar(listo));
            if (await Task.WhenAny(listo.Task, Task.Delay(20000)) != listo.Task || !listo.Task.Result)
            {
                tts.Shutdown();
                return null;
            }
            tts.SetOnUtteranceProgressListener(_escucha);
            return tts;
        }
        catch { return null; }
    }

    private static async Task<string?> GenerarAsync(string texto)
    {
        try
        {
            if (_motor is null || _voz is null || await _motor is not { } tts) return null;

            string id = $"v{++_contador}";
            string archivo = Path.Combine(_carpeta, id + ".wav");
            var hecho = _escucha.Esperar(id);
            tts.SetVoice(_voz);
            if (tts.SynthesizeToFile(texto, new Bundle(), new Java.IO.File(archivo), id) != OperationResult.Success)
                return null;
            return await Task.WhenAny(hecho, Task.Delay(6000)) == hecho && hecho.Result ? archivo : null;
        }
        catch { return null; }
    }

    private static readonly Escucha _escucha = new();

    private sealed class AlIniciar(TaskCompletionSource<bool> listo) : Java.Lang.Object, TextToSpeech.IOnInitListener
    {
        public void OnInit(OperationResult status) => listo.TrySetResult(status == OperationResult.Success);
    }

    private sealed class Escucha : UtteranceProgressListener
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<bool>> _pendientes = new();

        public Task<bool> Esperar(string id) =>
            (_pendientes[id] = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        private void Acabar(string? id, bool bien)
        {
            if (id != null && _pendientes.TryRemove(id, out var t)) t.TrySetResult(bien);
        }

        public override void OnStart(string? utteranceId) { }
        public override void OnDone(string? utteranceId) => Acabar(utteranceId, true);
        [Obsolete] public override void OnError(string? utteranceId) => Acabar(utteranceId, false);
        public override void OnError(string? utteranceId, TextToSpeechError errorCode) => Acabar(utteranceId, false);
    }
}
