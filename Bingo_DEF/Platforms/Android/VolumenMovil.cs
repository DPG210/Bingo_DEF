using Android.Content;
using Android.Media;
using AStream = Android.Media.Stream;

namespace Bingo_DEF;

/// <summary>
/// Volumen de la música de otras apps. Android no deja tocar el de una sola, así que se mueve
/// el del móvil entero y se le devuelve a la voz lo que pierde.
/// </summary>
public static class VolumenMovil
{
    private const double Tope = 18; // Lo que se puede reforzar la voz sin que suene rota

    private static AudioManager Audio => (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;

    /// <summary>Decibelios que la barra le ha quitado (o dado, si es negativo) a todo el móvil.</summary>
    public static double Compensacion { get; private set; }

    public static double Barra
    {
        get
        {
            try { return (double)Audio.GetStreamVolume(AStream.Music) / Audio.GetStreamMaxVolume(AStream.Music); }
            catch { return 0.5; }
        }
    }

    public static void Poner(double barra)
    {
        try
        {
            int maximo = Audio.GetStreamMaxVolume(AStream.Music), actual = Audio.GetStreamVolume(AStream.Music);
            int nuevo = Math.Clamp((int)Math.Round(barra * maximo), 1, maximo); // A cero también callaría al cantor
            while (nuevo < actual && Compensacion + Db(actual) - Db(nuevo) > Tope) nuevo++;
            if (nuevo == actual) return;

            double cambio = Db(actual) - Db(nuevo);
            Audio.SetStreamVolume(AStream.Music, nuevo, 0);
            Compensacion += cambio;
            Voz.AplicarVolumen();
        }
        catch { } // En "No molestar" algunos móviles no dejan
    }

    private static double Db(int nivel)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            return Math.Max(-60, Audio.GetStreamVolumeDb(AStream.Music, nivel, (int)AudioDeviceType.BuiltinSpeaker));
        return 40 * Math.Log10(Math.Max(nivel, 0.5) / Audio.GetStreamMaxVolume(AStream.Music));
    }
}
