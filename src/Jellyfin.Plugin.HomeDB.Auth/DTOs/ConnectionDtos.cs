namespace Jellyfin.Plugin.HomeDB.Auth.DTOs
{
    //Dirección de HomeDB que se quiere probar
    public class TestConnectionRequestDto
    {
        public string HomeDbUrl { get; set; } = string.Empty;
    }

    //Resultado de la prueba y el mensaje para la página de ajustes
    public record TestConnectionResponseDto(bool Success, string Message);
}
