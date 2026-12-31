// Open Stream | GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Open_Stream.Services;

namespace Open_Stream;
public sealed partial class MainPage
{
    // Translate static interface labels only. Never modify provider data or navigation tags.
    private static readonly Dictionary<string,string> SpanishLabels = new()
    {
        ["Settings"] = "Ajustes",
        ["Interface"] = "Interfaz",
        ["Content"] = "Contenido",
        ["Player"] = "Reproductor",
        ["Audio"] = "Audio",
        ["Subtitles"] = "Subt\u00edtulos",
        ["Streaming"] = "Transmisi\u00f3n",
        ["Integrations"] = "Integraciones",
        ["Profiles"] = "Perfiles",
        ["Accessibility"] = "Accesibilidad",
        ["About"] = "Acerca de",
        ["Display and motion"] = "Pantalla y movimiento",
        ["Theme"] = "Tema",
        ["Interface zoom"] = "Zoom de interfaz",
        ["Animate focused posters"] = "Animar carteles seleccionados",
        ["UI language"] = "Idioma de interfaz",
        ["Home Spotlight"] = "Destacados de inicio",
        ["Show Spotlight"] = "Mostrar destacados",
        ["Choose catalogues for the rotating banner on Home."] = "Elige los cat\u00e1logos para el banner de inicio.",
        ["Arrange Home shelves"] = "Organizar filas",
        ["Playback Lab"] = "Prueba de v\u00eddeo",
        ["Diagnostics"] = "Diagn\u00f3stico",
        ["Manage add-ons"] = "Gestionar complementos",
        ["Manage Stremio account"] = "Cuenta de Stremio",
        ["Server, cache and torrent profile"] = "Servidor, cach\u00e9 y torrents",
        ["Resume saved position"] = "Continuar reproducci\u00f3n",
        ["Play next episode after 10 seconds"] = "Siguiente episodio en 10 segundos",
        ["Try another source on failure"] = "Probar otra fuente si falla",
        ["Preferred quality"] = "Calidad preferida",
        ["Autoplay and recovery use the same source type as your selection."] = "La reproducci\u00f3n autom\u00e1tica y la recuperaci\u00f3n usan el mismo tipo de fuente.",
        ["Preferred audio language"] = "Idioma de audio preferido",
        ["Use Options during playback to switch tracks or try compatibility audio."] = "En Opciones puedes cambiar de pista o probar el audio compatible.",
        ["Preferred add-on subtitles"] = "Idioma de subt\u00edtulos externos",
        ["Text size"] = "Tama\u00f1o del texto",
        ["Text colour"] = "Color del texto",
        ["Background"] = "Fondo",
        ["Delay in milliseconds"] = "Retardo en milisegundos",
        ["Style and timing apply to add-on subtitles. Embedded captions use system settings."] = "El estilo y el retardo se aplican a subt\u00edtulos externos. Los integrados usan los ajustes del sistema.",
        ["Buffer progress appears during playback when the source reports it."] = "El progreso del b\u00fafer aparece si la fuente lo indica.",
        ["Sync Stremio add-ons"] = "Sincronizar complementos",
        ["Switch profile"] = "Cambiar perfil",
        ["Local profile badge"] = "Icono de perfil",
        ["Reduce motion"] = "Reducir movimiento",
        ["Larger interface (125%)"] = "Ampliar interfaz (125%)",
        ["System high contrast"] = "Contraste del sistema",
        ["Open Microsoft Store for updates"] = "Ver actualizaciones en la tienda",
        ["Search"] = "Buscar",
        ["Home"] = "Inicio",
        ["Discover"] = "Explorar",
        ["Library"] = "Biblioteca",
        ["My library"] = "Mi biblioteca",
        ["Profile"] = "Perfil",
        ["Downloads"] = "Descargas",
        ["Add-ons"] = "Complementos",
        ["Refresh"] = "Actualizar",
        ["More info"] = "M\u00e1s informaci\u00f3n",
        ["Play"] = "Reproducir",
        ["Continue Watching"] = "Seguir viendo",
        ["Trending Now"] = "Tendencias",
        ["Movie or series title"] = "T\u00edtulo de pel\u00edcula o serie",
        ["Load more"] = "Cargar m\u00e1s",
        ["Theme, zoom and Spotlight are saved per profile on this device."] = "El tema, el zoom y los destacados se guardan por perfil en este dispositivo.",
        ["All installed catalogues"] = "Todos los cat\u00e1logos",
        ["Media type"] = "Tipo",
        ["Catalogue"] = "Cat\u00e1logo",
        ["Genre"] = "G\u00e9nero",
        ["Select"] = "Elegir",
        ["Quick actions"] = "Acciones",
        ["Back"] = "Volver",
        ["High contrast"] = "Contraste alto",
        ["On"] = "S\u00ed",
        ["Off"] = "No",
    };

    internal static string Caption(string label)
    {
        bool spanish = Experience.Get("Language") == "es";
        if (spanish) return SpanishLabels.GetValueOrDefault(label,label);
        return SpanishLabels.FirstOrDefault(p => p.Value == label).Key ?? label;
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingInterfaceSettings || sender is not ComboBox { SelectedIndex: >= 0 } picker) return;
        Experience.Set("Language",picker.SelectedIndex == 1 ? "es" : "en");
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        void Translate(UIElement element)
        {
            switch (element)
            {
                case TextBlock label when !string.IsNullOrEmpty(label.Text): label.Text = Caption(label.Text); break;
                case Button button when button.Content is string text: button.Content = Caption(text); break;
                case Button button when button.Content is Panel panel: Translate(panel); break;
                case ComboBox box when box.Header is string header: box.Header = Caption(header); break;
                case ToggleSwitch toggle: toggle.OnContent = Caption("On"); toggle.OffContent = Caption("Off"); break;
                case Border border when border.Child != null: Translate(border.Child); break;
                case ScrollViewer scroll when scroll.Content is UIElement child: Translate(child); break;
                case Panel container: foreach (var item in container.Children) Translate(item); break;
            }
        }
        Translate(SettingsPanel);
        Translate(BottomControllerBar);
        foreach (ComboBoxItem choice in PrefsCompact.Items)
            if (choice.Content is string label) choice.Content = Caption(label);
        foreach (var button in new[]{FeaturedPlayButton,FeaturedDetailsButton,ContinueWatchingHeader,
            BrowseCatalogButton,SearchSubmitButton,DiscoverMoreButton}) Translate(button);
        SearchBox.PlaceholderText = Caption("Movie or series title");
        if (SettingsPanel.Visibility == Visibility.Visible)
        {
            PageTitle.Text = Caption("Settings");
            PageSubtitle.Text = Caption("Theme, zoom and Spotlight are saved per profile on this device.");
        }
        Shell?.TranslateRail();
    }
}
