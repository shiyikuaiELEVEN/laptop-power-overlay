using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LaptopPowerOverlay.Contracts;
using LibreHardwareMonitor.Hardware;
using Forms = System.Windows.Forms;

namespace LaptopPowerOverlay
{
    internal sealed class PowerMonitor : IDisposable
    {
        private readonly object lifecycleLock = new object();
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private Computer? computer;
        private PerformanceCounter? cpuEnergyCounter;
        private PerformanceCounter? batteryPowerCounter;
        private Task? worker;
        private bool disposed;

        public event Action<PowerSnapshot>? SnapshotUpdated;

        public void Start()
        {
            lock (lifecycleLock)
            {
                if (worker != null || disposed)
                {
                    return;
                }

                worker = Task.Run(() => Run(cancellation.Token));
            }
        }

        private void Run(CancellationToken token)
        {
            Initialize();

            while (!token.IsCancellationRequested)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                PowerSnapshot snapshot;
                try
                {
                    snapshot = Sample();
                }
                catch (Exception exception)
                {
                    Log.Write("采集功耗失败", exception);
                    snapshot = new PowerSnapshot
                    {
                        SampledAt = DateTime.Now,
                        StatusText = "传感器读取失败",
                        SourceText = "程序会继续自动重试",
                        Note = exception.Message
                    };
                }

                Action<PowerSnapshot>? handler = SnapshotUpdated;
                if (handler != null)
                {
                    handler(snapshot);
                }

                int remainingMilliseconds = 1000 - (int)stopwatch.ElapsedMilliseconds;
                if (remainingMilliseconds > 0)
                {
                    token.WaitHandle.WaitOne(remainingMilliseconds);
                }
            }
        }

        private void Initialize()
        {
            try
            {
                computer = new Computer
                {
                    IsCpuEnabled = false,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = false,
                    IsMotherboardEnabled = false,
                    IsBatteryEnabled = true,
                    IsControllerEnabled = false
                };
                computer.Open();
                UpdateHardware();
                UpdateHardware();
            }
            catch (Exception exception)
            {
                Log.Write("初始化 LibreHardwareMonitor 失败", exception);
                computer = null;
            }

            cpuEnergyCounter = TryCreateCounter(
                "Energy Meter",
                "Power",
                instance => instance.IndexOf("package", StringComparison.OrdinalIgnoreCase) >= 0
                    && instance.IndexOf("pkg", StringComparison.OrdinalIgnoreCase) >= 0);
            batteryPowerCounter = TryCreateCounter(
                "Power Meter",
                "Power",
                instance => instance.IndexOf("total", StringComparison.OrdinalIgnoreCase) < 0);
        }

        private static PerformanceCounter? TryCreateCounter(
            string categoryName,
            string counterName,
            Func<string, bool> instanceSelector)
        {
            try
            {
                PerformanceCounterCategory category = new PerformanceCounterCategory(categoryName);
                string selectedInstance = category.GetInstanceNames()
                    .FirstOrDefault(instanceSelector);
                if (selectedInstance == null)
                {
                    return null;
                }

                PerformanceCounter counter = new PerformanceCounter(
                    categoryName,
                    counterName,
                    selectedInstance,
                    true);
                counter.NextValue();
                return counter;
            }
            catch (Exception exception)
            {
                Log.Write("创建性能计数器失败: " + categoryName, exception);
                return null;
            }
        }

        private PowerSnapshot Sample()
        {
            UpdateHardware();

            HardwareSensorSnapshot? hardwareSensors;
            SensorSnapshotFile.TryRead(
                TimeSpan.FromSeconds(5),
                out hardwareSensors);

            double? cpuFromSensors = FindCpuPackagePower();
            double? cpuFromCounter = ReadCounter(cpuEnergyCounter, "CPU 封装功率");
            double? cpuFromService = hardwareSensors != null
                ? hardwareSensors.CpuPowerWatts
                : null;
            double? cpuWatts = FirstPositive(cpuFromCounter, cpuFromSensors, cpuFromService);

            HardwarePowerReading? gpuReading = FindGpuPower();
            double? gpuWatts = gpuReading != null ? gpuReading.Watts : null;
            bool gpuIsDiscrete = gpuReading != null && gpuReading.IsDiscrete;
            if ((!gpuWatts.HasValue || gpuWatts.Value <= 0.05)
                && hardwareSensors != null
                && hardwareSensors.Gpus.Count > 0)
            {
                GpuSensorReading? serviceGpu = hardwareSensors.Gpus
                    .Where(gpu => gpu.PowerWatts.HasValue && gpu.PowerWatts.Value > 0.05)
                    .OrderByDescending(gpu => gpu.IsDiscrete)
                    .ThenByDescending(gpu => gpu.PowerWatts)
                    .FirstOrDefault();
                if (serviceGpu != null)
                {
                    gpuWatts = serviceGpu.PowerWatts;
                    gpuIsDiscrete = serviceGpu.IsDiscrete;
                }
            }

            Forms.PowerStatus powerStatus = Forms.SystemInformation.PowerStatus;
            bool hasBattery = powerStatus.BatteryChargeStatus != Forms.BatteryChargeStatus.NoSystemBattery
                && powerStatus.BatteryChargeStatus != Forms.BatteryChargeStatus.Unknown;
            bool isOnBattery = powerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline;

            double? batteryPercent = null;
            if (hasBattery
                && !float.IsNaN(powerStatus.BatteryLifePercent)
                && powerStatus.BatteryLifePercent >= 0f
                && powerStatus.BatteryLifePercent <= 1f)
            {
                batteryPercent = Math.Round(powerStatus.BatteryLifePercent * 100d);
            }

            TimeSpan? estimatedBatteryRuntime = null;
            int remainingSeconds = powerStatus.BatteryLifeRemaining;
            if (isOnBattery
                && remainingSeconds > 0
                && remainingSeconds <= TimeSpan.FromDays(7).TotalSeconds)
            {
                estimatedBatteryRuntime = TimeSpan.FromSeconds(remainingSeconds);
            }

            double? batteryFromSensors = FindBatteryDischargePower();
            double? batteryFromCounter = ReadCounter(batteryPowerCounter, "电池功率计");
            double? batteryDischargeWatts = isOnBattery
                ? FirstPositive(batteryFromCounter, batteryFromSensors)
                : null;
            double? memoryLoadPercent = NativeMethods.GetPhysicalMemoryLoadPercentage();

            PowerSnapshot snapshot = new PowerSnapshot
            {
                SampledAt = DateTime.Now,
                HasBattery = hasBattery,
                IsOnBattery = isOnBattery,
                BatteryPercent = batteryPercent,
                CpuWatts = cpuWatts,
                GpuWatts = gpuWatts,
                GpuIsDiscrete = gpuIsDiscrete,
                BatteryDischargeWatts = batteryDischargeWatts,
                MemoryLoadPercent = memoryLoadPercent,
                EstimatedBatteryRuntime = estimatedBatteryRuntime,
                HardwareSensors = hardwareSensors,
                CpuName = FindHardwareName(HardwareType.Cpu, "处理器") ?? "处理器",
                GpuName = gpuReading != null
                    ? gpuReading.Name
                    : FindHardwareName(HardwareType.GpuNvidia, null)
                        ?? FindHardwareName(HardwareType.GpuAmd, null)
                        ?? FindHardwareName(HardwareType.GpuIntel, "显卡")
                        ?? "显卡"
            };

            if (isOnBattery && batteryDischargeWatts.HasValue)
            {
                snapshot.PrimaryKind = PrimaryPowerKind.BatteryRealtime;
                snapshot.TotalWatts = batteryDischargeWatts;
                snapshot.StatusText = "电池实时";
                snapshot.SourceText = "Windows 电池放电功率";
                snapshot.Note = estimatedBatteryRuntime.HasValue
                    ? "离电时由电池实时输出功率反映整机耗电；剩余时间来自 Windows 估计，会随负载变化。"
                    : "离电时由电池实时输出功率反映整机耗电；当前系统未提供剩余时间估计。";
                return snapshot;
            }

            List<double> includedParts = new List<double>();
            if (cpuWatts.HasValue)
            {
                includedParts.Add(cpuWatts.Value);
            }

            if (gpuWatts.HasValue && gpuIsDiscrete)
            {
                includedParts.Add(gpuWatts.Value);
            }

            if (includedParts.Count > 0)
            {
                snapshot.PrimaryKind = PrimaryPowerKind.ComponentEstimate;
                snapshot.TotalWatts = includedParts.Sum();
                snapshot.StatusText = "部件估算";
                snapshot.SourceText = includedParts.Count > 1
                    ? "CPU 封装 + 独立显卡"
                    : "CPU 封装功率";
                snapshot.Note = "插电时显示可读取的核心部件之和，不含屏幕、硬盘、风扇及充电损耗。";
            }
            else
            {
                snapshot.PrimaryKind = PrimaryPowerKind.Unavailable;
                snapshot.StatusText = "暂不可用";
                snapshot.SourceText = isOnBattery
                    ? "电池未报告放电功率"
                    : "当前没有可用的功率传感器";
            }

            return snapshot;
        }

        private void UpdateHardware()
        {
            if (computer == null)
            {
                return;
            }

            try
            {
                foreach (IHardware hardware in computer.Hardware)
                {
                    hardware.Update();
                    foreach (IHardware subHardware in hardware.SubHardware)
                    {
                        subHardware.Update();
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Write("更新硬件传感器失败", exception);
            }
        }

        private double? FindCpuPackagePower()
        {
            if (computer == null)
            {
                return null;
            }

            IEnumerable<IHardware> hardwareItems = EnumerateHardware(computer.Hardware);
            foreach (IHardware hardware in hardwareItems.Where(
                item => item.HardwareType == HardwareType.Cpu))
            {
                double? power = FindPreferredPower(
                    hardware,
                    "CPU Package",
                    "Package",
                    "CPU Platform");
                if (power.HasValue)
                {
                    return power;
                }
            }

            return null;
        }

        private HardwarePowerReading? FindGpuPower()
        {
            if (computer == null)
            {
                return null;
            }

            HardwarePowerReading? bestReading = null;
            IEnumerable<IHardware> hardwareItems = EnumerateHardware(computer.Hardware);
            foreach (IHardware hardware in hardwareItems.Where(IsGpu))
            {
                double? power = FindPreferredPower(
                    hardware,
                    "GPU Power",
                    "GPU Package",
                    "Board Power",
                    "PPT",
                    "Power");
                if (!power.HasValue)
                {
                    continue;
                }

                bool isDiscrete = hardware.HardwareType == HardwareType.GpuNvidia
                    || (hardware.HardwareType == HardwareType.GpuAmd
                        && !LooksLikeIntegratedAmdGpu(hardware.Name));
                HardwarePowerReading reading = new HardwarePowerReading(
                    hardware.Name,
                    power.Value,
                    isDiscrete);

                if (bestReading == null || reading.IsDiscrete && !bestReading.IsDiscrete)
                {
                    bestReading = reading;
                }
            }

            return bestReading;
        }

        private double? FindBatteryDischargePower()
        {
            if (computer == null)
            {
                return null;
            }

            IEnumerable<IHardware> hardwareItems = EnumerateHardware(computer.Hardware);
            foreach (IHardware hardware in hardwareItems.Where(
                item => item.HardwareType == HardwareType.Battery))
            {
                double? power = FindPreferredPower(
                    hardware,
                    "Discharge Rate",
                    "Battery Discharge Rate");
                if (power.HasValue)
                {
                    return power;
                }
            }

            return null;
        }

        private static double? FindPreferredPower(IHardware hardware, params string[] names)
        {
            List<ISensor> sensors = hardware.Sensors
                .Where(sensor => sensor.SensorType == SensorType.Power
                    && sensor.Value.HasValue
                    && sensor.Value.Value > 0.05f
                    && !float.IsInfinity(sensor.Value.Value))
                .ToList();

            foreach (string preferredName in names)
            {
                ISensor? exact = sensors.FirstOrDefault(
                    sensor => string.Equals(
                        sensor.Name,
                        preferredName,
                        StringComparison.OrdinalIgnoreCase));
                if (exact != null && exact.Value.HasValue)
                {
                    return exact.Value.Value;
                }

                ISensor? partial = sensors.FirstOrDefault(
                    sensor => sensor.Name.IndexOf(
                        preferredName,
                        StringComparison.OrdinalIgnoreCase) >= 0);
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

        private string? FindHardwareName(HardwareType hardwareType, string? fallback)
        {
            if (computer != null)
            {
                IHardware? hardware = EnumerateHardware(computer.Hardware)
                    .FirstOrDefault(item => item.HardwareType == hardwareType);
                if (hardware != null && !string.IsNullOrWhiteSpace(hardware.Name))
                {
                    return hardware.Name;
                }
            }

            return fallback;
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

        private static double? ReadCounter(PerformanceCounter? counter, string label)
        {
            if (counter == null)
            {
                return null;
            }

            try
            {
                // Windows Power/Energy Meter counters report milliwatts.
                float milliwatts = counter.NextValue();
                if (float.IsNaN(milliwatts)
                    || float.IsInfinity(milliwatts)
                    || milliwatts <= 0.05f
                    || milliwatts > 200000f)
                {
                    return null;
                }

                return milliwatts / 1000d;
            }
            catch (Exception exception)
            {
                Log.Write("读取性能计数器失败: " + label, exception);
                return null;
            }
        }

        private static double? FirstPositive(params double?[] candidates)
        {
            foreach (double? candidate in candidates)
            {
                if (candidate.HasValue
                    && !double.IsNaN(candidate.Value)
                    && !double.IsInfinity(candidate.Value)
                    && candidate.Value > 0.05)
                {
                    return candidate.Value;
                }
            }

            return null;
        }

        public void Dispose()
        {
            lock (lifecycleLock)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                cancellation.Cancel();
            }

            try
            {
                if (worker != null)
                {
                    worker.Wait(2000);
                }
            }
            catch
            {
                // The worker is being stopped as part of shutdown.
            }

            try
            {
                if (computer != null)
                {
                    computer.Close();
                }
            }
            catch (Exception exception)
            {
                Log.Write("关闭硬件传感器失败", exception);
            }

            cpuEnergyCounter?.Dispose();
            batteryPowerCounter?.Dispose();
            cancellation.Dispose();
        }

        private sealed class HardwarePowerReading
        {
            public HardwarePowerReading(string name, double watts, bool isDiscrete)
            {
                Name = name;
                Watts = watts;
                IsDiscrete = isDiscrete;
            }

            public string Name { get; }

            public double Watts { get; }

            public bool IsDiscrete { get; }
        }
    }
}
