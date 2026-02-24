using System;
using System.Threading.Tasks;
using Amazon;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Newtonsoft.Json.Linq;

namespace DocumentProcessor.Web.Services
{
    public class SecretsService
    {
        private readonly IAmazonSecretsManager _sm;

        public SecretsService()
        {
            _sm = new AmazonSecretsManagerClient(RegionEndpoint.USEast1);
        }

        public async Task<string> GetSecretAsync(string secretName)
        {
            try
            {
                var response = await _sm.GetSecretValueAsync(new GetSecretValueRequest { SecretId = secretName });
                return response.SecretString;
            }
            catch (Exception)
            {
                throw new Exception("Secret not found: " + secretName);
            }
        }

        public async Task<string> GetSecretByDescriptionPrefixAsync(string prefix)
        {
            var list = await _sm.ListSecretsAsync(new ListSecretsRequest());
            foreach (var s in list.SecretList)
            {
                if (!string.IsNullOrEmpty(s.Description) && s.Description.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var response = await _sm.GetSecretValueAsync(new GetSecretValueRequest { SecretId = s.ARN });
                    return response.SecretString;
                }
            }
            throw new Exception("Secret not found: " + prefix);
        }

        public string GetFieldFromSecret(string secretJson, string fieldName)
        {
            var obj = JObject.Parse(secretJson);
            var token = obj[fieldName];
            if (token != null)
            {
                return token.ToString();
            }
            throw new Exception("Field not found: " + fieldName);
        }
    }
}
