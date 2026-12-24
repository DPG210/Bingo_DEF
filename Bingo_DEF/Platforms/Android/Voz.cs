using Android.Media;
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
                reproductor.Start();
                await Task.WhenAny(fin.Task, Task.Delay(reproductor.Duration + 1500));
                reproductor.Release();
            });
        }
        catch { } // Sin sonido se puede seguir jugando
        finally { _turno.Release(); }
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
