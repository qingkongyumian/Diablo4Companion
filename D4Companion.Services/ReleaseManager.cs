using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Messages;
using Microsoft.Extensions.Logging;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D4Companion.Services
{
    public partial class ReleaseManager : IReleaseManager
    {
        private readonly IHttpClientHandler _httpClientHandler;
        private readonly ILogger _logger;
        private readonly ISettingsManager _settingsManager;

        private List<Release> _releases = new List<Release>();
        private bool _updateAvailable = false;

        // Start of Constructors region

        #region Constructors

        public ReleaseManager(ILogger<ReleaseManager> logger, IHttpClientHandler httpClientHandler, ISettingsManager settingsManager)
        {
            // Init services
            _httpClientHandler = httpClientHandler;
            _logger = logger;
            _settingsManager = settingsManager;

            // Update release info
            Task.Factory.StartNew(() =>
            {
                UpdateAvailableReleases();
            });
        }

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Properties region

        #region Properties

        public List<Release> Releases { get => _releases; set => _releases = value; }
        public string Repository { get; } = "https://api.github.com/repos/qingkongyumian/Diablo4Companion/releases";
        public bool UpdateAvailable { get => _updateAvailable; set => _updateAvailable = value; }

        #endregion

        // Start of Event handlers region

        #region Event handlers

        #endregion

        // Start of Methods region

        #region Methods

        [GeneratedRegex(@"^(?:zh-cn-)?v?(\d+)\.(\d+)\.(\d+)(?:[-.](\d+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ReleaseTagVersionRegex();

        public static bool TryParseTagVersion(string? tag, out Version version)
        {
            version = new Version(0, 0, 0, 0);
            if (string.IsNullOrWhiteSpace(tag))
                return false;

            var match = ReleaseTagVersionRegex().Match(tag.Trim());
            if (!match.Success)
                return false;

            if (!int.TryParse(match.Groups[1].Value, out int major) ||
                !int.TryParse(match.Groups[2].Value, out int minor) ||
                !int.TryParse(match.Groups[3].Value, out int build))
            {
                return false;
            }

            int revision = 0;
            if (match.Groups[4].Success && !int.TryParse(match.Groups[4].Value, out revision))
                return false;

            version = new Version(major, minor, build, revision);
            return true;
        }

        public Release? GetLatestRelease(Version currentVersion)
        {
            var normalizedCurrent = new Version(
                Math.Max(0, currentVersion.Major),
                Math.Max(0, currentVersion.Minor),
                Math.Max(0, currentVersion.Build),
                Math.Max(0, currentVersion.Revision));

            Release? bestRelease = null;
            Version? bestVersion = null;

            foreach (var release in Releases)
            {
                if (release.Draft || release.Prerelease)
                    continue;

                if (!TryParseTagVersion(release.Version, out var parsed))
                    continue;

                if (parsed > normalizedCurrent && (bestVersion == null || parsed > bestVersion))
                {
                    bestVersion = parsed;
                    bestRelease = release;
                }
            }

            return bestRelease;
        }

        private async void UpdateAvailableReleases()
        {
            try
            {
                if (_settingsManager.Settings.CheckForUpdates) 
                {
                    _logger.LogInformation($"Updating release info from: {Repository}");

                    string json = await _httpClientHandler.GetRequest(Repository);
                    if (!string.IsNullOrWhiteSpace(json) && json.TrimStart().StartsWith("[", StringComparison.Ordinal))
                    {
                        Releases.Clear();
                        Releases = JsonSerializer.Deserialize<List<Release>>(json) ?? new List<Release>();
                    }
                    else
                    {
                        _logger.LogWarning($"Invalid response. uri: {Repository}");
                    }
                    WeakReferenceMessenger.Default.Send(new ReleaseInfoUpdatedMessage());
                }
                else
                {
                    _logger.LogInformation($"Check for updates disabled by user.");
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }
        }

        #endregion
    }
}
