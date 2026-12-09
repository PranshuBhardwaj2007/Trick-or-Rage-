#nullable enable

using System;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace Diversion.Editor.Config
{
    /// <summary>
    /// Environment-specific configuration for Diversion.
    /// Loaded from config.prod.json or config.test.json based on DiversionSettings.
    /// </summary>
    public class DiversionConfig
    {
        private const string ConfigResourcePath = "Config/config";
        private const string ProdConfigSuffix = ".prod";
        private const string TestConfigSuffix = ".test";

        /// <summary>
        /// Default OAuth client ID for production environment.
        /// </summary>
        public const string DefaultClientId = "nmm65ta2r48pvj1lsjcmoeb7l";

        private static DiversionConfig? _instance;
        private static bool _useTestEnvironment;

        /// <summary>
        /// Core API base URL (e.g., "https://api.diversion.dev/v0").
        /// </summary>
        [JsonProperty("coreApiUrl")]
        public string CoreApiUrl { get; set; } = "";

        /// <summary>
        /// OAuth authentication URL (e.g., "https://auth.diversion.dev/oauth2/token").
        /// </summary>
        [JsonProperty("authUrl")]
        public string AuthUrl { get; set; } = "";

        /// <summary>
        /// OAuth client ID for the refresh token flow.
        /// </summary>
        [JsonProperty("clientId")]
        public string ClientId { get; set; } = "";

        /// <summary>
        /// Credentials folder name within ~/.diversion/ (e.g., "credentials").
        /// </summary>
        [JsonProperty("credentialsFolderName")]
        public string CredentialsFolderName { get; set; } = "credentials";

        /// <summary>
        /// Agent port file name within ~/.diversion/ (e.g., ".port").
        /// </summary>
        [JsonProperty("portFileName")]
        public string PortFileName { get; set; } = ".port";

        /// <summary>
        /// Diversion CLI binary name without extension (e.g., "dv").
        /// </summary>
        [JsonProperty("binaryName")]
        public string BinaryName { get; set; } = "dv";

        /// <summary>
        /// Gets the current configuration instance.
        /// Automatically loads prod or test config based on DiversionSettings.UseTestEnvironment.
        /// </summary>
        /// <remarks>
        /// Thread safety: This property is designed for Unity's single-threaded Editor model
        /// where all calls occur on the main thread. Unity APIs used here (DiversionSettings,
        /// Resources.Load) require main thread access. No additional synchronization is needed.
        /// </remarks>
        public static DiversionConfig Instance
        {
            get
            {
                var currentUseTest = DiversionSettings.instance.UseTestEnvironment;

                // Reload if environment changed or not yet loaded
                if (_instance == null || _useTestEnvironment != currentUseTest)
                {
                    _useTestEnvironment = currentUseTest;
                    _instance = Load(currentUseTest);
                }

                return _instance;
            }
        }

        /// <summary>
        /// Forces a reload of the configuration.
        /// </summary>
        public static void Reload()
        {
            _instance = null;
        }

        /// <summary>
        /// Loads the configuration for the specified environment.
        /// </summary>
        /// <param name="useTestEnvironment">True to load test config, false for production.</param>
        /// <returns>The loaded configuration.</returns>
        internal static DiversionConfig Load(bool useTestEnvironment)
        {
            var suffix = useTestEnvironment ? TestConfigSuffix : ProdConfigSuffix;
            var resourcePath = ConfigResourcePath + suffix;

            try
            {
                var textAsset = Resources.Load<TextAsset>(resourcePath);
                if (textAsset == null)
                {
                    DvLog.Error($"Failed to load config from Resources/{resourcePath}. Using defaults.");
                    return CreateDefault();
                }

                var config = JsonConvert.DeserializeObject<DiversionConfig>(textAsset.text);
                if (config == null)
                {
                    DvLog.Error($"Failed to parse config from Resources/{resourcePath}. Using defaults.");
                    return CreateDefault();
                }

                return config;
            }
            catch (Exception ex)
            {
                DvLog.Error($"Error loading config: {ex.Message}. Using defaults.");
                return CreateDefault();
            }
        }

        /// <summary>
        /// Creates a default configuration as fallback.
        /// Always returns production config - test environment requires the JSON file.
        /// </summary>
        private static DiversionConfig CreateDefault()
        {
            return new DiversionConfig
            {
                CoreApiUrl = "https://api.diversion.dev/v0",
                AuthUrl = "https://auth.diversion.dev/oauth2/token",
                ClientId = DefaultClientId,
                CredentialsFolderName = "credentials",
                PortFileName = ".port",
                BinaryName = "dv"
            };
        }
    }
}
