using Android.App;
using Android.Content;
using Android.Hardware.Display;
using Android.OS;
using Android.Provider;
using Android.Views;
using AWebView = Android.Webkit.WebView;

namespace Bingo_DEF;

/// <summary>
/// Usa una tele conectada por Miracast (Smart View) o cable como segunda pantalla:
/// la tele enseña la página del tablero y el móvil sigue con el mando y los cartones.
/// </summary>
public sealed class PantallaTele : Java.Lang.Object, DisplayManager.IDisplayListener
{
    private readonly Activity _actividad;
    private readonly DisplayManager _pantallas;
    private readonly string _url;
    private readonly Action<bool> _alCambiar;
    private Presentacion? _presentacion;

    public PantallaTele(Activity actividad, string url, Action<bool> alCambiar)
    {
        _actividad = actividad;
        _url = url;
        _alCambiar = alCambiar;
        _pantallas = (DisplayManager)actividad.GetSystemService(Context.DisplayService)!;
        _pantallas.RegisterDisplayListener(this, new Handler(Looper.MainLooper!));
        Revisar();
    }

    /// <returns>false si el móvil no tiene ajustes para enviar a una tele.</returns>
    public static bool AbrirAjustes(Activity actividad)
    {
        foreach (var accion in new[] { "android.settings.WIFI_DISPLAY_SETTINGS", Settings.ActionCastSettings })
        {
            try
            {
                actividad.StartActivity(new Intent(accion));
                return true;
            }
            catch { } // Cada marca admite uno u otro
        }
        return false;
    }

    public void OnDisplayAdded(int displayId) => Revisar();
    public void OnDisplayRemoved(int displayId) => Revisar();
    public void OnDisplayChanged(int displayId) => Revisar();

    private void Revisar()
    {
        Voz.TeleConectada = _pantallas.GetDisplays()?.Length > 1; // También si la tele solo duplica el móvil
        var tele = _pantallas.GetDisplays(DisplayManager.DisplayCategoryPresentation)?.FirstOrDefault();
        if (tele?.DisplayId == _presentacion?.Display?.DisplayId)
            return;

        Quitar();
        if (tele != null)
        {
            try
            {
                _presentacion = new Presentacion(_actividad, tele, _url);
                _presentacion.Show();
            }
            catch { _presentacion = null; } // La tele se desconectó justo ahora
        }
        _alCambiar(_presentacion != null);
    }

    private void Quitar()
    {
        try { _presentacion?.Dismiss(); } catch { }
        _presentacion = null;
    }

    public void Cerrar()
    {
        _pantallas.UnregisterDisplayListener(this);
        Voz.TeleConectada = false;
        Quitar();
    }

    private sealed class Presentacion(Context contexto, Display pantalla, string url) : Presentation(contexto, pantalla)
    {
        private AWebView? _web;

        protected override void OnCreate(Bundle? estado)
        {
            base.OnCreate(estado);
            Window!.AddFlags(WindowManagerFlags.KeepScreenOn | WindowManagerFlags.Fullscreen);
            _web = new AWebView(Context!);
            _web.SetBackgroundColor(Android.Graphics.Color.Rgb(8, 26, 34));
            _web.Settings.JavaScriptEnabled = true;
            _web.Settings.DomStorageEnabled = true;
            _web.Settings.CacheMode = Android.Webkit.CacheModes.NoCache; // Que la tele no enseñe una versión vieja de la web
            _web.SetWebViewClient(new Cliente(url));
            SetContentView(_web);
            _web.LoadUrl(url);
        }

        protected override void OnStop()
        {
            _web?.Destroy();
            _web = null;
            base.OnStop();
        }
    }

    // Si no había red al conectar, lo vuelve a intentar
    private sealed class Cliente(string url) : Android.Webkit.WebViewClient
    {
        public override void OnReceivedError(AWebView? view, Android.Webkit.IWebResourceRequest? request, Android.Webkit.WebResourceError? error)
        {
            if (request?.IsForMainFrame == true)
                view?.PostDelayed(() => { try { view.LoadUrl(url); } catch { } }, 4000);
        }
    }
}
