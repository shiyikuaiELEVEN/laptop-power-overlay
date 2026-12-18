using System;
using System.Threading;
using System.Windows;
using System.Windows.Forms;

namespace LaptopPowerOverlay
{
    internal static class Program
    {
        private const string InstanceMutexName = @"Local\LaptopPowerOverlay.Instance";
        private const string ShowMessageName = "LaptopPowerOverlay.Show.7B5F792C";

        private static Mutex? instanceMutex;

        [STAThread]
        private static void Main(string[] args)
        {
            NativeMethods.EnablePerMonitorDpiAwareness();

            bool createdNew;
            instanceMutex = new Mutex(true, InstanceMutexName, out createdNew);
            if (!createdNew)
            {
                uint showMessage = NativeMethods.RegisterWindowMessage(ShowMessageName);
                NativeMethods.PostMessage(
                    NativeMethods.HwndBroadcast,
                    showMessage,
                    IntPtr.Zero,
                    IntPtr.Zero);
                return;
            }

            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

            SettingsStore settingsStore = new SettingsStore();
            OverlaySettings settings = settingsStore.Load();
            bool openCustomizeOnLoad = Array.IndexOf(args, "--customize") >= 0;

            PowerMonitor monitor = new PowerMonitor();
            OverlayWindow window = new OverlayWindow(
                settings,
                settingsStore,
                monitor,
                NativeMethods.RegisterWindowMessage(ShowMessageName),
                openCustomizeOnLoad);

            System.Windows.Application application = new System.Windows.Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };

            try
            {
                application.Run(window);
            }
            finally
            {
                monitor.Dispose();
                instanceMutex.ReleaseMutex();
                instanceMutex.Dispose();
                instanceMutex = null;
            }
        }
    }
}
