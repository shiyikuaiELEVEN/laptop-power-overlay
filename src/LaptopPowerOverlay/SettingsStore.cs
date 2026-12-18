using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LaptopPowerOverlay
{
    internal sealed class OverlaySettings
    {
        public double? Left { get; set; }

        public double? Top { get; set; }

        public bool IsExpanded { get; set; }

        public bool Topmost { get; set; } = true;

        public List<string>? MetricIds { get; set; }

        public int MetricMigrationVersion { get; set; }
    }

    internal sealed class SettingsStore
    {
        private readonly string settingsPath;

        public SettingsStore()
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LaptopPowerOverlay");
            settingsPath = Path.Combine(directory, "settings.ini");
        }

        public OverlaySettings Load()
        {
            OverlaySettings settings = new OverlaySettings();
            try
            {
                if (!File.Exists(settingsPath))
                {
                    return settings;
                }

                foreach (string line in File.ReadAllLines(settingsPath))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();
                    double number;
                    bool flag;

                    if (key == "left" && TryParseDouble(value, out number))
                    {
                        settings.Left = number;
                    }
                    else if (key == "top" && TryParseDouble(value, out number))
                    {
                        settings.Top = number;
                    }
                    else if (key == "expanded" && bool.TryParse(value, out flag))
                    {
                        settings.IsExpanded = flag;
                    }
                    else if (key == "topmost" && bool.TryParse(value, out flag))
                    {
                        settings.Topmost = flag;
                    }
                    else if (key == "metrics")
                    {
                        settings.MetricIds = value
                            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(item => item.Trim())
                            .Where(item => item.Length > 0)
                            .ToList();
                    }
                    else if (key == "metricMigration"
                        && int.TryParse(
                            value,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int migrationVersion))
                    {
                        settings.MetricMigrationVersion = migrationVersion;
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Write("读取设置失败", exception);
            }

            return settings;
        }

        public void Save(OverlaySettings settings)
        {
            try
            {
                string? directory = Path.GetDirectoryName(settingsPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string[] lines =
                {
                    "left=" + FormatDouble(settings.Left),
                    "top=" + FormatDouble(settings.Top),
                    "expanded=" + settings.IsExpanded.ToString().ToLowerInvariant(),
                    "topmost=" + settings.Topmost.ToString().ToLowerInvariant(),
                    "metrics=" + string.Join(
                        ",",
                        settings.MetricIds ?? new List<string>()),
                    "metricMigration=" + settings.MetricMigrationVersion.ToString(
                        CultureInfo.InvariantCulture)
                };
                File.WriteAllLines(settingsPath, lines);
            }
            catch (Exception exception)
            {
                Log.Write("保存设置失败", exception);
            }
        }

        private static bool TryParseDouble(string value, out double result)
        {
            return double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out result);
        }

        private static string FormatDouble(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.###", CultureInfo.InvariantCulture)
                : string.Empty;
        }
    }

    internal static class Log
    {
        private static readonly object SyncRoot = new object();

        public static void Write(string context, Exception exception)
        {
            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LaptopPowerOverlay");
                Directory.CreateDirectory(directory);
                string message = string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}{3}",
                    DateTime.Now,
                    context,
                    exception.Message,
                    Environment.NewLine);

                lock (SyncRoot)
                {
                    File.AppendAllText(Path.Combine(directory, "errors.log"), message);
                }
            }
            catch
            {
                // Diagnostics must never prevent the monitor from running.
            }
        }
    }
}
