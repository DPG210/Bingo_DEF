namespace Bingo_DEF;

/// <summary>Melodía de victoria generada por código. Suena en Windows y Android.</summary>
public static class Fanfarria
{
#if WINDOWS
    private static Windows.Media.Playback.MediaPlayer? _reproductor;
#elif ANDROID
    private static Android.Media.MediaPlayer? _reproductor;
#endif

    public static void Sonar(bool bingo, bool navidad) => Reproducir(CrearWav(bingo, navidad));

    public static void Redoble() => Reproducir(CrearRedoble());

    private static void Reproducir(byte[] sonido)
    {
#if WINDOWS
        try
        {
            _reproductor ??= new Windows.Media.Playback.MediaPlayer { Volume = 0.6 };
            var wav = new MemoryStream(sonido);
            _reproductor.Source = Windows.Media.Core.MediaSource.CreateFromStream(wav.AsRandomAccessStream(), "audio/wav");
            _reproductor.Play();
        }
        catch { } // Sin sonido se puede seguir jugando
#elif ANDROID
        try
        {
            var archivo = Path.Combine(FileSystem.CacheDirectory, "sonido.wav");
            _reproductor?.Release();
            File.WriteAllBytes(archivo, sonido);
            _reproductor = new Android.Media.MediaPlayer();
            _reproductor.SetDataSource(archivo);
            _reproductor.Prepare();
            _reproductor.Start();
        }
        catch { } // Sin sonido se puede seguir jugando
#endif
    }

    private const int frecuencia = 22050;

    // Golpes de tambor cada vez más fuertes
    private static byte[] CrearRedoble()
    {
        var muestras = new List<short>();
        const int golpes = 22;
        for (int g = 0; g < golpes; g++)
        {
            int total = frecuencia / 24;
            double fuerza = 0.25 + 0.75 * g / golpes;
            for (int i = 0; i < total; i++)
                muestras.Add((short)((Random.Shared.NextDouble() * 2 - 1) * Math.Exp(-6.0 * i / total) * fuerza * 0.6 * short.MaxValue));
        }
        return Empaquetar(muestras);
    }

    public static byte[] CrearWav(bool bingo, bool navidad = false)
    {
        (double Hz, double Seg)[] notas = navidad
            // Jingle Bells; en la línea suena solo el principio
            ? [(659, .2), (659, .2), (659, .4), (659, .2), (659, .2), (659, .4),
               .. bingo ? new (double, double)[] { (659, .2), (784, .2), (523, .3), (587, .1), (659, .8) } : []]
            : bingo
            ? [(523, .14), (659, .14), (784, .14), (1047, .3), (784, .14), (1047, .7)]
            : [(523, .14), (659, .14), (784, .45)];

        var muestras = new List<short>();
        foreach (var (hz, seg) in notas)
        {
            int total = (int)(seg * frecuencia);
            for (int i = 0; i < total; i++)
            {
                double t = (double)i / frecuencia;
                double volumen = Math.Min(1, i / 200.0) * (1 - (double)i / total);
                double onda = Math.Sin(2 * Math.PI * hz * t) + 0.35 * Math.Sin(4 * Math.PI * hz * t);
                muestras.Add((short)(onda / 1.35 * volumen * 0.7 * short.MaxValue));
            }
        }

        return Empaquetar(muestras);
    }

    private static byte[] Empaquetar(List<short> muestras)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int bytes = muestras.Count * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(frecuencia); w.Write(frecuencia * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var m in muestras) w.Write(m);
        w.Flush();
        return ms.ToArray();
    }
}
