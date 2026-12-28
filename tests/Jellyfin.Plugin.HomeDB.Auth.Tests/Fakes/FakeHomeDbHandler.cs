using System.Net;
using System.Text;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes
{
    //Petición que ha recibido el HomeDB falso
    public record RecordedRequest(string Url, string Body, string? Authorization, string? ForwardedFor);

    //HomeDB falso: guarda las peticiones y responde lo que indique cada test
    public sealed class FakeHomeDbHandler : HttpMessageHandler
    {
        public const string LoginOkBody = """
            {"result":true,"data":{"accessToken":"access-1","accessTokenExpiresAt":"2026-12-28T12:00:00Z","refreshToken":"refresh-1","refreshTokenExpiresAt":"2027-01-04T12:00:00Z"},"errorCode":null,"errorMessage":null}
            """;

        public List<RecordedRequest> Requests { get; } = new List<RecordedRequest>();

        public Func<HttpResponseMessage> OnLogin { get; set; } = () => Response(HttpStatusCode.OK, LoginOkBody);

        public Func<HttpResponseMessage> OnLogout { get; set; } = () => Response(HttpStatusCode.OK, """{"result":true}""");

        public static HttpResponseMessage Response(HttpStatusCode statusCode, string body = "")
        {
            return new HttpResponseMessage(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cToken)
        {
            string body = await request.Content!.ReadAsStringAsync(cToken);
            string? forwardedFor = request.Headers.TryGetValues("X-Forwarded-For", out IEnumerable<string>? values) ? values.Single() : null;
            Requests.Add(new RecordedRequest(request.RequestUri!.ToString(), body, request.Headers.Authorization?.ToString(), forwardedFor));

            return request.RequestUri.AbsolutePath.EndsWith("/login") ? OnLogin() : OnLogout();
        }
    }
}
