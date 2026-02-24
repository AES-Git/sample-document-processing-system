namespace DocumentProcessor.Web.Services
{
    public class DatabaseInfoService
    {
        public string DatabaseType { get; set; }
        public string SecretName { get; set; }
        public string HostAddress { get; set; }

        public DatabaseInfoService()
        {
            DatabaseType = "Unknown";
            SecretName = "None";
            HostAddress = "Unknown";
        }
    }
}
