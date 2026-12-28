namespace Jellyfin.Plugin.HomeDB.Auth.Exceptions
{
    /// <summary>
    /// HomeDB no ha podido comprobar las credenciales: no se sabe si son correctas o no.
    /// No hereda de AuthenticationException a propósito, para que Jellyfin no lo cuente como un intento fallido.
    /// </summary>
    public class HomeDbUnavailableException : Exception
    {
        public HomeDbUnavailableException(string message, Exception? innerException = null)
            : base(message, innerException) { }
    }
}
