using System;
using System.Diagnostics;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using LaptopPowerOverlay.Contracts;

namespace LaptopPowerOverlay.SensorService
{
    internal static class Program
    {
        private const string ServiceName = "LaptopPowerOverlaySensors";
        private const string DisplayName = "整机功率浮窗传感器服务";
        private const string Description = "只读采集 CPU、显卡温度、负载和风扇转速，供整机功率浮窗显示。";

        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "--service";

            if (mode == "--console")
            {
                RunConsole();
                return 0;
            }

            if (mode == "--install")
            {
                return InstallService();
            }

            if (mode == "--uninstall")
            {
                return UninstallService();
            }

            if (mode == "--service")
            {
                ServiceBase.Run(new SensorWindowsService());
                return 0;
            }

            return 2;
        }

        private static void RunConsole()
        {
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            using (SensorSampler sampler = new SensorSampler())
            {
                Console.CancelKeyPress += (sender, eventArgs) =>
                {
                    eventArgs.Cancel = true;
                    cancellation.Cancel();
                };
                sampler.SnapshotWritten += snapshot =>
                {
                    Console.WriteLine(
                        "CPU {0} | GPU {1} | Fans {2}",
                        snapshot.CpuTemperatureC.HasValue
                            ? snapshot.CpuTemperatureC.Value.ToString("0.0") + " C"
                            : "--",
                        snapshot.ActiveGpuSummary,
                        snapshot.Fans.Count);
                };
                sampler.Run(cancellation.Token);
            }
        }

        private static int InstallService()
        {
            string executable = Assembly.GetExecutingAssembly().Location;
            RunSc("stop " + ServiceName, true);
            Thread.Sleep(1200);
            RunSc("delete " + ServiceName, true);
            Thread.Sleep(1200);

            string serviceCommand = QuoteArguments("\"" + executable + "\" --service");
            int createExitCode = RunSc(
                "create " + ServiceName
                + " binPath= " + serviceCommand
                + " start= auto"
                + " DisplayName= " + QuoteArguments(DisplayName),
                false);
            if (createExitCode != 0)
            {
                return createExitCode;
            }

            RunSc("description " + ServiceName + " " + QuoteArguments(Description), false);
            RunSc(
                "failure " + ServiceName + " reset= 86400 actions= restart/5000/restart/10000",
                false);
            return RunSc("start " + ServiceName, false);
        }

        private static int UninstallService()
        {
            RunSc("stop " + ServiceName, true);
            Thread.Sleep(1500);
            int deleteExitCode = RunSc("delete " + ServiceName, true);
            return deleteExitCode == 0 || deleteExitCode == 1060 ? 0 : deleteExitCode;
        }

        private static string QuoteArguments(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static int RunSc(string arguments, bool allowMissingService)
        {
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = "sc.exe",
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        return 1;
                    }

                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (allowMissingService && process.ExitCode == 1060)
                    {
                        return 0;
                    }

                    return process.ExitCode;
                }
            }
            catch (Exception exception)
            {
                ServiceLog.Write("执行服务控制命令失败: " + arguments, exception);
                return 1;
            }
        }
    }
}
