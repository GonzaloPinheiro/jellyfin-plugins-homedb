using System.Net;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;
using Jellyfin.Plugin.HomeDB.Auth.Providers;
using Jellyfin.Plugin.HomeDB.Auth.Services;
using Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests
{
    //Tests de HomeDbAuthProvider con el cliente de HomeDB y los usuarios de Jellyfin falsos.
    public sealed class HomeDbAuthProviderTests
    {
        private static readonly DateTime CreatedAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly FakeHomeDbClient _client = new FakeHomeDbClient();
        private readonly FakeUserManager _userManager = new FakeUserManager();
        private readonly PluginConfiguration _configuration = new PluginConfiguration();
        private readonly FakeLogger<HomeDbAuthProvider> _logger = new FakeLogger<HomeDbAuthProvider>();

        //--- Primer login ---

        [Fact]
        public async Task Authenticate_WhenAccountDoesNotExist_CreatesItWithTheHomeDbProviderAndLinksIt()
        {
            ProviderAuthenticationResult result = await CreateProvider().Authenticate("ana", "secreto", null);

            Assert.Equal("ana", result.Username);
            User user = Assert.Single(_userManager.Users);
            Assert.Equal("ana", user.Username);
            Assert.Equal(HomeDbAuthProvider.ProviderId, user.AuthenticationProviderId);
            UserLink link = Assert.Single(_configuration.UserLinks);
            Assert.Equal(5, link.HomeDbUserId);
            Assert.Equal(CreatedAt, link.HomeDbCreatedAt);
            Assert.Equal(user.Id, link.JellyfinUserId);
        }

        [Fact]
        public async Task Authenticate_WhenCredentialsAreWrong_ThrowsAndDoesNotCreateTheAccount()
        {
            _client.OnVerify = _ => null;

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "mal", null));

            Assert.Empty(_userManager.Users);
        }

        [Fact]
        public async Task Authenticate_WhenHomeDbIsUnavailable_DoesNotReportWrongCredentials()
        {
            _client.OnVerify = _ => throw new HomeDbUnavailableException("caído");

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => CreateProvider().Authenticate("ana", "secreto", null));

            Assert.Empty(_userManager.Users);
        }

        [Fact]
        public async Task Authenticate_WhenUsernameIsNotValidInJellyfin_ThrowsAndLogsTheReason()
        {
            _userManager.CreateError = new ArgumentException("Usernames can contain...");

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana#1", "secreto", null));

            Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("ana#1"));
        }

        //Una cuenta a medias se podría abrir con la contraseña vacía
        [Fact]
        public async Task Authenticate_WhenProviderCannotBeAssigned_DeletesTheNewAccount()
        {
            _userManager.UpdateError = new InvalidOperationException("base de datos bloqueada");

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateProvider().Authenticate("ana", "secreto", null));

            Assert.Empty(_userManager.Users);
            Assert.Empty(_configuration.UserLinks);
        }

        //--- Cuenta existente ---

        [Fact]
        public async Task Authenticate_WhenAccountExists_AsksHomeDbForTheStoredName()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);

            ProviderAuthenticationResult result = await CreateProvider().Authenticate("Ana", "secreto", user);

            Assert.Equal("ana", Assert.Single(_client.Calls).Username);
            Assert.Equal("ana", result.Username);
            Assert.Single(_userManager.Users);
        }

        [Fact]
        public async Task Authenticate_WhenAnotherLoginHasJustCreatedTheAccount_UsesIt()
        {
            AddUser("ana", HomeDbAuthProvider.ProviderId);

            //Jellyfin no la había encontrado al empezar: resolvedUser llega a null
            await CreateProvider().Authenticate("ana", "secreto", null);

            Assert.Single(_userManager.Users);
        }

        [Fact]
        public async Task Authenticate_WhenAccountUsesAnotherProvider_ThrowsWithoutCallingHomeDb()
        {
            AddUser("ana", FakeUserManager.DefaultProviderId);

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "secreto", null));

            Assert.Empty(_client.Calls);
        }

        //Cuentas creadas con la versión 1.0.0, que no guardaba vínculos
        [Fact]
        public async Task Authenticate_WhenAccountIsNotLinked_LinksIt()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);

            await CreateProvider().Authenticate("ana", "secreto", user);

            Assert.Equal(user.Id, Assert.Single(_configuration.UserLinks).JellyfinUserId);
        }

        [Fact]
        public async Task Authenticate_WhenLinkedAccountWasDeleted_CreatesAnotherAndReplacesTheLink()
        {
            AddLink(5, CreatedAt, Guid.NewGuid());

            await CreateProvider().Authenticate("ana", "secreto", null);

            User user = Assert.Single(_userManager.Users);
            Assert.Equal(user.Id, Assert.Single(_configuration.UserLinks).JellyfinUserId);
        }

        [Fact]
        public async Task Authenticate_WhenAdminHasChangedTheProviderOfTheLinkedAccount_Throws()
        {
            User user = AddUser("ana", FakeUserManager.DefaultProviderId);
            AddLink(5, CreatedAt, user.Id);

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("bea", "secreto", null));

            Assert.Equal("ana", user.Username);
        }

        //--- Cambios de nombre ---

        [Fact]
        public async Task Authenticate_WhenUserWasRenamedInHomeDb_RenamesTheSameAccount()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt, user.Id);

            ProviderAuthenticationResult result = await CreateProvider().Authenticate("bea", "secreto", null);

            Assert.Equal("bea", result.Username);
            Assert.Same(user, Assert.Single(_userManager.Users));
            Assert.Equal("bea", user.Username);
        }

        [Fact]
        public async Task Authenticate_WhenOnlyTheCaseChangedInHomeDb_TriesTheTypedNameAndRenames()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt, user.Id);
            _client.OnVerify = username => username == "Ana" ? new HomeDbUserDto(5, "Ana", CreatedAt) : null;

            await CreateProvider().Authenticate("Ana", "secreto", user);

            Assert.Equal(new[] { "ana", "Ana" }, _client.Calls.Select(c => c.Username));
            Assert.Equal("Ana", user.Username);
        }

        //Otra persona tiene ahora el nombre antiguo: no puede heredar la cuenta
        [Fact]
        public async Task Authenticate_WhenNameBelongsToAnotherLinkedUser_Throws()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt, user.Id);
            _client.OnVerify = username => new HomeDbUserDto(9, username, CreatedAt);

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "secreto", user));

            Assert.Equal(5, Assert.Single(_configuration.UserLinks).HomeDbUserId);
            Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("ana"));
        }

        //Tras restaurar un backup de HomeDB, el mismo id puede ser de otra persona
        [Fact]
        public async Task Authenticate_WhenIdIsReusedWithAnotherCreationDate_DoesNotInheritTheAccount()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt.AddDays(-1), user.Id);

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "secreto", user));
            await CreateProvider().Authenticate("luis", "secreto", null);

            Assert.Equal("ana", user.Username);
            Assert.Equal(2, _userManager.Users.Count);
        }

        [Fact]
        public async Task Authenticate_WhenNewNameIsTaken_ThrowsAndKeepsBothAccounts()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt, user.Id);
            User other = AddUser("bea", HomeDbAuthProvider.ProviderId);

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("bea", "secreto", other));

            Assert.Equal("ana", user.Username);
            Assert.Equal("bea", other.Username);
        }

        //Jellyfin encontró la cuenta de otra persona, que se ha renombrado mientras HomeDB respondía.
        //Si se aceptara, abriría la sesión de esa cuenta
        [Fact]
        public async Task Authenticate_WhenResolvedAccountIsRenamedDuringTheLogin_Throws()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);
            AddLink(5, CreatedAt, user.Id);
            _client.OnVerify = username =>
            {
                _userManager.RenameUser(user.Id, "ana", "bea");
                return new HomeDbUserDto(9, username, CreatedAt);
            };

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "secreto", user));
        }

        //--- Contraseñas ---

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public async Task Authenticate_WhenPasswordIsEmpty_ThrowsWithoutCallingHomeDb(string? password)
        {
            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", password!, null));

            Assert.Empty(_client.Calls);
        }

        [Fact]
        public async Task ChangePassword_IsRejected()
        {
            User user = AddUser("ana", HomeDbAuthProvider.ProviderId);

            await Assert.ThrowsAsync<MethodNotAllowedException>(() => CreateProvider().ChangePassword(user, "nueva"));
        }

        //--- IP del dispositivo ---

        [Fact]
        public async Task Authenticate_SendsTheDeviceIp()
        {
            await CreateProvider().Authenticate("ana", "secreto", null);

            Assert.Equal(IPAddress.Parse("192.168.1.50"), Assert.Single(_client.Calls).DeviceIp);
        }

        //--- Utilidades ---

        private User AddUser(string username, string providerId)
        {
            User user = new User(username, providerId, "reset");
            _userManager.Users.Add(user);

            return user;
        }

        private void AddLink(int homeDbUserId, DateTime homeDbCreatedAt, Guid jellyfinUserId)
        {
            _configuration.UserLinks.Add(new UserLink { HomeDbUserId = homeDbUserId, HomeDbCreatedAt = homeDbCreatedAt, JellyfinUserId = jellyfinUserId });
        }

        private HomeDbAuthProvider CreateProvider()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddSingleton<IUserManager>(_userManager);

            DefaultHttpContext httpContext = new DefaultHttpContext();
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.50");

            UserLinkService userLinkService = new UserLinkService(() => _configuration, () => { });

            return new HomeDbAuthProvider(_client, userLinkService, new HttpContextAccessor { HttpContext = httpContext }, services.BuildServiceProvider(), _logger);
        }
    }
}
