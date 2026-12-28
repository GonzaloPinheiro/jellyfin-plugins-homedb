using Jellyfin.Data.Events;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Users;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes
{
    //Gestor de usuarios de Jellyfin en memoria. Solo implementa lo que usa el plugin
    public sealed class FakeUserManager : IUserManager
    {
        //Proveedor con el que Jellyfin crea las cuentas nuevas
        public const string DefaultProviderId = "Jellyfin.Server.Implementations.Users.DefaultAuthenticationProvider";

        public List<User> Users { get; } = new List<User>();

        public Exception? CreateError { get; set; }

        public Exception? UpdateError { get; set; }

        public User? GetUserByName(string name) => Users.SingleOrDefault(u => u.NormalizedUsername == name.ToUpperInvariant());

        public User? GetUserById(Guid id) => Users.SingleOrDefault(u => u.Id == id);

        //Como Jellyfin: el nombre es único sin distinguir mayúsculas
        public Task RenameUser(Guid userId, string oldName, string newName)
        {
            if (Users.Any(u => u.NormalizedUsername == newName.ToUpperInvariant() && u.Id != userId))
                throw new ArgumentException($"A user with the name '{newName}' already exists.");

            User user = Users.Single(u => u.Id == userId);
            user.Username = newName;
            user.NormalizedUsername = newName.ToUpperInvariant();

            return Task.CompletedTask;
        }

        public Task<User> CreateUserAsync(string name)
        {
            if (CreateError is not null)
                throw CreateError;

            User user = new User(name, DefaultProviderId, "reset");
            Users.Add(user);

            return Task.FromResult(user);
        }

        public Task UpdateUserAsync(User user) => UpdateError is null ? Task.CompletedTask : throw UpdateError;

        public Task DeleteUserAsync(Guid userId)
        {
            Users.RemoveAll(u => u.Id == userId);

            return Task.CompletedTask;
        }

        //--- No los usa el plugin ---

        public event EventHandler<GenericEventArgs<User>> OnUserUpdated { add { } remove { } }

        public IEnumerable<User> GetUsers() => throw new NotImplementedException();
        public IEnumerable<Guid> GetUsersIds() => throw new NotImplementedException();
        public Task InitializeAsync() => throw new NotImplementedException();
        public User? GetFirstUser() => throw new NotImplementedException();
        public Task ResetPassword(Guid userId) => throw new NotImplementedException();
        public Task ChangePassword(Guid userId, string newPassword) => throw new NotImplementedException();
        public UserDto GetUserDto(User user, string? remoteEndPoint = null) => throw new NotImplementedException();
        public Task<User?> AuthenticateUser(string username, string password, string remoteEndPoint, bool isUserSession) => throw new NotImplementedException();
        public Task<ForgotPasswordResult> StartForgotPasswordProcess(string enteredUsername, bool isInNetwork) => throw new NotImplementedException();
        public Task<PinRedeemResult> RedeemPasswordResetPin(string pin) => throw new NotImplementedException();
        public NameIdPair[] GetAuthenticationProviders() => throw new NotImplementedException();
        public NameIdPair[] GetPasswordResetProviders() => throw new NotImplementedException();
        public Task UpdateConfigurationAsync(Guid userId, UserConfiguration config) => throw new NotImplementedException();
        public Task UpdatePolicyAsync(Guid userId, UserPolicy policy) => throw new NotImplementedException();
        public Task ClearProfileImageAsync(User user) => throw new NotImplementedException();
    }
}
