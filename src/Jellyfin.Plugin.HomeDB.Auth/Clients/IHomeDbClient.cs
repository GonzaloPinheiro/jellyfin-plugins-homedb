using System.Net;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;

namespace Jellyfin.Plugin.HomeDB.Auth.Clients
{
    public interface IHomeDbClient
    {
        /// <summary>
        /// Comprueba en HomeDB un usuario y su contraseña.
        /// </summary>
        /// <param name="deviceIp">IP del dispositivo que inicia sesión, para la auditoría y el límite de intentos de HomeDB.</param>
        /// <returns>La persona de HomeDB a la que pertenecen, o null si HomeDB los rechaza.</returns>
        /// <exception cref="HomeDbUnavailableException">HomeDB no ha podido comprobarlos.</exception>
        Task<HomeDbUserDto?> VerifyCredentialsAsync(string username, string password, IPAddress? deviceIp, CancellationToken cToken);

        /// <summary>
        /// Comprueba que HomeDB responde en esa dirección. No envía credenciales ni usa la dirección guardada.
        /// </summary>
        /// <exception cref="HomeDbUnavailableException">No responde o no es HomeDB. El mensaje explica el motivo.</exception>
        Task TestConnectionAsync(string homeDbUrl, CancellationToken cToken);
    }
}
