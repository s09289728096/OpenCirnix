using System;
using System.Diagnostics;
using System.Threading.Tasks;

using static Cirnix.Global.Component;
using static Cirnix.Memory.Component;
using static Cirnix.Memory.NativeMethods;

namespace Cirnix.Memory
{
    public static class CProcess
    {
        /// <summary>
        /// 정리 전 / 정리 직후 / 정리 5초후
        /// Before cleaning / Immediately after cleaning / 5 seconds after cleaning
        /// </summary>
        public static long[] MemoryValue = new long[3];

        public static bool ForegroundWar3()
        {
            IntPtr hWnd = Warcraft3Info.MainWindowHandle;
            return hWnd != IntPtr.Zero && hWnd == GetForegroundWindow();
        }

        public static RECT GetWar3Rect()
        {
            RECT lpRect = new RECT();
            IntPtr hWnd = Warcraft3Info.MainWindowHandle;
            if (hWnd != IntPtr.Zero)
                GetWindowRect(hWnd, out lpRect);
            else
                lpRect.Left = lpRect.Top = lpRect.Right = lpRect.Bottom = 0;
            return lpRect;
        }

        /// <summary>
        /// 시스템에서 실행중인 모든 프로세스에 대해, 사용하지 않는 WorkingSet 메모리를 OS에게 반환하도록 합니다.
        /// Forces any unused WorkingSet memory to be returned to the OS for all processes running on the system.
        /// </summary>
        public static void TrimAllProcessMemory(bool excludeThisProcess = true, string[] excludeProcessNames = null)
        {
            string currentName = null;
            if (excludeThisProcess)
            {
                using (Process currentProcess = Process.GetCurrentProcess())
                    currentName = currentProcess.ProcessName;
            }

            Process[] processes = Process.GetProcesses();
            for (int i = 0; i < processes.Length; i++)
            {
                using (Process process = processes[i])
                {
                    try
                    {
                        if (excludeThisProcess && string.Equals(process.ProcessName, currentName, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (excludeProcessNames != null && IsExcluded(process.ProcessName, excludeProcessNames))
                            continue;

                        if (!process.HasExited)
                            EmptyWorkingSet(process.Handle);
                    }
                    catch
                    {
                        // Ignore inaccessible or exited processes.
                    }
                }
            }
        }

        private static bool IsExcluded(string name, string[] excludeProcessNames)
        {
            for (int i = 0; i < excludeProcessNames.Length; i++)
            {
                if (string.Equals(excludeProcessNames[i], name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 지정된 프로세스의 사용하지 않는 WorkingSet 메모리를 OS에게 반환하도록 합니다.
        /// </summary>
        public static async Task<bool> TrimProcessMemory(Process process, int ResultDelay, bool NeedResult = false)
        {
            if (process == null) return false;
            bool result;
            try
            {
                if (process.HasExited) return false;
                process.Refresh();
                long oldWorkingSet64 = process.WorkingSet64;
                result = EmptyWorkingSet(process.Handle);
                if (result && NeedResult)
                {
                    MemoryValue[0] = oldWorkingSet64;
                    process.Refresh();
                    MemoryValue[1] = process.WorkingSet64;
                    if (ResultDelay > 0)
                    {
                        await Task.Delay(ResultDelay).ConfigureAwait(false);
                        if (!process.HasExited)
                        {
                            process.Refresh();
                            MemoryValue[2] = process.WorkingSet64;
                        }
                        else
                        {
                            MemoryValue[2] = 0;
                        }
                    }
                    else
                    {
                        MemoryValue[2] = MemoryValue[1];
                    }
                }
            }
            catch
            {
                result = false;
            }

            return result;
        }

        /// <summary>
        /// 지정된 프로세스의 사용하지 않는 WorkingSet 메모리를 OS에게 반환하도록 합니다.
        /// </summary>
        public static async Task<bool> TrimProcessMemory(string ProcessName, bool NeedResult = false)
        {
            if (string.IsNullOrEmpty(ProcessName)) return false;
            Process[] processes = Process.GetProcessesByName(ProcessName);
            try
            {
                if (processes.Length == 0) return false;
                return await TrimProcessMemory(processes[0], 5000, NeedResult).ConfigureAwait(false);
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    try { processes[i]?.Dispose(); } catch { }
                }
            }
        }

        public static Task<bool> TrimProcessMemory(bool NeedResult = false)
            => TrimProcessMemory(Warcraft3Info.Process, 5000, NeedResult);

        public static Task<bool> TrimProcessMemory(int ResultDelay)
            => TrimProcessMemory(Warcraft3Info.Process, ResultDelay * 1000, true);
    }
}
