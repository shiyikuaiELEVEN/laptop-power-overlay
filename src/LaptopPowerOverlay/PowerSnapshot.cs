using System;
using LaptopPowerOverlay.Contracts;

namespace LaptopPowerOverlay
{
    internal enum PrimaryPowerKind
    {
        Unavailable,
        BatteryRealtime,
        ComponentEstimate
    }

    internal sealed class PowerSnapshot
    {
        public PowerSnapshot()
        {
            StatusText = "正在读取传感器";
            SourceText = "等待第一组功耗数据";
            CpuName = "处理器";
            GpuName = "显卡";
        }

        public DateTime SampledAt { get; set; }

        public PrimaryPowerKind PrimaryKind { get; set; }

        public double? TotalWatts { get; set; }

        public double? CpuWatts { get; set; }

        public double? GpuWatts { get; set; }

        public bool GpuIsDiscrete { get; set; }

        public double? BatteryDischargeWatts { get; set; }

        public double? MemoryLoadPercent { get; set; }

        public TimeSpan? EstimatedBatteryRuntime { get; set; }

        public bool HasBattery { get; set; }

        public bool IsOnBattery { get; set; }

        public double? BatteryPercent { get; set; }

        public string StatusText { get; set; }

        public string SourceText { get; set; }

        public string CpuName { get; set; }

        public string GpuName { get; set; }

        public string? Note { get; set; }

        public HardwareSensorSnapshot? HardwareSensors { get; set; }
    }
}
