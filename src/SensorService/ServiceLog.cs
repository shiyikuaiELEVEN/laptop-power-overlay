using System;
using System.Globalization;
using System.IO;
using LaptopPowerOverlay.Contracts;

namespace LaptopPowerOverlay.SensorService
{
    internal static class ServiceLog
    {
        private static readonly object SyncRoot = new object();

        public static void Write(string context, Exception exception)
        {
            try
            {
                Directory.CreateDirectory(SensorSnapshotFile.DirectoryPath);
                string line = string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}{3}",
                    DateTime.Now,
                    context,
                    exception.Message,
                    Environment.NewLine);
                lock (SyncRoot)
                {
                    File.AppendAllText(
                        Path.Combine(SensorSnapshotFile.DirectoryPath, "service-errors.log"),
                        line);
                }
            }
            catch
            {
                // Logging must never stop the service.
            }
        }
    }
}
