using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.Providers;
using Jellyfin.Plugin.HomeDB.Auth.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.HomeDB.Auth
{
    /// <summary>
    /// Registra los servicios del plugin en Jellyfin. Jellyfin lo busca y lo ejecuta al arrancar.
    /// </summary>
    public class PluginServiceRegistrator : IPluginServiceRegistrator
    {
        public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
        {
            //Función para leer siempre los ajustes actuales: el plugin aún no está cargado cuando se ejecuta este método
            serviceCollection.AddSingleton<Func<PluginConfiguration>>(_ => () => Plugin.Instance!.Configuration);

            //El tiempo de espera es corto porque Jellyfin atiende de uno en uno los logins de cuentas que aún no existen
            serviceCollection.AddHttpClient<IHomeDbClient, HomeDbClient>(client => client.Timeout = TimeSpan.FromSeconds(5))
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    //El cliente es compartido: con cookies, HomeDB confundiría la sesión de un usuario con la de otro
                    UseCookies = false,
                    //Una redirección reenviaría la contraseña a otra dirección
                    AllowAutoRedirect = false,
                    //Renueva las conexiones por si HomeDB cambia de IP dentro de Docker
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
                });

            serviceCollection.AddSingleton<UserLinkService>(_ => new UserLinkService(
                () => Plugin.Instance!.Configuration,
                () => Plugin.Instance!.SaveConfiguration()));

            serviceCollection.AddSingleton<IAuthenticationProvider, HomeDbAuthProvider>();
        }
    }
}
