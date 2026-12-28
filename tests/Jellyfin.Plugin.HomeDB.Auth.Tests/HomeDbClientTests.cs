using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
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
        public async Task VerifyCredentialsAsync_WhenLoginIsAccepted_ReturnsTheUser()
        {
            HomeDbUserDto? result = await VerifyAsync();

            Assert.Equal(new HomeDbUserDto(5, "ana", new DateTime(2026, 10, 1, 10, 20, 30, DateTimeKind.Utc).AddMicroseconds(603045)), result);
            RecordedRequest login = _handler.Requests[0];
            Assert.Equal("http://api:8080/api/auth/login", login.Url);
            using JsonDocument body = JsonDocument.Parse(login.Body);
            Assert.Equal("ana", body.RootElement.GetProperty("username").GetString());
            Assert.Equal("secreto", body.RootElement.GetProperty("password").GetString());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenCredentialsAreWrong_ReturnsNullAndDoesNothingElse()
        {
            _handler.OnLogin = () => FakeHomeDbHandler.Response(HttpStatusCode.Unauthorized);

            HomeDbUserDto? result = await VerifyAsync();

            Assert.Null(result);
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

        //--- Datos de la persona ---

        [Fact]
        public async Task VerifyCredentialsAsync_AsksForTheUserWithItsToken()
        {
            await VerifyAsync();

            RecordedRequest me = _handler.Requests[1];
            Assert.Equal("http://api:8080/api/users/me", me.Url);
            Assert.Equal("Bearer access-1", me.Authorization);
        }

        //Sin saber quién es no se puede entrar, pero la sesión de HomeDB se cierra igual
        [Theory]
        [InlineData(HttpStatusCode.Unauthorized, "")]
        [InlineData(HttpStatusCode.InternalServerError, "")]
        [InlineData(HttpStatusCode.OK, "<html></html>")]
        [InlineData(HttpStatusCode.OK, """{"result":true,"data":null}""")]
        [InlineData(HttpStatusCode.OK, """{"result":true,"data":{"username":"ana","createdAt":"2026-10-01T10:20:30Z"}}""")]
        [InlineData(HttpStatusCode.OK, """{"result":true,"data":{"id":5,"createdAt":"2026-10-01T10:20:30Z"}}""")]
        [InlineData(HttpStatusCode.OK, """{"result":true,"data":{"id":5,"username":"ana"}}""")]
        public async Task VerifyCredentialsAsync_WhenUserIsNotAvailable_ThrowsAndClosesTheSession(HttpStatusCode statusCode, string body)
        {
            _handler.OnUser = () => FakeHomeDbHandler.Response(statusCode, body);

            await Assert.ThrowsAsync<HomeDbUnavailableException>(() => VerifyAsync());

            Assert.EndsWith("/api/auth/logout", _handler.Requests[^1].Url);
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
        public async Task VerifyCredentialsAsync_SendsTheDeviceIpInEveryRequest()
        {
            await VerifyAsync();

            Assert.Equal(3, _handler.Requests.Count);
            Assert.All(_handler.Requests, r => Assert.Equal("192.168.1.50", r.ForwardedFor));
        }

        //--- Cierre de la sesión de HomeDB ---

        [Fact]
        public async Task VerifyCredentialsAsync_AfterLogin_ClosesTheHomeDbSession()
        {
            await VerifyAsync();

            RecordedRequest logout = _handler.Requests[2];
            Assert.Equal("http://api:8080/api/auth/logout", logout.Url);
            Assert.Equal("Bearer access-1", logout.Authorization);
            using JsonDocument body = JsonDocument.Parse(logout.Body);
            Assert.Equal("refresh-1", body.RootElement.GetProperty("refreshToken").GetString());
        }

        [Fact]
        public async Task VerifyCredentialsAsync_WhenLogoutFails_StillReturnsTheUserAndLogsWarning()
        {
            _handler.OnLogout = () => FakeHomeDbHandler.Response(HttpStatusCode.InternalServerError);
            Assert.NotNull(await VerifyAsync());

            _handler.OnLogout = () => throw new HttpRequestException("Connection refused");
            Assert.NotNull(await VerifyAsync());

            Assert.Equal(2, _logger.Entries.Count(e => e.Level == LogLevel.Warning));
            Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("secreto") || e.Message.Contains("access-1") || e.Message.Contains("refresh-1"));
        }

        //--- Probar conexión ---

        [Fact]
        public async Task TestConnectionAsync_WhenHomeDbAnswers_UsesTheGivenUrlWithoutCredentials()
        {
            _handler.OnUser = () => Unauthorized("Bearer");

            await CreateClient().TestConnectionAsync("http://otro:9000/", CancellationToken.None);

            RecordedRequest request = Assert.Single(_handler.Requests);
            Assert.Equal("http://otro:9000/api/users/me", request.Url);
            Assert.Null(request.Authorization);
            Assert.Empty(request.Body);
        }

        [Fact]
        public async Task TestConnectionAsync_WhenHostIsNotAllowed_SaysIt()
        {
            _handler.OnUser = () => FakeHomeDbHandler.Response(HttpStatusCode.BadRequest);

            Assert.Contains("ALLOWED_HOSTS", await GetTestErrorAsync("http://api:8080"));
        }

        [Fact]
        public async Task TestConnectionAsync_WhenAnotherServerAnswers_SaysItIsNotHomeDb()
        {
            _handler.OnUser = () => FakeHomeDbHandler.Response(HttpStatusCode.OK, "<html></html>");
            Assert.Contains("no parece HomeDB", await GetTestErrorAsync("http://api:8080"));

            _handler.OnUser = () => Unauthorized("Basic");
            Assert.Contains("no parece HomeDB", await GetTestErrorAsync("http://api:8080"));
        }

        [Fact]
        public async Task TestConnectionAsync_WhenThereIsNoConnection_SaysTheReason()
        {
            _handler.OnUser = () => throw new HttpRequestException("Connection refused");
            Assert.Contains("No se ha podido conectar", await GetTestErrorAsync("http://api:8080"));

            _handler.OnUser = () => throw new TaskCanceledException();
            Assert.Contains("demasiado", await GetTestErrorAsync("http://api:8080"));

            Assert.Contains("no es válida", await GetTestErrorAsync("api:8080"));
        }

        //--- Utilidades ---

        private static HttpResponseMessage Unauthorized(string scheme)
        {
            HttpResponseMessage response = FakeHomeDbHandler.Response(HttpStatusCode.Unauthorized);
            response.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue(scheme));

            return response;
        }

        private async Task<string> GetTestErrorAsync(string homeDbUrl)
        {
            HomeDbUnavailableException ex = await Assert.ThrowsAsync<HomeDbUnavailableException>(
                () => CreateClient().TestConnectionAsync(homeDbUrl, CancellationToken.None));

            return ex.Message;
        }

        private HomeDbClient CreateClient()
        {
            return new HomeDbClient(new HttpClient(_handler), () => _configuration, _logger);
        }

        private Task<HomeDbUserDto?> VerifyAsync()
        {
            return CreateClient().VerifyCredentialsAsync("ana", "secreto", DeviceIp, CancellationToken.None);
        }
    }
}
