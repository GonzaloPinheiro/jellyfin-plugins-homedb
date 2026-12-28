using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.HomeDB.Auth.Controllers
{
    /// <summary>
    /// Endpoint del botón «Probar conexión» de la página de ajustes. Solo para administradores de Jellyfin.
    /// </summary>
    [ApiController]
    [Authorize(Policy = Policies.RequiresElevation)]
    [Route("HomeDbAuth")]
    public class ConnectionController : ControllerBase
    {
        //Variables y objetos globales
        private readonly IHomeDbClient _homeDbClient;

        //Constructores
        public ConnectionController(IHomeDbClient homeDbClient)
        {
            _homeDbClient = homeDbClient;
        }

        /// <summary>
        /// Prueba la dirección recibida, sin guardarla. Responde 200 aunque falle: el resultado va en el cuerpo.
        /// </summary>
        [HttpPost("TestConnection")]
        public async Task<ActionResult<TestConnectionResponseDto>> TestConnectionAsync([FromBody] TestConnectionRequestDto dto, CancellationToken cToken)
        {
            try
            {
                await _homeDbClient.TestConnectionAsync(dto.HomeDbUrl, cToken);
                return new TestConnectionResponseDto(true, "Conexión correcta con HomeDB.");
            }
            catch (HomeDbUnavailableException ex)
            {
                return new TestConnectionResponseDto(false, ex.Message);
            }
        }
    }
}
