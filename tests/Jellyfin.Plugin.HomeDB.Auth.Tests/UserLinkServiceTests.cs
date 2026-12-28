using Jellyfin.Plugin.HomeDB.Auth.Configuration;
using Jellyfin.Plugin.HomeDB.Auth.DTOs;
using Jellyfin.Plugin.HomeDB.Auth.Services;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests
{
    public sealed class UserLinkServiceTests
    {
        private static readonly HomeDbUserDto Ana = new HomeDbUserDto(5, "ana", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));

        private readonly PluginConfiguration _configuration = new PluginConfiguration();
        private int _saves;

        [Fact]
        public void Link_SavesTheLinkAndIgnoresTheName()
        {
            UserLinkService service = CreateService();
            Guid jellyfinUserId = Guid.NewGuid();

            service.Link(Ana, jellyfinUserId);

            Assert.Equal(1, _saves);
            Assert.True(service.IsLinked(jellyfinUserId));
            Assert.Equal(jellyfinUserId, service.FindJellyfinUserId(Ana with { Username = "bea" }));
            Assert.Null(service.FindJellyfinUserId(Ana with { Id = 6 }));
            Assert.Null(service.FindJellyfinUserId(Ana with { CreatedAt = Ana.CreatedAt.AddSeconds(1) }));
        }

        [Fact]
        public async Task Link_WhenManyUsersLinkAtOnce_KeepsAllLinks()
        {
            UserLinkService service = CreateService();

            await Task.WhenAll(Enumerable.Range(1, 200).Select(id => Task.Run(() => service.Link(Ana with { Id = id }, Guid.NewGuid()))));

            Assert.Equal(200, _configuration.UserLinks.Select(l => l.HomeDbUserId).Distinct().Count());
        }

        private UserLinkService CreateService()
        {
            return new UserLinkService(() => _configuration, () => _saves++);
        }
    }
}
