using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

using Cirnix.Global;

using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{
    public static class GameModule
    {
        public static void GetOffset(bool isForced = false)
        {
            if (!isForced && GameDllOffset != IntPtr.Zero) return;
            GameDllOffset = IntPtr.Zero;
            StormDllOffset = IntPtr.Zero;
            Process proc = Warcraft3Info.Process;
            if (proc == null) return;
            try
            {
                foreach (ProcessModule module in proc.Modules)
                {
                    if (string.Equals(module.ModuleName, "game.dll", StringComparison.OrdinalIgnoreCase))
                        GameDllOffset = module.BaseAddress;
                    else if (string.Equals(module.ModuleName, "storm.dll", StringComparison.OrdinalIgnoreCase))
                        StormDllOffset = module.BaseAddress;
                }
            }
            catch
            {
                GameDllOffset = IntPtr.Zero;
                StormDllOffset = IntPtr.Zero;
            }
        }

        public static bool WarcraftCheck()
        {
            IntPtr baseAddress = Warcraft3Info.BaseAddress;
            if (baseAddress == IntPtr.Zero) return false;
            return TryReadByte(baseAddress, out byte value) && value > 0;
        }

        public static Task<WarcraftState> StartWarcraft3(string path, int windowState = 0)
        {
            Global.Registry.Warcraft.SetFullQualityGraphics();
            string exePath = Path.Combine(path, "JNLoader.exe");
            string updaterPath = Path.Combine(path, "JNUpdater.exe");
            if (!File.Exists(exePath) || !File.Exists(updaterPath))
            {
                try
                {
                    if (File.Exists(updaterPath))
                        File.Delete(updaterPath);
                    File.WriteAllBytes(updaterPath, Properties.Resources.JNUpdater);
                    ProcessStartInfo info = new ProcessStartInfo("JNUpdater.exe", "-updateonly -force")
                    {
                        WorkingDirectory = path
                    };
                    using (Process proc = Process.Start(info))
                    {
                        if (proc == null)
                        {
                            MetroDialog.OK(Locale.T("Common.Error"), Locale.T("Memory.GameModule.JnLoaderInstallFailed"));
                            return Task.FromResult<WarcraftState>(0);
                        }
                        proc.WaitForExit();
                        int exitCode = proc.ExitCode;
                        if (exitCode >> 16 < 0 || exitCode << 16 >> 16 < 0)
                        {
                            MetroDialog.OK(Locale.T("Common.Error"), Locale.T("Memory.GameModule.JnLoaderInstallFailed"));
                            return Task.FromResult<WarcraftState>(0);
                        }
                    }
                }
                catch
                {
                    return Task.FromResult<WarcraftState>(0);
                }
            }

            string windowsStateString;
            switch (windowState)
            {
                case 0: windowsStateString = "-windows"; break;
                case 1: windowsStateString = string.Empty; break;
                case 2: windowsStateString = "-nativefullscr"; break;
                case 3: windowsStateString = "-opengl"; break;
                default: return Task.FromResult<WarcraftState>(0);
            }
            try
            {
                using (Process proc = Process.Start(exePath, windowsStateString))
                {
                    if (proc == null) return Task.FromResult(WarcraftState.Error);
                    proc.WaitForExit();
                    int procId = proc.ExitCode;
                    if (procId <= 0) return Task.FromResult(WarcraftState.Error);
                    return Task.FromResult(InitWarcraft3Info(procId));
                }
            }
            catch (ArgumentException ex)
            {
                MetroDialog.OK(Locale.T("Common.Error"), Locale.T("Memory.GameModule.War3LaunchFailed"));
                ExceptionSender.ExceptionSendAsync(ex);
                return Task.FromResult<WarcraftState>(0);
            }
        }

        public static WarcraftState InitWarcraft3Info()
        {
            if (!Warcraft3Info.HasExited) return WarcraftState.OK;
            try
            {
                Process[] procs = Process.GetProcessesByName("Warcraft III");
                if (procs.Length == 0)
                {
                    procs = Process.GetProcessesByName("war3");
                    if (procs.Length == 0)
                    {
                        if (Warcraft3Info.IsAttached)
                            Warcraft3Info.Reset();
                        return WarcraftState.Closed;
                    }
                }
                for (int i = 1; i < procs.Length; i++)
                {
                    try { procs[i]?.Dispose(); } catch { }
                }
                return InitWarcraft3Info(procs[0]);
            }
            catch (InvalidOperationException)
            {
                return WarcraftState.Error;
            }
        }

        public static WarcraftState InitWarcraft3Info(string name)
        {
            if (string.IsNullOrEmpty(name)) return WarcraftState.Closed;
            Process[] procs = Process.GetProcessesByName(name);
            if (procs.Length == 0)
            {
                if (Warcraft3Info.ID != 0)
                    Warcraft3Info.Reset();
                return WarcraftState.Closed;
            }
            for (int i = 1; i < procs.Length; i++)
            {
                try { procs[i]?.Dispose(); } catch { }
            }
            return InitWarcraft3Info(procs[0]);
        }

        public static WarcraftState InitWarcraft3Info(int id)
        {
            try
            {
                return InitWarcraft3Info(Process.GetProcessById(id));
            }
            catch
            {
                return WarcraftState.Error;
            }
        }

        public static WarcraftState InitWarcraft3Info(Process proc)
        {
            if (proc == null) return WarcraftState.Closed;
            bool ownershipTransferred = false;
            try
            {
                if (proc.HasExited)
                    return WarcraftState.Closed;

                Warcraft3Info.Process = proc;
                if (ReferenceEquals(Warcraft3Info.Process, proc))
                    ownershipTransferred = true;

                return Warcraft3Info.IsAttached ? WarcraftState.OK : WarcraftState.Error;
            }
            catch
            {
                return WarcraftState.Error;
            }
            finally
            {
                if (!ownershipTransferred)
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }
    }
}
