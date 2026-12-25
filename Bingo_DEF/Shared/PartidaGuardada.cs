using Newtonsoft.Json;

namespace Bingo_DEF;

/// <summary>Copia en disco de la partida en curso, por si el sistema cierra la app.</summary>
public sealed class PartidaGuardada
{
    public string Sala { get; set; } = string.Empty;
    public int Ronda { get; set; } = 1;
    public List<int> Bolas { get; set; } = new();
    public bool LineaCerrada { get; set; }
    public List<string> AvisosVistos { get; set; } = new();
    public List<string> PremiosDados { get; set; } = new();
    public string? CodigoTele { get; set; }
    public DateTime Fecha { get; set; }

    private static string Archivo => Path.Combine(FileSystem.AppDataDirectory, "partida.json");

    /// <returns>null si no hay una partida empezada en las últimas 12 horas.</returns>
    public static PartidaGuardada? Cargar()
    {
        try
        {
            var p = JsonConvert.DeserializeObject<PartidaGuardada>(File.ReadAllText(Archivo));
            bool sirve = p is { Sala.Length: > 0 }
                && (p.Bolas.Count > 0 || p.Ronda > 1)
                && DateTime.Now - p.Fecha < TimeSpan.FromHours(12);
            return sirve ? p : null;
        }
        catch { return null; }
    }

    public void Guardar()
    {
        try
        {
            Fecha = DateTime.Now;
            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            // Se escribe aparte y se cambia de golpe: un cierre a medias no deja el archivo roto
            File.WriteAllText(Archivo + ".tmp", JsonConvert.SerializeObject(this));
            File.Move(Archivo + ".tmp", Archivo, true);
        }
        catch { } // Sin copia se puede seguir jugando
    }
}
