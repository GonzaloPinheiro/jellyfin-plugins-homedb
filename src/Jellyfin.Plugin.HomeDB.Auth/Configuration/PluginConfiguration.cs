using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.HomeDB.Auth.Configuration
{
    /// <summary>
    /// Ajustes del plugin. Jellyfin los guarda en un XML. Desde configPage.html solo se edita la dirección.
    /// </summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        //Dirección de la API de HomeDB. Por defecto, el servicio "api" de su docker-compose
        public string HomeDbUrl { get; set; } = "http://api:8080";

        //Qué cuenta de Jellyfin es de cada persona de HomeDB. Los gestiona UserLinkService
        public List<UserLink> UserLinks { get; set; } = new List<UserLink>();
    }
}
