using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;

namespace Jellyfin.Plugin.HomeDB.Auth.Services
{
    /// <summary>
    /// Guarda en la configuración del plugin qué cuenta de Jellyfin es de cada persona de HomeDB.
    /// </summary>
    public class UserLinkService
    {
        //Variables y objetos globales
        private readonly Func<PluginConfiguration> _getConfiguration;
        private readonly Action _saveConfiguration;
        private readonly Lock _lock = new Lock();

        //Constructores
        public UserLinkService(Func<PluginConfiguration> getConfiguration, Action saveConfiguration)
        {
            _getConfiguration = getConfiguration;
            _saveConfiguration = saveConfiguration;
        }

        //Devuelve el id de la cuenta de Jellyfin de esa persona, o null si no tiene
        public Guid? FindJellyfinUserId(HomeDbUserDto homeDbUser)
        {
            return _getConfiguration().UserLinks.FirstOrDefault(l => IsSameUser(l, homeDbUser))?.JellyfinUserId;
        }

        //Indica si la cuenta de Jellyfin ya es de alguien
        public bool IsLinked(Guid jellyfinUserId)
        {
            return _getConfiguration().UserLinks.Any(l => l.JellyfinUserId == jellyfinUserId);
        }

        //Guarda el vínculo y descarta el anterior de esa persona, que puede apuntar a una cuenta ya borrada
        public void Link(HomeDbUserDto homeDbUser, Guid jellyfinUserId)
        {
            lock (_lock)
            {
                PluginConfiguration configuration = _getConfiguration();

                //Se crea una lista nueva en vez de cambiar la actual, que puede estar leyéndose en otro login
                configuration.UserLinks = configuration.UserLinks
                    .Where(l => !IsSameUser(l, homeDbUser))
                    .Append(new UserLink
                    {
                        HomeDbUserId = homeDbUser.Id,
                        HomeDbCreatedAt = homeDbUser.CreatedAt,
                        JellyfinUserId = jellyfinUserId
                    })
                    .ToList();

                _saveConfiguration();
            }
        }

        private static bool IsSameUser(UserLink link, HomeDbUserDto homeDbUser)
        {
            return link.HomeDbUserId == homeDbUser.Id && link.HomeDbCreatedAt == homeDbUser.CreatedAt;
        }
    }
}
