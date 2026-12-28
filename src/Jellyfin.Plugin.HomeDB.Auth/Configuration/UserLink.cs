namespace Jellyfin.Plugin.HomeDB.Auth.Configuration
{
    /// <summary>
    /// Vínculo entre una persona de HomeDB y su cuenta de Jellyfin.
    /// </summary>
    public class UserLink
    {
        public int HomeDbUserId { get; set; }

        //Fecha de alta en HomeDB. Si se restaura un backup, los ids se pueden repetir: con la fecha nadie hereda la cuenta de otro
        public DateTime HomeDbCreatedAt { get; set; }

        public Guid JellyfinUserId { get; set; }
    }
}
