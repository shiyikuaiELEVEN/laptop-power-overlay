using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;

namespace LaptopPowerOverlay.Contracts
{
    public static class SensorSnapshotFile
    {
        public const string DirectoryName = "LaptopPowerOverlay";
        public const string FileName = "hardware-sensors.json";

        public static string DirectoryPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    DirectoryName);
            }
        }

        public static string FilePath
        {
            get
            {
                return Path.Combine(DirectoryPath, FileName);
            }
        }

        public static void EnsureReadableByStandardUsers()
        {
            Directory.CreateDirectory(DirectoryPath);
            DirectorySecurity security = Directory.GetAccessControl(DirectoryPath);
            SecurityIdentifier authenticatedUsers = new SecurityIdentifier(
                WellKnownSidType.AuthenticatedUserSid,
                null);
            FileSystemAccessRule readRule = new FileSystemAccessRule(
                authenticatedUsers,
                FileSystemRights.ReadAndExecute,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow);
            security.AddAccessRule(readRule);
            Directory.SetAccessControl(DirectoryPath, security);
        }

        public static void Write(HardwareSensorSnapshot snapshot)
        {
            Directory.CreateDirectory(DirectoryPath);
            string temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(
                    typeof(HardwareSensorSnapshot));
                using (FileStream stream = new FileStream(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    serializer.WriteObject(stream, snapshot);
                    stream.Flush(true);
                }

                if (File.Exists(FilePath))
                {
                    File.Replace(temporaryPath, FilePath, null, true);
                }
                else
                {
                    File.Move(temporaryPath, FilePath);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch
                {
                    // A later sample will replace this temporary file.
                }
            }
        }

        public static bool TryRead(TimeSpan maximumAge, out HardwareSensorSnapshot? snapshot)
        {
            snapshot = null;
            try
            {
                if (!File.Exists(FilePath))
                {
                    return false;
                }

                HardwareSensorSnapshot? parsed;
                using (FileStream stream = new FileStream(
                    FilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(
                        typeof(HardwareSensorSnapshot));
                    parsed = serializer.ReadObject(stream) as HardwareSensorSnapshot;
                }

                if (parsed == null)
                {
                    return false;
                }

                TimeSpan age = DateTime.UtcNow - parsed.SampledAtUtc;
                if (age < TimeSpan.FromSeconds(-5) || age > maximumAge)
                {
                    return false;
                }

                snapshot = parsed;
                return true;
            }
            catch
            {
                snapshot = null;
                return false;
            }
        }
    }
}
