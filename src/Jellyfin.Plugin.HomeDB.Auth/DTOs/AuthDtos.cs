namespace Jellyfin.Plugin.HomeDB.Auth.DTOs
{
    //Cuerpo de POST api/auth/login
    public class LoginRequestDto
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    //Cuerpo de POST api/auth/logout
    public class LogoutRequestDto
    {
        public string RefreshToken { get; set; } = string.Empty;
    }

    //Respuesta estándar de HomeDB. Solo se declara lo que usa el plugin
    public record ApiResponseDto<T>(bool Result, T? Data);

    //Tokens que devuelve el login de HomeDB
    public record TokenResponseDto(string? AccessToken, string? RefreshToken);

    //Persona de HomeDB a la que pertenece un token (GET api/users/me)
    public record HomeDbUserDto(int Id, string Username, DateTime CreatedAt);
}
