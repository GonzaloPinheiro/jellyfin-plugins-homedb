using System.Net;
using System.Text.Json;
using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.Exceptions;
using Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests
{
    //Tests de HomeDbClient contra un HttpMessageHandler falso: no hace falta un HomeDB real.
    public sealed class HomeDbClientTests
    {
        private static readonly IPAddress DeviceIp = IPAddress.Parse("192.168.1.50");

        private readonly FakeHomeDbHandler _handler = new FakeHomeDbHandler();
        private readonly FakeLogger<HomeDbClient> _logger = new FakeLogger<HomeDbClient>();
        private readonly PluginConfiguration _configuration = new PluginConfiguration { HomeDbUrl = "http://api:8080" };

        //--- Login ---

        [Fact]
        public async Task VerifyCredentialsAsync_WhenLoginIsAccepted_ReturnsTrue()
        {
            bool result = await VerifyAsync();

            Assert.True(result);
            RecordedRequest login = _handler.Requests[0];
            Assert.Equal("http://api:8080/api/auth/login", login.Url);
            using JsonDocument body = JsonDocument.Parse(login.Body);
            Assert.Equal("ana", body.RootElement.GetProperty("username").GetString());
            Assert.Equal("secreto", body.RootElement.GetProperty("password").GetString());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenCredentialsAreWrong_ReturnsFalseAndDoesNotLogout()
        {
            _handler.OnLogin = () => FakeHomeDbHandler.Response(HttpStatusCode.Unauthorized);

            bool result = await VerifyAsync();

            Assert.False(result);
            Assert.Single(_handler.Requests);
        }

        [Theory]
        [InlineData(HttpStatusCode.TooManyRequests)]
        [InlineData(HttpStatusCode.BadRequest)]
        [InlineData(HttpStatusCode.InternalServerError)]
        [InlineData(HttpStatusCode.TemporaryRedirect)]
        [InlineData(HttpStatusCode.NoContent)]
        public async Task VerifyCredentialsAsync_WhenHomeDbCannotAnswer_Throws(HttpStatusCode statusCode)
        {
            _handler.OnLogin = () => FakeHomeDbHandler.Response(statusCode);

            HomeDbUnavailableException ex = await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());

            Assert.Contains(((int)statusCode).ToString(), ex.Message);
        }

        //Un 200 que no es de HomeDB no puede dejar entrar a nadie
        [Theory]
        [InlineData("")]
        [InlineData("<html></html>")]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("""{"result":true,"data":null}""")]
        [InlineData("""{"result":true,"data":{"accessToken":""}}""")]
        [InlineData("""{"result":false,"data":{"accessToken":"access-1"}}""")]
        public async Task VerifyCredentialsAsync_WhenBodyIsNotFromHomeDb_Throws(string body)
        {
            _handler.OnLogin = () => FakeHomeDbHandler.Response(HttpStatusCode.OK, body);

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenConnectionFails_Throws()
        {
            _handler.OnLogin = () => throw new HttpRequestException("Connection refused");

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenHomeDbTimesOut_Throws()
        {
            _handler.OnLogin = () => throw new TaskCanceledException();

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());
        }

        //--- Dirección e IP ---

        [Theory]
        [InlineData("")]
        [InlineData("api:8080")]
        [InlineData("ftp://api")]
        public async Task VerifyCredentialsAsync_WhenUrlIsInvalid_ThrowsWithoutCallingHomeDb(string url)
        {
            _configuration.HomeDbUrl = url;

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());

            Assert.Empty(_handler.Requests);
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenUrlEndsWithSlash_BuildsTheSamePath()
        {
            _configuration.HomeDbUrl = "http://api:8080/";

            await VerifyAsync();

            Assert.Equal("http://api:8080/api/auth/login", _handler.Requests[0].Url);
        }

        [Fact]
        public async Task VerifyCredentialsAsync_SendsTheDeviceIpInBothRequests()
        {
            await VerifyAsync();

            Assert.Equal(2, _handler.Requests.Count);
            Assert.All(_handler.Requests, r => Assert.Equal("192.168.1.50", r.ForwardedFor));
        }

        //--- Cierre de la sesión de HomeDB ---

        [Fact]
        public async Task VerifyCredentialsAsync_AfterLogin_ClosesTheHomeDbSession()
        {
            await VerifyAsync();

            RecordedRequest logout = _handler.Requests[1];
            Assert.Equal("http://api:8080/api/auth/logout", logout.Url);
            Assert.Equal("Bearer access-1", logout.Authorization);
            using JsonDocument body = JsonDocument.Parse(logout.Body);
            Assert.Equal("refresh-1", body.RootElement.GetProperty("refreshToken").GetString());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenLogoutFails_StillReturnsTrueAndLogsWarning()
        {
            _handler.OnLogout = () => FakeHomeDbHandler.Response(HttpStatusCode.InternalServerError);
            Assert.True(await VerifyAsync());

            _handler.OnLogout = () => throw new HttpRequestException("Connection refused");
            Assert.True(await VerifyAsync());

            Assert.Equal(2, _logger.Entries.Count(e => e.Level == LogLevel.Warning));
            Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("secreto") || e.Message.Contains("access-1") || e.Message.Contains("refresh-1"));
        }

        //--- Utilidades ---

        private Task<bool> VerifyAsync()
        {
            HomeDbClient client = new HomeDbClient(new HttpClient(_handler), () => _configuration, _logger);

            return client.VerifyCredentialsAsync("ana", "secreto", DeviceIp, CancellationToken.None);
        }
    }
}
