using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.HomeDB.Auth.Configuration
{
    /// <summary>
    /// Ajustes del plugin. Jellyfin los guarda en un XML y los edita desde configPage.html.
    /// </summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        //Dirección de la API de HomeDB. Por defecto, el servicio "api" de su docker-compose
        public string HomeDbUrl { get; set; } = "http://api:8080";
    }
}
