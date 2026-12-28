using System.Net;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Services;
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
    /// La primera vez que alguien entra, le crea la cuenta de Jellyfin y la vincula a su identificador de HomeDB.
    /// </summary>
    public class HomeDbAuthProvider : IAuthenticationProvider, IRequiresResolvedUser
    {
        //Con este identificador guarda Jellyfin qué proveedor usa cada cuenta
        public static readonly string ProviderId = typeof(HomeDbAuthProvider).FullName!;

        //Variables y objetos globales
        private readonly IHomeDbClient _homeDbClient;
        private readonly UserLinkService _userLinkService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<HomeDbAuthProvider> _logger;

        //Constructores
        public HomeDbAuthProvider(IHomeDbClient homeDbClient,
                                  UserLinkService userLinkService,
                                  IHttpContextAccessor httpContextAccessor,
                                  IServiceProvider serviceProvider,
                                  ILogger<HomeDbAuthProvider> logger)
        {
            _homeDbClient = homeDbClient;
            _userLinkService = userLinkService;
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

            HomeDbUserDto? homeDbUser = await VerifyCredentialsAsync(username, password, user);
            if (homeDbUser is null)
                throw new AuthenticationException("Usuario o contraseña incorrectos.");

            User account = await GetAccountAsync(userManager, homeDbUser);

            //Jellyfin abre la sesión de resolvedUser aunque aquí se elija otra cuenta. Solo puede pasar
            //si se ha renombrado durante este login: se rechaza para no entrar en una cuenta ajena
            if (resolvedUser is not null && resolvedUser.Id != account.Id)
                throw new AuthenticationException("La cuenta ha cambiado de nombre durante el inicio de sesión.");

            return new ProviderAuthenticationResult { Username = homeDbUser.Username };
        }

        /// <summary>
        /// La contraseña es la de HomeDB y se cambia allí. También impide que un Admin la restablezca desde Jellyfin.
        /// </summary>
        public Task ChangePassword(User user, string newPassword)
        {
            throw new MethodNotAllowedException("La contraseña se cambia en HomeDB.");
        }

        //Devuelve la persona de HomeDB, o null si las credenciales son incorrectas
        private async Task<HomeDbUserDto?> VerifyCredentialsAsync(string username, string password, User? user)
        {
            IPAddress? deviceIp = _httpContextAccessor.HttpContext?.GetNormalizedRemoteIP();

            //Jellyfin no distingue mayúsculas en los nombres y HomeDB sí: se pregunta por el nombre guardado
            string storedName = user?.Username ?? username;
            HomeDbUserDto? homeDbUser = await _homeDbClient.VerifyCredentialsAsync(storedName, password, deviceIp, CancellationToken.None);

            //Puede que en HomeDB haya cambiado solo las mayúsculas de su nombre: se prueba también con el tecleado
            if (homeDbUser is null && storedName != username)
                homeDbUser = await _homeDbClient.VerifyCredentialsAsync(username, password, deviceIp, CancellationToken.None);

            return homeDbUser;
        }

        //Devuelve la cuenta de Jellyfin de esa persona. La crea si no tiene y la renombra si ha cambiado de nombre en HomeDB
        private async Task<User> GetAccountAsync(IUserManager userManager, HomeDbUserDto homeDbUser)
        {
            Guid? linkedUserId = _userLinkService.FindJellyfinUserId(homeDbUser);
            User? linkedUser = linkedUserId is null ? null : userManager.GetUserById(linkedUserId.Value);

            if (linkedUser is not null)
            {
                //Un Admin ha decidido que esta cuenta entre de otra forma
                if (linkedUser.AuthenticationProviderId != ProviderId)
                    throw new AuthenticationException("La cuenta no usa HomeDB para iniciar sesión.");

                if (linkedUser.Username != homeDbUser.Username)
                    await RenameUserAsync(userManager, linkedUser, homeDbUser.Username);

                return linkedUser;
            }

            User? user = userManager.GetUserByName(homeDbUser.Username);

            if (user is null)
            {
                user = await CreateUserAsync(userManager, homeDbUser.Username);
            }
            else if (user.AuthenticationProviderId != ProviderId || _userLinkService.IsLinked(user.Id))
            {
                _logger.LogError("El usuario {Username} de HomeDB no puede entrar: la cuenta de Jellyfin con ese nombre es de otra persona.", homeDbUser.Username);
                throw new AuthenticationException("La cuenta de Jellyfin con ese nombre es de otra persona.");
            }

            //La cuenta es nueva, o es de la versión 1.0.0, que no guardaba vínculos
            _userLinkService.Link(homeDbUser, user.Id);

            return user;
        }

        private async Task RenameUserAsync(IUserManager userManager, User user, string newUsername)
        {
            try
            {
                await userManager.RenameUser(user.Id, user.Username, newUsername);
            }
            catch (ArgumentException ex)
            {
                //El nombre nuevo ya lo usa otra cuenta o tiene caracteres que Jellyfin no admite
                _logger.LogError(ex, "No se ha podido renombrar la cuenta de Jellyfin {OldUsername} a {NewUsername}.", user.Username, newUsername);
                throw new AuthenticationException("No se ha podido renombrar la cuenta de Jellyfin.", ex);
            }

            _logger.LogInformation("Renombrada la cuenta de Jellyfin {OldUsername} a {NewUsername}, su nombre en HomeDB.", user.Username, newUsername);
        }

        //Crea la cuenta con los permisos por defecto de Jellyfin: ve todas las bibliotecas, no puede borrar contenido y no es Admin
        private async Task<User> CreateUserAsync(IUserManager userManager, string username)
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

            return user;
        }
    }
}
