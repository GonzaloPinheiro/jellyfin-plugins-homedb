using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeDB.Auth.Clients
{
    /// <summary>
    /// Cliente de la API de HomeDB. Los tokens no salen de aquí: solo se usan para cerrar la sesión que abre el login.
    /// </summary>
    public class HomeDbClient : IHomeDbClient
    {
        private const string UnexpectedResponseMessage = "La respuesta no es la de HomeDB. Revisa la dirección en los ajustes del plugin.";

        //Variables y objetos globales
        private readonly HttpClient _httpClient;
        private readonly Func<PluginConfiguration> _getConfiguration;
        private readonly ILogger<HomeDbClient> _logger;

        //Constructores
        public HomeDbClient(HttpClient httpClient, Func<PluginConfiguration> getConfiguration, ILogger<HomeDbClient> logger)
        {
            _httpClient = httpClient;
            _getConfiguration = getConfiguration;
            _logger = logger;
        }

        public async Task<HomeDbUserDto?> VerifyCredentialsAsync(string username, string password, IPAddress? deviceIp, CancellationToken cToken)
        {
            TokenResponseDto? tokens = await LoginAsync(username, password, deviceIp, cToken);

            //HomeDB ha rechazado las credenciales
            if (tokens is null)
                return null;

            try
            {
                return await GetUserAsync(tokens, deviceIp, cToken);
            }
            finally
            {
                //La sesión de HomeDB solo servía para comprobar quién es: se cierra para no dejarla abierta
                await LogoutAsync(tokens, deviceIp, cToken);
            }
        }

        public async Task TestConnectionAsync(string homeDbUrl, CancellationToken cToken)
        {
            //Se pide un endpoint protegido sin sesión: no gasta intentos de login ni deja rastro en la auditoría.
            //No se usa /health porque Jellyfin responde lo mismo que HomeDB
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, BuildUri(homeDbUrl, "api/users/me"));
            using HttpResponseMessage response = await SendAsync(request, cToken);

            if (response.StatusCode == HttpStatusCode.BadRequest)
                throw new HomeDbUnavailableException(GetErrorMessage(response.StatusCode));

            //HomeDB rechaza la petición pidiendo un token
            bool isHomeDb = response.StatusCode == HttpStatusCode.Unauthorized
                && response.Headers.WwwAuthenticate.Any(h => h.Scheme == "Bearer");
            if (!isHomeDb)
                throw new HomeDbUnavailableException($"Hay un servidor en esa dirección, pero no parece HomeDB (ha respondido {(int)response.StatusCode}).");
        }

        //Devuelve los tokens de HomeDB, o null si las credenciales son incorrectas
        private async Task<TokenResponseDto?> LoginAsync(string username, string password, IPAddress? deviceIp, CancellationToken cToken)
        {
            LoginRequestDto dto = new LoginRequestDto { Username = username, Password = password };
            using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "api/auth/login", deviceIp);
            request.Content = JsonContent.Create(dto);

            ApiResponseDto<TokenResponseDto>? body = await SendAsync<TokenResponseDto>(request, cToken);
            if (body is null)
                return null;

            if (string.IsNullOrEmpty(body.Data?.AccessToken))
                throw new HomeDbUnavailableException(UnexpectedResponseMessage);

            return body.Data;
        }

        //Devuelve la persona a la que pertenecen los tokens
        private async Task<HomeDbUserDto> GetUserAsync(TokenResponseDto tokens, IPAddress? deviceIp, CancellationToken cToken)
        {
            using HttpRequestMessage request = CreateRequest(HttpMethod.Get, "api/users/me", deviceIp);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

            ApiResponseDto<HomeDbUserDto>? body = await SendAsync<HomeDbUserDto>(request, cToken);

            //Sin todos los datos no se puede saber qué cuenta de Jellyfin es la suya
            HomeDbUserDto? user = body?.Data;
            if (user is null || user.Id <= 0 || string.IsNullOrEmpty(user.Username) || user.CreatedAt == default)
                throw new HomeDbUnavailableException(UnexpectedResponseMessage);

            return user;
        }

        //Envía la petición y devuelve el contenido de la respuesta de HomeDB, o null si responde 401
        private async Task<ApiResponseDto<T>?> SendAsync<T>(HttpRequestMessage request, CancellationToken cToken)
        {
            using HttpResponseMessage response = await SendAsync(request, cToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return null;

            if (response.StatusCode != HttpStatusCode.OK)
                throw new HomeDbUnavailableException(GetErrorMessage(response.StatusCode));

            try
            {
                //Un 200 no basta: con la dirección mal puesta podría responder otra web
                ApiResponseDto<T>? body = await response.Content.ReadFromJsonAsync<ApiResponseDto<T>>(cToken);
                if (body is null || !body.Result)
                    throw new HomeDbUnavailableException(UnexpectedResponseMessage);

                return body;
            }
            catch (JsonException ex)
            {
                throw new HomeDbUnavailableException(UnexpectedResponseMessage, ex);
            }
        }

        //Envía la petición y traduce los fallos de conexión
        private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cToken)
        {
            try
            {
                return await _httpClient.SendAsync(request, cToken);
            }
            catch (HttpRequestException ex)
            {
                throw new HomeDbUnavailableException("No se ha podido conectar con HomeDB.", ex);
            }
            //HttpClient avisa así de que se ha agotado el tiempo de espera
            catch (TaskCanceledException ex) when (!cToken.IsCancellationRequested)
            {
                throw new HomeDbUnavailableException("HomeDB ha tardado demasiado en responder.", ex);
            }
        }

        //Si falla, solo se avisa: ya se sabe quién es y la sesión caduca sola en HomeDB
        private async Task LogoutAsync(TokenResponseDto tokens, IPAddress? deviceIp, CancellationToken cToken)
        {
            LogoutRequestDto dto = new LogoutRequestDto { RefreshToken = tokens.RefreshToken ?? string.Empty };
            using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "api/auth/logout", deviceIp);
            request.Content = JsonContent.Create(dto);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, cToken);

                if (!response.IsSuccessStatusCode)
                    _logger.LogWarning("No se ha podido cerrar la sesión en HomeDB: ha respondido {StatusCode}.", (int)response.StatusCode);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning(ex, "No se ha podido cerrar la sesión en HomeDB.");
            }
        }

        private HttpRequestMessage CreateRequest(HttpMethod method, string path, IPAddress? deviceIp)
        {
            //La dirección se lee en cada petición para que un cambio en los ajustes se aplique sin reiniciar
            HttpRequestMessage request = new HttpRequestMessage(method, BuildUri(_getConfiguration().HomeDbUrl, path));

            //Sin esta cabecera HomeDB vería a todos los usuarios con la IP de Jellyfin y compartirían el límite de intentos
            if (deviceIp is not null)
                request.Headers.Add("X-Forwarded-For", deviceIp.ToString());

            return request;
        }

        private static Uri BuildUri(string homeDbUrl, string path)
        {
            string url = $"{homeDbUrl.TrimEnd('/')}/{path}";
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new HomeDbUnavailableException("La dirección de HomeDB no es válida. Revísala en los ajustes del plugin.");

            return uri;
        }

        private static string GetErrorMessage(HttpStatusCode statusCode)
        {
            return statusCode switch
            {
                HttpStatusCode.TooManyRequests => "HomeDB ha rechazado el login por demasiados intentos seguidos (429).",
                HttpStatusCode.BadRequest => "HomeDB ha rechazado la petición (400). Comprueba que su host está en ALLOWED_HOSTS.",
                _ => $"HomeDB ha respondido {(int)statusCode}."
            };
        }
    }
}
