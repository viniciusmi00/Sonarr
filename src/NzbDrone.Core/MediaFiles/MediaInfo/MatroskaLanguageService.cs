using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.MediaFiles.MediaInfo
{
    public interface IMatroskaLanguageService
    {
        Dictionary<int, string> GetAudioLanguageIetf(string filePath);
    }

    public class MatroskaLanguageService : IMatroskaLanguageService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public MatroskaLanguageService(
            IDiskProvider diskProvider,
            IConfigService configService,
            Logger logger)
        {
            _diskProvider = diskProvider;
            _configService = configService;
            _logger = logger;
        }

        private string ResolveMediaInfoPath()
        {
            var configuredPath = _configService.MediaInfoPath;

            if (configuredPath.IsNotNullOrWhiteSpace())
            {
                _logger.Debug("MediaInfo configured path: {0}", configuredPath);
                return configuredPath;
            }

            var pathVariable = Environment.GetEnvironmentVariable("PATH");

            _logger.Debug("Process PATH: {0}", pathVariable ?? "<null>");
            _logger.Debug("Process working directory: {0}", Environment.CurrentDirectory);

            if (pathVariable.IsNotNullOrWhiteSpace())
            {
                foreach (var folder in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    foreach (var name in OsInfo.IsWindows
                        ? new[] { "mediainfo.exe", "MediaInfo.exe" }
                        : new[] { "mediainfo", "MediaInfo" })
                    {
                        var candidate = Path.Combine(folder, name);

                        if (_diskProvider.FileExists(candidate))
                        {
                            _logger.Debug("MediaInfo resolved from PATH: {0}", candidate);
                            return candidate;
                        }
                    }
                }
            }

            var fallbackPaths = OsInfo.IsWindows
                ? new[]
                {
                    @"C:\Program Files\MediaInfo\MediaInfo.exe",
                    @"C:\Program Files (x86)\MediaInfo\MediaInfo.exe"
                }
                : new[]
                {
                    "/usr/local/bin/mediainfo",
                    "/usr/local/bin/MediaInfo",
                    "/opt/homebrew/bin/mediainfo",
                    "/opt/homebrew/bin/MediaInfo",
                    "/usr/bin/mediainfo",
                    "/usr/bin/MediaInfo",
                    "/usr/sbin/mediainfo",
                    "/usr/sbin/MediaInfo"
                };

            foreach (var fallback in fallbackPaths)
            {
                if (_diskProvider.FileExists(fallback))
                {
                    _logger.Debug("MediaInfo resolved from fallback: {0}", fallback);
                    return fallback;
                }
            }

            _logger.Warn("MediaInfo not found in PATH or fallback locations");
            return "mediainfo";
        }

        public Dictionary<int, string> GetAudioLanguageIetf(string filePath)
        {
            var result = new Dictionary<int, string>();

            if (!_configService.PreferMatroskaBcp47AudioLanguage)
            {
                return result;
            }

            if (!filePath.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase))
            {
                return result;
            }

            var mediaInfoPath = ResolveMediaInfoPath();

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = mediaInfoPath,
                    Arguments = $"--Output=JSON \"{filePath}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = Process.Start(startInfo);

                if (process == null)
                {
                    _logger.Warn("Unable to start MediaInfo for {0}", filePath);
                    return result;
                }

                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();

                if (error.IsNotNullOrWhiteSpace())
                {
                    _logger.Debug("MediaInfo stderr for {0}: {1}", filePath, error);
                }

                process.WaitForExit(10000);

                if (process.ExitCode != 0)
                {
                    _logger.Warn("MediaInfo exited with code {0} for {1}", process.ExitCode, filePath);
                    return result;
                }

                using var document = JsonDocument.Parse(output);
                var tracks = document.RootElement
                    .GetProperty("media")
                    .GetProperty("track")
                    .EnumerateArray();

                var audioIndex = 0;

                foreach (var track in tracks)
                {
                    if (track.GetProperty("@type").GetString() != "Audio")
                    {
                        continue;
                    }

                    string language = null;

                    if (track.TryGetProperty("Language_IETF", out var ietf))
                    {
                        language = ietf.GetString();
                    }

                    if (language.IsNullOrWhiteSpace() && track.TryGetProperty("Language", out var lang))
                    {
                        language = lang.GetString();
                    }

                    if (language.IsNotNullOrWhiteSpace())
                    {
                        result[audioIndex] = language;
                    }

                    audioIndex++;
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to read Matroska audio languages using MediaInfo for {0}", filePath);
            }

            return result;
        }
    }
}
