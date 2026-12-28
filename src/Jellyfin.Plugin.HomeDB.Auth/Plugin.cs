using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.HomeDB.Auth
{
    /// <summary>
    /// Punto de entrada del plugin. Jellyfin crea una única instancia al arrancar.
    /// </summary>
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        //Identificador del plugin en Jellyfin. No se debe cambiar nunca: Jellyfin lo trataría como otro plugin
        public static readonly Guid PluginId = new Guid("0301d0e8-ba85-43f9-98bb-df4356af04ee");

        //Constructores
        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
        }

        //Instancia cargada por Jellyfin. Da acceso a la configuración desde el resto de clases
        public static Plugin? Instance { get; private set; }

        public override string Name => "HomeDB Auth";

        public override Guid Id => PluginId;

        public override string Description => "Entra en Jellyfin con el usuario y la contraseña de HomeDB.";

        //La página de ajustes envía la configuración completa: se conservan los vínculos actuales
        //para no perder los que se hayan guardado mientras estaba abierta
        public override void UpdateConfiguration(BasePluginConfiguration configuration)
        {
            ((PluginConfiguration)configuration).UserLinks = Configuration.UserLinks;
            base.UpdateConfiguration(configuration);
        }

        //Página de configuración que Jellyfin muestra en su panel. Va incrustada en la DLL
        public IEnumerable<PluginPageInfo> GetPages()
        {
            return new List<PluginPageInfo>
            {
                new PluginPageInfo
                {
                    Name = Name,
                    EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html"
                }
            };
        }
    }
}
