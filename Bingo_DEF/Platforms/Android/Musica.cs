using Android.Content;
using Android.Media;

namespace Bingo_DEF;

/// <summary>
/// Música de fondo con canciones del móvil, una por tema. Baja sola cuando habla el cantor,
/// igual que la de otras apps (Spotify, YouTube Music...).
/// </summary>
public static class Musica
{
    private static readonly string _carpeta = Path.Combine(FileSystem.AppDataDirectory, "musica");
    private static MediaPlayer? _reproductor;
    private static bool _hablando;
    private static bool _enPausa;
    private static AudioFocusRequestClass? _foco;

    public static float Volumen
    {
        get => Preferences.Get("musica_volumen", 0.3f);
        set { Preferences.Set("musica_volumen", value); AplicarVolumen(); }
    }

    public static bool Sonando => _reproductor != null;

    /// <summary>Se ha puesto y no se ha parado a mano, aunque el tema actual no tenga canción.</summary>
    public static bool Activa { get; private set; }

    public static string? Cancion(Tema tema) =>
        Directory.Exists(_carpeta) ? Directory.GetFiles(_carpeta, Nombre(tema) + ".*").FirstOrDefault() : null;

    private static string Nombre(Tema tema) => tema.Id == "" ? "clasico" : tema.Id;

    /// <summary>Copia la canción a la app: así sigue estando aunque se borre la original.</summary>
    public static async Task GuardarAsync(Tema tema, FileResult archivo)
    {
        Soltar();
        Directory.CreateDirectory(_carpeta);
        string temporal = Path.Combine(FileSystem.CacheDirectory, "cancion.tmp");
        await using (var origen = await archivo.OpenReadAsync())
        await using (var destino = File.Create(temporal))
            await origen.CopyToAsync(destino);

        if (Cancion(tema) is { } anterior) File.Delete(anterior);
        File.Move(temporal, Path.Combine(_carpeta, Nombre(tema) + Path.GetExtension(archivo.FileName)), true);
    }

    /// <returns>false si el tema no tiene canción o no se puede reproducir.</returns>
    public static bool Poner(Tema tema)
    {
        Activa = true;
        Soltar();
        if (Cancion(tema) is not { } archivo) return false;

        var nuevo = new MediaPlayer();
        try
        {
            nuevo.SetDataSource(archivo);
            nuevo.Looping = true;
            nuevo.Prepare();
            _reproductor = nuevo;
            CambiarSalida();
            AplicarVolumen();
            if (!_enPausa) nuevo.Start(); // Copiando una canción larga da tiempo a salir de la app
            return true;
        }
        catch
        {
            _reproductor = null;
            nuevo.Release();
            return false;
        }
    }

    public static void Parar()
    {
        Soltar();
        Activa = false;
        _enPausa = false;
    }

    private static void Soltar()
    {
        try { _reproductor?.Release(); } catch { }
        _reproductor = null;
    }

    /// <summary>Al salir de la app se calla, y al volver sigue por donde iba.</summary>
    public static void Pausar(bool pausa)
    {
        if (_enPausa == pausa) return;
        _enPausa = pausa;
        try
        {
            if (pausa) _reproductor?.Pause();
            else _reproductor?.Start();
        }
        catch { Soltar(); }
    }

    public static void Hablando(bool si)
    {
        _hablando = si;
        AplicarVolumen();
        BajarOtrasApps(si);
    }

    // Android les baja el volumen mientras dura la petición
    private static void BajarOtrasApps(bool si)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        try
        {
            var audio = (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;
            _foco ??= new AudioFocusRequestClass.Builder(AudioFocus.GainTransientMayDuck)
                .SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Speech)!.Build()!)
                .Build();
            if (si) audio.RequestAudioFocus(_foco!);
            else audio.AbandonAudioFocusRequest(_foco!);
        }
        catch { } // Sin esto, la otra música solo suena más alta
    }

    /// <summary>Tele o altavoz del móvil, igual que la voz.</summary>
    public static void CambiarSalida()
    {
        try { if (_reproductor != null) Voz.ElegirSalida(_reproductor); } catch { }
    }

    private static void AplicarVolumen()
    {
        float v = _hablando ? Volumen * 0.25f : Volumen;
        try { _reproductor?.SetVolume(v, v); } catch { }
    }
}
