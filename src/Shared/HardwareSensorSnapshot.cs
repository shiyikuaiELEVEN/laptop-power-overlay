using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace LaptopPowerOverlay.Contracts
{
    [DataContract]
    public sealed class HardwareSensorSnapshot
    {
        public HardwareSensorSnapshot()
        {
            Gpus = new List<GpuSensorReading>();
            Fans = new List<FanSensorReading>();
            ActiveGpuSummary = "正在识别显卡";
            ServiceStatus = "传感器服务正常";
        }

        [DataMember]
        public DateTime SampledAtUtc { get; set; }

        [DataMember]
        public double? CpuTemperatureC { get; set; }

        [DataMember]
        public double? CpuLoadPercent { get; set; }

        [DataMember]
        public double? CpuPowerWatts { get; set; }

        [DataMember]
        public List<GpuSensorReading> Gpus { get; set; }

        [DataMember]
        public List<FanSensorReading> Fans { get; set; }

        [DataMember]
        public string ActiveGpuSummary { get; set; }

        [DataMember]
        public string ServiceStatus { get; set; }
    }

    [DataContract]
    public sealed class GpuSensorReading
    {
        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public string Kind { get; set; } = string.Empty;

        [DataMember]
        public bool IsDiscrete { get; set; }

        [DataMember]
        public double? TemperatureC { get; set; }

        [DataMember]
        public double? PowerWatts { get; set; }

        [DataMember]
        public double? LoadPercent { get; set; }
    }

    [DataContract]
    public sealed class FanSensorReading
    {
        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public double Rpm { get; set; }
    }
}
