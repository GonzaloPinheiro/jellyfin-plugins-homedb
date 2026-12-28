using System.Net;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;
using Jellyfin.Plugin.HomeDB.Auth.Providers;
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
        private readonly FakeHomeDbClient _client = new FakeHomeDbClient();
        private readonly FakeUserManager _userManager = new FakeUserManager();
        private readonly FakeLogger<HomeDbAuthProvider> _logger = new FakeLogger<HomeDbAuthProvider>();

        //--- Primer login ---

        [Fact]
        public async Task Authenticate_WhenAccountDoesNotExist_CreatesItWithTheHomeDbProvider()
        {
            ProviderAuthenticationResult result = await CreateProvider().Authenticate("ana", "secreto", null);

            Assert.Equal("ana", result.Username);
            User user = Assert.Single(_userManager.Users);
            Assert.Equal("ana", user.Username);
            Assert.Equal(HomeDbAuthProvider.ProviderId, user.AuthenticationProviderId);
        }

        [Fact]
        public async Task Authenticate_WhenCredentialsAreWrong_ThrowsAndDoesNotCreateTheAccount()
        {
            _client.OnVerify = () => false;

            await Assert.ThrowsAsync<AuthenticationException>(() => CreateProvider().Authenticate("ana", "mal", null));

            Assert.Empty(_userManager.Users);
        }

        [Fact]
        public async Task Authenticate_WhenHomeDbIsUnavailable_DoesNotReportWrongCredentials()
        {
            _client.OnVerify = () => throw new HomeDbUnavailableException("caído");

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

        private HomeDbAuthProvider CreateProvider()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddSingleton<IUserManager>(_userManager);

            DefaultHttpContext httpContext = new DefaultHttpContext();
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.50");

            return new HomeDbAuthProvider(_client, new HttpContextAccessor { HttpContext = httpContext }, services.BuildServiceProvider(), _logger);
        }
    }
}
