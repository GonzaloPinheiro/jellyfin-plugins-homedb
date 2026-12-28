using System.Net;
using Jellyfin.Plugin.HomeDB.Auth.Clients;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes
{
    //Cliente falso: guarda lo que recibe y responde lo que indique cada test
    public sealed class FakeHomeDbClient : IHomeDbClient
    {
        public Func<string, HomeDbUserDto?> OnVerify { get; set; } = username => new HomeDbUserDto(5, username, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));

        public List<(string Username, IPAddress? DeviceIp)> Calls { get; } = new List<(string Username, IPAddress? DeviceIp)>();

        public Task<HomeDbUserDto?> VerifyCredentialsAsync(string username, string password, IPAddress? deviceIp, CancellationToken cToken)
        {
            Calls.Add((username, deviceIp));

            return Task.FromResult(OnVerify(username));
        }

        //No lo usa el proveedor
        public Task TestConnectionAsync(string homeDbUrl, CancellationToken cToken) => throw new NotImplementedException();
    }
}
