namespace Bingo_DEF;

/// <summary>Melodía de victoria generada por código. Suena en Windows y Android.</summary>
public static class Fanfarria
{
#if WINDOWS
    private static Windows.Media.Playback.MediaPlayer? _reproductor;
#endif

    /// <summary>Termina cuando acaba la música, para que la voz no suene encima.</summary>
    public static Task Sonar(bool bingo, bool navidad) => Reproducir(CrearWav(bingo, navidad));

    public static Task Redoble() => Reproducir(CrearRedoble());

    private static async Task Reproducir(byte[] sonido)
    {
#if WINDOWS
        try
        {
            _reproductor ??= new Windows.Media.Playback.MediaPlayer { Volume = 0.6 };
            var wav = new MemoryStream(sonido);
            _reproductor.Source = Windows.Media.Core.MediaSource.CreateFromStream(wav.AsRandomAccessStream(), "audio/wav");
            _reproductor.Play();
            await Task.Delay((sonido.Length - 44) * 1000 / (frecuencia * 2));
        }
        catch { } // Sin sonido se puede seguir jugando
#elif ANDROID
        try
        {
            var archivo = Path.Combine(FileSystem.CacheDirectory, $"sonido{sonido.Length}.wav");
            await File.WriteAllBytesAsync(archivo, sonido);
            await Voz.ReproducirAsync(archivo);
        }
        catch { } // Sin sonido se puede seguir jugando
#endif
    }

    private const int frecuencia = 22050;

    // Redoble de timbal cada vez más fuerte. Tono grave y suave: el ruido puro sonaba a petardeo en el móvil
    private static byte[] CrearRedoble()
    {
        const int golpes = 14;
        int paso = frecuencia / 15, largo = frecuencia / 4;
        var onda = new double[golpes * paso + largo];
        for (int g = 0; g < golpes; g++)
        {
            double fuerza = 0.2 + 0.8 * g / golpes;
            for (int i = 0; i < largo; i++)
            {
                double t = (double)i / frecuencia;
                onda[g * paso + i] += Math.Min(1, i / 100.0) * Math.Exp(-14 * t) * (1 - (double)i / largo) * fuerza
                    * (Math.Sin(2 * Math.PI * 175 * t) + 0.4 * Math.Sin(2 * Math.PI * 262 * t));
            }
        }

        double maximo = onda.Max(Math.Abs);
        return Empaquetar(onda.Select(o => (short)(o / maximo * 0.6 * short.MaxValue)).ToList());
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
