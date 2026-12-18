using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LaptopPowerOverlay.Contracts;

namespace LaptopPowerOverlay
{
    internal sealed class MetricOption
    {
        public MetricOption(string id, string label, string category)
        {
            Id = id;
            Label = label;
            Category = category;
        }

        public string Id { get; }

        public string Label { get; }

        public string Category { get; }

        public string DisplayText
        {
            get
            {
                return Category + " · " + Label;
            }
        }
    }

    internal sealed class MetricDisplay
    {
        public MetricDisplay(string label, string value, string? toolTip)
        {
            Label = label;
            Value = value;
            ToolTip = toolTip;
        }

        public string Label { get; }

        public string Value { get; }

        public string? ToolTip { get; }
    }

    internal static class MetricCatalog
    {
        private static readonly MetricOption[] Options =
        {
            new MetricOption("cpuTemp", "CPU 温度", "处理器"),
            new MetricOption("cpuLoad", "CPU 占用", "处理器"),
            new MetricOption("cpuPower", "CPU 功耗", "处理器"),
            new MetricOption("memoryLoad", "内存占用", "系统"),
            new MetricOption("activeGpu", "当前工作显卡", "显卡"),
            new MetricOption("discreteGpuTemp", "独显温度", "显卡"),
            new MetricOption("discreteGpuLoad", "独显负载", "显卡"),
            new MetricOption("discreteGpuPower", "独显功耗", "显卡"),
            new MetricOption("integratedGpuTemp", "核显温度", "显卡"),
            new MetricOption("integratedGpuLoad", "核显负载", "显卡"),
            new MetricOption("integratedGpuPower", "核显功耗", "显卡"),
            new MetricOption("cpuFan", "CPU 风扇", "散热"),
            new MetricOption("gpuFan", "GPU 风扇", "散热"),
            new MetricOption("totalPower", "整机功率", "供电"),
            new MetricOption("batteryPercent", "电池电量", "供电"),
            new MetricOption("batteryRuntime", "预计续航", "供电")
        };

        private static readonly string[] DefaultIds =
        {
            "cpuTemp",
            "memoryLoad",
            "discreteGpuTemp",
            "activeGpu",
            "totalPower",
            "batteryRuntime"
        };

        private static readonly string[] PreviousDefaultIds =
        {
            "cpuTemp",
            "discreteGpuTemp",
            "activeGpu",
            "totalPower",
            "batteryRuntime"
        };

        public static IReadOnlyList<MetricOption> All
        {
            get
            {
                return Options;
            }
        }

        public static List<string> AddMemoryMetricForMigration(IEnumerable<string> metricIds)
        {
            List<string> migrated = metricIds.ToList();
            if (migrated.Contains("memoryLoad", StringComparer.OrdinalIgnoreCase))
            {
                return migrated;
            }

            int insertIndex = 0;
            for (int index = 0; index < migrated.Count; index++)
            {
                if (migrated[index].StartsWith("cpu", StringComparison.OrdinalIgnoreCase))
                {
                    insertIndex = index + 1;
                }
            }

            migrated.Insert(insertIndex, "memoryLoad");
            return migrated;
        }

        public static List<string> Normalize(IEnumerable<string>? requestedIds)
        {
            List<string>? requestedList = requestedIds?.ToList();
            bool isPreviousDefault = requestedList != null
                && requestedList.SequenceEqual(
                    PreviousDefaultIds,
                    StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> source = requestedList != null ? requestedList : DefaultIds;
            List<string> normalized = new List<string>();
            foreach (string requestedId in source)
            {
                MetricOption? option = Options.FirstOrDefault(item =>
                    string.Equals(item.Id, requestedId, StringComparison.OrdinalIgnoreCase));
                if (option != null
                    && !normalized.Contains(option.Id, StringComparer.OrdinalIgnoreCase))
                {
                    normalized.Add(option.Id);
                }
            }

            if (isPreviousDefault
                && !normalized.Contains("memoryLoad", StringComparer.OrdinalIgnoreCase))
            {
                int insertIndex = normalized.FindIndex(id =>
                    string.Equals(id, "cpuTemp", StringComparison.OrdinalIgnoreCase));
                normalized.Insert(insertIndex >= 0 ? insertIndex + 1 : 0, "memoryLoad");
            }

            if (normalized.Count == 0)
            {
                normalized.AddRange(DefaultIds);
            }

            return normalized;
        }

        public static IReadOnlyList<string> GetPreset(string presetName)
        {
            switch (presetName)
            {
                case "推荐":
                    return DefaultIds.ToList();
                case "极简":
                    return new[]
                    {
                        "totalPower",
                        "batteryRuntime",
                        "cpuTemp",
                        "activeGpu"
                    };
                case "游戏":
                    return new[]
                    {
                        "cpuTemp",
                        "cpuLoad",
                        "memoryLoad",
                        "activeGpu",
                        "discreteGpuTemp",
                        "discreteGpuLoad",
                        "discreteGpuPower",
                        "totalPower",
                        "cpuFan",
                        "gpuFan"
                    };
                case "散热":
                    return new[]
                    {
                        "cpuTemp",
                        "cpuLoad",
                        "discreteGpuTemp",
                        "cpuFan",
                        "gpuFan"
                    };
                case "续航":
                    return new[]
                    {
                        "totalPower",
                        "batteryPercent",
                        "batteryRuntime",
                        "cpuLoad",
                        "activeGpu"
                    };
                case "完整":
                    return Options.Select(option => option.Id).ToList();
                default:
                    return DefaultIds.ToList();
            }
        }

        public static MetricDisplay Resolve(string metricId, PowerSnapshot snapshot)
        {
            HardwareSensorSnapshot? hardware = snapshot.HardwareSensors;
            switch (metricId)
            {
                case "cpuTemp":
                    return Display(
                        "CPU 温度",
                        FormatTemperature(hardware?.CpuTemperatureC),
                        hardware == null ? "需要安装并运行传感器服务" : "CPU 封装温度");
                case "cpuLoad":
                    return Display(
                        "CPU 占用",
                        FormatPercentage(hardware?.CpuLoadPercent),
                        "处理器总占用率");
                case "cpuPower":
                    return Display(
                        "CPU 功耗",
                        FormatWatts(snapshot.CpuWatts),
                        snapshot.CpuName);
                case "memoryLoad":
                    return Display(
                        "内存占用",
                        FormatPercentage(snapshot.MemoryLoadPercent),
                        "Windows 物理内存使用百分比");
                case "activeGpu":
                    return Display(
                        "当前工作显卡",
                        FormatActiveGpu(hardware),
                        "根据实时渲染引擎负载自动判断");
                case "discreteGpuTemp":
                    return Display(
                        "独显温度",
                        FormatGpu(hardware, true, GpuMetric.Temperature),
                        GetGpuName(hardware, true));
                case "discreteGpuLoad":
                    return Display(
                        "独显负载",
                        FormatGpu(hardware, true, GpuMetric.Load),
                        GetGpuName(hardware, true));
                case "discreteGpuPower":
                    return Display(
                        "独显功耗",
                        FormatGpu(hardware, true, GpuMetric.Power),
                        GetGpuName(hardware, true));
                case "integratedGpuTemp":
                    return Display(
                        "核显温度",
                        FormatGpu(hardware, false, GpuMetric.Temperature),
                        GetGpuName(hardware, false));
                case "integratedGpuLoad":
                    return Display(
                        "核显负载",
                        FormatGpu(hardware, false, GpuMetric.Load),
                        GetGpuName(hardware, false));
                case "integratedGpuPower":
                    return Display(
                        "核显功耗",
                        FormatGpu(hardware, false, GpuMetric.Power),
                        GetGpuName(hardware, false));
                case "cpuFan":
                    return Display(
                        "CPU 风扇",
                        FormatFan(hardware, "CPU"),
                        "CPU 风扇实时转速");
                case "gpuFan":
                    return Display(
                        "GPU 风扇",
                        FormatFan(hardware, "GPU"),
                        "GPU 风扇实时转速");
                case "totalPower":
                    return Display(
                        "整机功率",
                        FormatWatts(snapshot.TotalWatts),
                        snapshot.SourceText);
                case "batteryPercent":
                    return Display(
                        "电池电量",
                        snapshot.BatteryPercent.HasValue
                            ? snapshot.BatteryPercent.Value.ToString(
                                "0",
                                CultureInfo.CurrentCulture) + "%"
                            : "--",
                        snapshot.IsOnBattery ? "正在使用电池" : "已接通电源");
                case "batteryRuntime":
                    return Display(
                        "预计续航",
                        snapshot.EstimatedBatteryRuntime.HasValue
                            ? FormatRemainingTime(snapshot.EstimatedBatteryRuntime.Value)
                            : snapshot.IsOnBattery ? "读取中" : "已接电源",
                        "Windows 电池续航估计，会随负载变化");
                default:
                    return Display("未知指标", "--", null);
            }
        }

        private static MetricDisplay Display(string label, string value, string? toolTip)
        {
            return new MetricDisplay(label, value, toolTip);
        }

        private static string FormatActiveGpu(HardwareSensorSnapshot? hardware)
        {
            if (hardware == null)
            {
                return "--";
            }

            switch (hardware.ActiveGpuSummary)
            {
                case "核显":
                    return "核显";
                case "独立显卡":
                    return "独立显卡";
                case "核显 + 独显":
                    return "核显 + 独显";
                default:
                    return hardware.ActiveGpuSummary;
            }
        }

        private static GpuSensorReading? FindGpu(
            HardwareSensorSnapshot? hardware,
            bool discrete)
        {
            if (hardware == null)
            {
                return null;
            }

            return hardware.Gpus
                .Where(gpu => gpu.IsDiscrete == discrete)
                .OrderByDescending(gpu => gpu.LoadPercent ?? 0)
                .FirstOrDefault();
        }

        private static string? GetGpuName(HardwareSensorSnapshot? hardware, bool discrete)
        {
            return FindGpu(hardware, discrete)?.Name;
        }

        private static string FormatGpu(
            HardwareSensorSnapshot? hardware,
            bool discrete,
            GpuMetric metric)
        {
            GpuSensorReading? gpu = FindGpu(hardware, discrete);
            if (gpu == null)
            {
                return "--";
            }

            switch (metric)
            {
                case GpuMetric.Temperature:
                    return FormatTemperature(gpu.TemperatureC);
                case GpuMetric.Load:
                    return FormatPercentage(gpu.LoadPercent);
                case GpuMetric.Power:
                    return FormatWatts(gpu.PowerWatts);
                default:
                    return "--";
            }
        }

        private static string FormatFan(HardwareSensorSnapshot? hardware, string kind)
        {
            if (hardware == null)
            {
                return "--";
            }

            FanSensorReading? fan = hardware.Fans.FirstOrDefault(item =>
                item.Name.IndexOf(kind, StringComparison.OrdinalIgnoreCase) >= 0);
            return fan != null
                ? fan.Rpm.ToString("0", CultureInfo.CurrentCulture) + " RPM"
                : "--";
        }

        private static string FormatWatts(double? watts)
        {
            return watts.HasValue
                ? watts.Value.ToString("0.0", CultureInfo.CurrentCulture) + " W"
                : "--";
        }

        private static string FormatTemperature(double? celsius)
        {
            return celsius.HasValue
                ? celsius.Value.ToString("0.0", CultureInfo.CurrentCulture) + "°C"
                : "--";
        }

        private static string FormatPercentage(double? percentage)
        {
            return percentage.HasValue
                ? percentage.Value.ToString("0", CultureInfo.CurrentCulture) + "%"
                : "--";
        }

        private static string FormatRemainingTime(TimeSpan remaining)
        {
            int totalMinutes = (int)Math.Round(remaining.TotalMinutes);
            if (totalMinutes < 1)
            {
                return "<1 分钟";
            }

            if (totalMinutes < 60)
            {
                return totalMinutes.ToString(CultureInfo.CurrentCulture) + " 分钟";
            }

            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return minutes == 0
                ? hours.ToString(CultureInfo.CurrentCulture) + " 小时"
                : string.Format(
                    CultureInfo.CurrentCulture,
                    "{0} 小时 {1} 分",
                    hours,
                    minutes);
        }

        private enum GpuMetric
        {
            Temperature,
            Load,
            Power
        }
    }
}
