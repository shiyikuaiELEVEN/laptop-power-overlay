using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LaptopPowerOverlay.Contracts;
using LibreHardwareMonitor.Hardware;

namespace LaptopPowerOverlay.SensorService
{
    internal sealed class SensorSampler : IDisposable
    {
        private readonly object computerLock = new object();
        private Computer? computer;
        private bool disposed;

        public event Action<HardwareSensorSnapshot>? SnapshotWritten;

        public void Initialize()
        {
            lock (computerLock)
            {
                if (computer != null || disposed)
                {
                    return;
                }

                Computer openedComputer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = false,
                    IsMotherboardEnabled = true,
                    IsBatteryEnabled = false,
                    IsControllerEnabled = true
                };
                openedComputer.Open();
                computer = openedComputer;
                UpdateHardware(openedComputer);
            }
        }

        public void Run(CancellationToken token)
        {
            try
            {
                SensorSnapshotFile.EnsureReadableByStandardUsers();
            }
            catch (Exception exception)
            {
                ServiceLog.Write("设置传感器目录权限失败", exception);
            }

            while (!token.IsCancellationRequested)
            {
                HardwareSensorSnapshot snapshot;
                try
                {
                    if (computer == null)
                    {
                        Initialize();
                    }

                    snapshot = Sample();
                }
                catch (Exception exception)
                {
                    ServiceLog.Write("采集硬件传感器失败", exception);
                    snapshot = new HardwareSensorSnapshot
                    {
                        SampledAtUtc = DateTime.UtcNow,
                        ActiveGpuSummary = "传感器读取失败",
                        ServiceStatus = exception.Message
                    };
                }

                try
                {
                    SensorSnapshotFile.Write(snapshot);
                    Action<HardwareSensorSnapshot>? handler = SnapshotWritten;
                    if (handler != null)
                    {
                        handler(snapshot);
                    }
                }
                catch (Exception exception)
                {
                    ServiceLog.Write("写入传感器快照失败", exception);
                }

                token.WaitHandle.WaitOne(1000);
            }
        }

        private HardwareSensorSnapshot Sample()
        {
            Computer activeComputer;
            lock (computerLock)
            {
                if (computer == null)
                {
                    throw new InvalidOperationException("硬件传感器尚未初始化");
                }

                activeComputer = computer;
            }

            UpdateHardware(activeComputer);
            IEnumerable<IHardware> hardwareItems = EnumerateHardware(activeComputer.Hardware).ToList();

            HardwareSensorSnapshot snapshot = new HardwareSensorSnapshot
            {
                SampledAtUtc = DateTime.UtcNow,
                CpuTemperatureC = FindCpuTemperature(hardwareItems),
                CpuLoadPercent = FindCpuLoad(hardwareItems),
                CpuPowerWatts = FindCpuPower(hardwareItems),
                Gpus = FindGpuReadings(hardwareItems),
                Fans = FindFans(hardwareItems)
            };
            snapshot.ActiveGpuSummary = BuildActiveGpuSummary(snapshot.Gpus);
            snapshot.ServiceStatus = "传感器服务正常";

            if (!snapshot.CpuTemperatureC.HasValue)
            {
                snapshot.CpuTemperatureC = ReadThermalZoneTemperature();
            }

            return snapshot;
        }

        private static void UpdateHardware(Computer target)
        {
            foreach (IHardware hardware in target.Hardware)
            {
                hardware.Update();
                foreach (IHardware subHardware in hardware.SubHardware)
                {
                    subHardware.Update();
                }
            }
        }

        private static double? FindCpuTemperature(IEnumerable<IHardware> hardwareItems)
        {
            foreach (IHardware hardware in hardwareItems.Where(
                item => item.HardwareType == HardwareType.Cpu))
            {
                double? value = FindPreferredTemperature(
                    hardware,
                    "CPU Package",
                    "Core Average",
                    "Core Max",
                    "Package");
                if (value.HasValue)
                {
                    return value;
                }
            }

            return null;
        }

        private static double? FindCpuLoad(IEnumerable<IHardware> hardwareItems)
        {
            foreach (IHardware hardware in hardwareItems.Where(
                item => item.HardwareType == HardwareType.Cpu))
            {
                ISensor? total = hardware.Sensors.FirstOrDefault(sensor =>
                    sensor.SensorType == SensorType.Load
                    && sensor.Value.HasValue
                    && string.Equals(sensor.Name, "CPU Total", StringComparison.OrdinalIgnoreCase));
                if (total != null && total.Value.HasValue)
                {
                    return ClampPercentage(total.Value.Value);
                }

                List<double> coreLoads = hardware.Sensors
                    .Where(sensor => sensor.SensorType == SensorType.Load
                        && sensor.Value.HasValue
                        && sensor.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0
                        && sensor.Name.IndexOf("Max", StringComparison.OrdinalIgnoreCase) < 0)
                    .Select(sensor => (double)sensor.Value!.Value)
                    .ToList();
                if (coreLoads.Count > 0)
                {
                    return ClampPercentage(coreLoads.Average());
                }
            }

            return null;
        }

        private static double? FindCpuPower(IEnumerable<IHardware> hardwareItems)
        {
            foreach (IHardware hardware in hardwareItems.Where(
                item => item.HardwareType == HardwareType.Cpu))
            {
                double? value = FindPreferredPower(
                    hardware,
                    "CPU Package",
                    "Package");
                if (value.HasValue)
                {
                    return value;
                }
            }

            return null;
        }

        private static List<GpuSensorReading> FindGpuReadings(IEnumerable<IHardware> hardwareItems)
        {
            List<GpuSensorReading> readings = new List<GpuSensorReading>();
            foreach (IHardware hardware in hardwareItems.Where(IsGpu))
            {
                bool isDiscrete = hardware.HardwareType == HardwareType.GpuNvidia
                    || (hardware.HardwareType == HardwareType.GpuAmd
                        && !LooksLikeIntegratedAmdGpu(hardware.Name));
                string kind = hardware.HardwareType == HardwareType.GpuNvidia
                    ? "NVIDIA 独显"
                    : hardware.HardwareType == HardwareType.GpuIntel
                        ? "Intel 核显"
                        : isDiscrete ? "AMD 独显" : "AMD 核显";

                readings.Add(new GpuSensorReading
                {
                    Name = hardware.Name,
                    Kind = kind,
                    IsDiscrete = isDiscrete,
                    TemperatureC = FindPreferredTemperature(
                        hardware,
                        "GPU Core",
                        "GPU Package"),
                    PowerWatts = FindPreferredPower(
                        hardware,
                        "GPU Package",
                        "GPU Power",
                        "Board Power"),
                    LoadPercent = FindGpuLoad(hardware)
                });
            }

            return readings;
        }

        private static double? FindGpuLoad(IHardware hardware)
        {
            List<double> engineLoads = hardware.Sensors
                .Where(sensor => sensor.SensorType == SensorType.Load
                    && sensor.Value.HasValue
                    && sensor.Name.StartsWith("D3D", StringComparison.OrdinalIgnoreCase))
                .Select(sensor => (double)sensor.Value!.Value)
                .ToList();
            if (engineLoads.Count > 0)
            {
                return ClampPercentage(engineLoads.Max());
            }

            ISensor? coreLoad = hardware.Sensors.FirstOrDefault(sensor =>
                sensor.SensorType == SensorType.Load
                && sensor.Value.HasValue
                && sensor.Name.IndexOf("GPU Core", StringComparison.OrdinalIgnoreCase) >= 0);
            return coreLoad != null && coreLoad.Value.HasValue
                ? ClampPercentage(coreLoad.Value.Value)
                : (double?)null;
        }

        private static string BuildActiveGpuSummary(List<GpuSensorReading> gpus)
        {
            GpuSensorReading? integrated = gpus
                .Where(gpu => !gpu.IsDiscrete)
                .OrderByDescending(gpu => gpu.LoadPercent ?? 0)
                .FirstOrDefault();
            GpuSensorReading? discrete = gpus
                .Where(gpu => gpu.IsDiscrete)
                .OrderByDescending(gpu => gpu.LoadPercent ?? 0)
                .FirstOrDefault();

            double integratedLoad = integrated?.LoadPercent ?? 0;
            double discreteLoad = discrete?.LoadPercent ?? 0;
            bool discreteActive = discrete != null && discreteLoad >= 5;
            bool integratedActive = integrated != null
                && (integratedLoad >= 5 || !discreteActive);

            if (discreteActive && integratedActive && integratedLoad >= 10)
            {
                return "核显 + 独显";
            }

            if (discreteActive)
            {
                return "独立显卡";
            }

            if (integrated != null)
            {
                return "核显";
            }

            if (discrete != null)
            {
                return "独立显卡";
            }

            return "未检测到显卡";
        }

        private static List<FanSensorReading> FindFans(IEnumerable<IHardware> hardwareItems)
        {
            List<FanSensorReading> fans = new List<FanSensorReading>();
            foreach (IHardware hardware in hardwareItems)
            {
                foreach (ISensor sensor in hardware.Sensors.Where(sensor =>
                    sensor.SensorType == SensorType.Fan
                    && sensor.Value.HasValue
                    && sensor.Value.Value > 0
                    && sensor.Value.Value < 100000))
                {
                    string label = sensor.Name;
                    if (label.IndexOf("Fan", StringComparison.OrdinalIgnoreCase) < 0
                        && !string.IsNullOrWhiteSpace(hardware.Name))
                    {
                        label = hardware.Name + " " + label;
                    }

                    if (!fans.Any(existing => string.Equals(
                        existing.Name,
                        label,
                        StringComparison.OrdinalIgnoreCase)))
                    {
                        fans.Add(new FanSensorReading
                        {
                            Name = label,
                            Rpm = sensor.Value!.Value
                        });
                    }
                }
            }

            List<FanSensorReading> lenovoFans = ReadLenovoFanSpeeds();
            if (lenovoFans.Count > 0)
            {
                return lenovoFans;
            }

            return fans;
        }

        private static List<FanSensorReading> ReadLenovoFanSpeeds()
        {
            List<FanSensorReading> fans = new List<FanSensorReading>();
            try
            {
                int cpuFan = ReadLenovoFeatureValue(0x04030001);
                int gpuFan = ReadLenovoFeatureValue(0x04030002);
                AddFanIfValid(fans, "CPU 风扇", cpuFan);
                AddFanIfValid(fans, "GPU 风扇", gpuFan);
                if (fans.Count > 0)
                {
                    return fans;
                }
            }
            catch
            {
                // Older Legion firmware exposes fan speed through LENOVO_FAN_METHOD.
            }

            try
            {
                int cpuFan = ReadLenovoFanMethodSpeed(0);
                int gpuFan = ReadLenovoFanMethodSpeed(1);
                AddFanIfValid(fans, "CPU 风扇", cpuFan);
                AddFanIfValid(fans, "GPU 风扇", gpuFan);
            }
            catch
            {
                // This model does not expose WMI fan speed.
            }

            return fans;
        }

        private static int ReadLenovoFeatureValue(int capabilityId)
        {
            using (System.Management.ManagementObjectSearcher searcher =
                new System.Management.ManagementObjectSearcher(
                    @"root\WMI",
                    "SELECT * FROM LENOVO_OTHER_METHOD"))
            using (System.Management.ManagementObjectCollection results = searcher.Get())
            {
                foreach (System.Management.ManagementObject item in results)
                {
                    try
                    {
                        using (System.Management.ManagementBaseObject input =
                            item.GetMethodParameters("GetFeatureValue"))
                        {
                            input["IDs"] = capabilityId;
                            using (System.Management.ManagementBaseObject output =
                                item.InvokeMethod("GetFeatureValue", input, null))
                            {
                                return Convert.ToInt32(output["Value"]);
                            }
                        }
                    }
                    finally
                    {
                        item.Dispose();
                    }
                }
            }

            return -1;
        }

        private static int ReadLenovoFanMethodSpeed(int fanId)
        {
            using (System.Management.ManagementObjectSearcher searcher =
                new System.Management.ManagementObjectSearcher(
                    @"root\WMI",
                    "SELECT * FROM LENOVO_FAN_METHOD"))
            using (System.Management.ManagementObjectCollection results = searcher.Get())
            {
                foreach (System.Management.ManagementObject item in results)
                {
                    try
                    {
                        using (System.Management.ManagementBaseObject input =
                            item.GetMethodParameters("Fan_GetCurrentFanSpeed"))
                        {
                            input["FanID"] = fanId;
                            using (System.Management.ManagementBaseObject output =
                                item.InvokeMethod("Fan_GetCurrentFanSpeed", input, null))
                            {
                                if (output == null)
                                {
                                    return -1;
                                }

                                return Convert.ToInt32(output["CurrentFanSpeed"]);
                            }
                        }
                    }
                    finally
                    {
                        item.Dispose();
                    }
                }
            }

            return -1;
        }

        private static void AddFanIfValid(List<FanSensorReading> fans, string name, int rpm)
        {
            if (rpm > 0 && rpm < 100000)
            {
                fans.Add(new FanSensorReading
                {
                    Name = name,
                    Rpm = rpm
                });
            }
        }

        private static Dictionary<string, double> ReadThermalZoneTemperatures()
        {
            Dictionary<string, double> temperatures = new Dictionary<string, double>();
            try
            {
                using (System.Management.ManagementObjectSearcher searcher =
                    new System.Management.ManagementObjectSearcher(
                        @"root\WMI",
                        "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                using (System.Management.ManagementObjectCollection results = searcher.Get())
                {
                    foreach (System.Management.ManagementObject item in results)
                    {
                        double raw;
                        try
                        {
                            raw = Convert.ToDouble(item["CurrentTemperature"]);
                        }
                        catch
                        {
                            continue;
                        }

                        double celsius = raw / 10d - 273.15d;
                        if (celsius >= 10 && celsius <= 120)
                        {
                            string name = Convert.ToString(item["InstanceName"]) ?? "Thermal Zone";
                            temperatures[name] = celsius;
                        }

                        item.Dispose();
                    }
                }
            }
            catch
            {
                // Thermal zones are an optional fallback.
            }

            return temperatures;
        }

        private static double? ReadThermalZoneTemperature()
        {
            Dictionary<string, double> temperatures = ReadThermalZoneTemperatures();
            if (temperatures.Count == 0)
            {
                return null;
            }

            return temperatures.Values.Average();
        }

        private static double? FindPreferredTemperature(IHardware hardware, params string[] names)
        {
            List<ISensor> sensors = hardware.Sensors
                .Where(sensor => sensor.SensorType == SensorType.Temperature
                    && sensor.Value.HasValue
                    && sensor.Value.Value >= 5
                    && sensor.Value.Value <= 125)
                .ToList();
            return FindPreferredSensorValue(sensors, names);
        }

        private static double? FindPreferredPower(IHardware hardware, params string[] names)
        {
            List<ISensor> sensors = hardware.Sensors
                .Where(sensor => sensor.SensorType == SensorType.Power
                    && sensor.Value.HasValue
                    && sensor.Value.Value > 0.05f
                    && sensor.Value.Value < 1000)
                .ToList();
            return FindPreferredSensorValue(sensors, names);
        }

        private static double? FindPreferredSensorValue(
            List<ISensor> sensors,
            params string[] preferredNames)
        {
            foreach (string preferredName in preferredNames)
            {
                ISensor? exact = sensors.FirstOrDefault(sensor =>
                    string.Equals(sensor.Name, preferredName, StringComparison.OrdinalIgnoreCase));
                if (exact != null && exact.Value.HasValue)
                {
                    return exact.Value.Value;
                }

                ISensor? partial = sensors.FirstOrDefault(sensor =>
                    sensor.Name.IndexOf(preferredName, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null && partial.Value.HasValue)
                {
                    return partial.Value.Value;
                }
            }

            return null;
        }

        private static bool IsGpu(IHardware hardware)
        {
            return hardware.HardwareType == HardwareType.GpuNvidia
                || hardware.HardwareType == HardwareType.GpuAmd
                || hardware.HardwareType == HardwareType.GpuIntel;
        }

        private static bool LooksLikeIntegratedAmdGpu(string name)
        {
            return name.IndexOf("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Radeon Graphics", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Vega", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Radeon 6", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Radeon 7", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Radeon 8", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static double ClampPercentage(double value)
        {
            return Math.Max(0, Math.Min(100, value));
        }

        private static IEnumerable<IHardware> EnumerateHardware(IEnumerable<IHardware> hardwareItems)
        {
            foreach (IHardware hardware in hardwareItems)
            {
                yield return hardware;
                foreach (IHardware subHardware in hardware.SubHardware)
                {
                    yield return subHardware;
                }
            }
        }

        public void Dispose()
        {
            lock (computerLock)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                try
                {
                    computer?.Close();
                }
                finally
                {
                    computer = null;
                }
            }
        }
    }
}
