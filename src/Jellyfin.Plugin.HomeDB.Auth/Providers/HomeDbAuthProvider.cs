using System.Net;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeDB.Auth.Providers
{
    /// <summary>
    /// Proveedor de autenticación de Jellyfin que comprueba las credenciales en HomeDB.
    /// La primera vez que alguien entra, le crea la cuenta de Jellyfin.
    /// </summary>
    public class HomeDbAuthProvider : IAuthenticationProvider, IRequiresResolvedUser
    {
        //Con este identificador guarda Jellyfin qué proveedor usa cada cuenta
        public static readonly string ProviderId = typeof(HomeDbAuthProvider).FullName!;

        //Variables y objetos globales
        private readonly IHomeDbClient _homeDbClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<HomeDbAuthProvider> _logger;

        //Constructores
        public HomeDbAuthProvider(IHomeDbClient homeDbClient,
                                  IHttpContextAccessor httpContextAccessor,
                                  IServiceProvider serviceProvider,
                                  ILogger<HomeDbAuthProvider> logger)
        {
            _homeDbClient = homeDbClient;
            _httpContextAccessor = httpContextAccessor;
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        public string Name => "HomeDB";

        public bool IsEnabled => true;

        /// <summary>
        /// Jellyfin no llama a este método: usa el que recibe la cuenta, por implementar IRequiresResolvedUser.
        /// </summary>
        public Task<ProviderAuthenticationResult> Authenticate(string username, string password)
        {
            return Authenticate(username, password, null);
        }

        /// <summary>
        /// Comprueba las credenciales en HomeDB. Jellyfin rechaza el login si se lanza AuthenticationException.
        /// </summary>
        /// <param name="resolvedUser">Cuenta de Jellyfin con ese nombre, o null si no existe.</param>
        public async Task<ProviderAuthenticationResult> Authenticate(string username, string password, User? resolvedUser)
        {
            //HomeDB no admite contraseñas vacías: se evita la llamada
            if (string.IsNullOrEmpty(password))
                throw new AuthenticationException("La contraseña es obligatoria.");

            //IUserManager no se puede pedir en el constructor: depende de los proveedores y sería una dependencia circular
            IUserManager userManager = _serviceProvider.GetRequiredService<IUserManager>();

            //Se vuelve a buscar la cuenta por si la ha creado otro login simultáneo mientras este esperaba su turno
            User? user = resolvedUser ?? userManager.GetUserByName(username);
            if (user is not null && user.AuthenticationProviderId != ProviderId)
                throw new AuthenticationException("La cuenta no usa HomeDB para iniciar sesión.");

            //Jellyfin no distingue mayúsculas en los nombres y HomeDB sí. Con el nombre guardado,
            //"Ana" no puede entrar en la cuenta de "ana"
            string homeDbUsername = user?.Username ?? username;

            IPAddress? deviceIp = _httpContextAccessor.HttpContext?.GetNormalizedRemoteIP();
            HomeDbUserDto? homeDbUser = await _homeDbClient.VerifyCredentialsAsync(homeDbUsername, password, deviceIp, CancellationToken.None);
            if (homeDbUser is null)
                throw new AuthenticationException("Usuario o contraseña incorrectos.");

            if (user is null)
                await CreateUserAsync(userManager, homeDbUsername);

            return new ProviderAuthenticationResult { Username = homeDbUsername };
        }

        /// <summary>
        /// La contraseña es la de HomeDB y se cambia allí. También impide que un Admin la restablezca desde Jellyfin.
        /// </summary>
        public Task ChangePassword(User user, string newPassword)
        {
            throw new MethodNotAllowedException("La contraseña se cambia en HomeDB.");
        }

        //Crea la cuenta con los permisos por defecto de Jellyfin: ve todas las bibliotecas, no borra y no es Admin
        private async Task CreateUserAsync(IUserManager userManager, string username)
        {
            User user;
            try
            {
                user = await userManager.CreateUserAsync(username);
            }
            catch (ArgumentException ex)
            {
                //Jellyfin solo admite letras, números, espacios y - ' . _ @ +
                _logger.LogError(ex, "Jellyfin no admite el nombre de usuario {Username} de HomeDB.", username);
                throw new AuthenticationException("Jellyfin no admite este nombre de usuario.", ex);
            }

            //Jellyfin crea la cuenta sin contraseña y con su propio proveedor, así que dejaría entrar con la contraseña vacía.
            //Se le asigna HomeDB y, si no se puede, se borra
            try
            {
                user.AuthenticationProviderId = ProviderId;
                await userManager.UpdateUserAsync(user);
            }
            catch
            {
                await userManager.DeleteUserAsync(user.Id);
                throw;
            }

            _logger.LogInformation("Creada la cuenta de Jellyfin del usuario {Username} de HomeDB.", username);
        }
    }
}
