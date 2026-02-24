using System;
using System.Configuration;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DocumentProcessor.Web.Data;
using DocumentProcessor.Web.Services;

namespace DocumentProcessor.Web
{
    public class MvcApplication : HttpApplication
    {
        // Simple service container for the application
        public static string ConnectionString { get; private set; }
        public static DatabaseInfoService DbInfo { get; private set; }

        protected void Application_Start()
        {
            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);

            DbInfo = new DatabaseInfoService();

            // 1. Check for environment variable override (Docker / local dev)
            var envConn = Environment.GetEnvironmentVariable("DOCPROC_CONN");
            if (!string.IsNullOrWhiteSpace(envConn))
            {
                ConnectionString = envConn;
                DbInfo.DatabaseType = "SQL Server";
                DbInfo.SecretName = "Environment Variable";
                DbInfo.HostAddress = "sqlserver:1433";
            }
            else
            {
                // 2. Try to get connection string from AWS Secrets Manager (SQL Server only)
                try
                {
                    var secretsService = new SecretsService();

                    // Try to get SQL Server credentials from Secrets Manager
                    var secretJson = secretsService.GetSecretByDescriptionPrefixAsync("Password for RDS MSSQL used for MAM319.").Result;
                    if (!string.IsNullOrWhiteSpace(secretJson))
                    {
                        var username = secretsService.GetFieldFromSecret(secretJson, "username");
                        var password = secretsService.GetFieldFromSecret(secretJson, "password");
                        var host = secretsService.GetFieldFromSecret(secretJson, "host");
                        var port = secretsService.GetFieldFromSecret(secretJson, "port");
                        var dbname = secretsService.GetFieldFromSecret(secretJson, "dbname");
                        ConnectionString = "Server=" + host + "," + port + ";Database=" + dbname + ";User Id=" + username + ";Password=" + password + ";TrustServerCertificate=true;Encrypt=true";
                        DbInfo.DatabaseType = "SQL Server";
                        DbInfo.SecretName = "MAM319 RDS MSSQL";
                        DbInfo.HostAddress = host + ":" + port;
                    }
                    else
                    {
                        throw new Exception("Failed to retrieve database credentials from Secrets Manager");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Warning: Could not load connection string from AWS Secrets Manager: " + ex.Message);
                    System.Diagnostics.Debug.WriteLine("Falling back to Web.config connection string");
                    ConnectionString = ConfigurationManager.ConnectionStrings["DefaultConnection"].ConnectionString;
                    DbInfo.DatabaseType = "SQL Server (Local)";
                    DbInfo.SecretName = "Web.config";
                    DbInfo.HostAddress = "localhost";
                }
            }

            // Ensure database exists
            try
            {
                using (var db = new AppDbContext())
                {
                    db.Database.CreateIfNotExists();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Warning: Could not initialize database: " + ex.Message);
            }
        }
    }
}
