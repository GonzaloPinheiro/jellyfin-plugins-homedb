using System.Net;
using Jellyfin.Plugin.HomeDB.Auth.Clients;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes
{
    //Cliente falso: guarda lo que recibe y responde lo que indique cada test
    public sealed class FakeHomeDbClient : IHomeDbClient
    {
        public Func<bool> OnVerify { get; set; } = () => true;

        public List<(string Username, IPAddress? DeviceIp)> Calls { get; } = new List<(string Username, IPAddress? DeviceIp)>();

        public Task<bool> VerifyCredentialsAsync(string username, string password, IPAddress? deviceIp, CancellationToken cToken)
        {
            Calls.Add((username, deviceIp));

            return Task.FromResult(OnVerify());
        }
    }
}
