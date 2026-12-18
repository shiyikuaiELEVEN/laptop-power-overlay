using System;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;

namespace LaptopPowerOverlay.SensorService
{
    internal sealed class SensorWindowsService : ServiceBase
    {
        private CancellationTokenSource? cancellation;
        private SensorSampler? sampler;
        private Task? worker;

        public SensorWindowsService()
        {
            ServiceName = "LaptopPowerOverlaySensors";
            CanStop = true;
            CanShutdown = true;
            AutoLog = true;
        }

        protected override void OnStart(string[] args)
        {
            cancellation = new CancellationTokenSource();
            sampler = new SensorSampler();
            worker = Task.Run(() => sampler.Run(cancellation.Token));
        }

        protected override void OnStop()
        {
            StopWorker();
        }

        protected override void OnShutdown()
        {
            StopWorker();
            base.OnShutdown();
        }

        private void StopWorker()
        {
            cancellation?.Cancel();
            try
            {
                worker?.Wait(5000);
            }
            catch
            {
                // Shutdown is best-effort.
            }

            sampler?.Dispose();
            cancellation?.Dispose();
            worker = null;
            sampler = null;
            cancellation = null;
        }
    }
}
