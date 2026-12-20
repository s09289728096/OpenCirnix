using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

using Cirnix.Global;
using Cirnix.Memory;

using static Cirnix.Global.Globals;
using static Cirnix.KeyHook.Component;
using static Cirnix.KeyHook.NativeMethods;
using static Cirnix.Memory.Component;

namespace Cirnix.KeyHook
{
    public static class KeyboardHooker
    {
        private const int WH_KEYBOARD_LL = 0x0D;
        private const int WM_KEYDOWN = 0x100;
        private const int WM_KEYUP = 0x101;
        private const int WM_SYSKEYDOWN = 0x104;
        private const int WM_SYSKEYUP = 0x105;
        private const int RepeatDelayMs = 65;

        private static readonly IntPtr InjectedMarker = (IntPtr)0x21;
        private static readonly long RepeatThresholdTicks = (Stopwatch.Frequency * RepeatDelayMs) / 1000L;

        // Rooted static delegates prevent GC collection while native hooks are active.
        private static readonly LowLevelKeyboardProc _proc = HookCallback;
        private static readonly WinEventDelegate _winEventProc = OnWinEvent;
        private static readonly HotkeyDispatcher _dispatcher = new HotkeyDispatcher();

        private static SynchronizationContext _uiContext;
        private static IntPtr _hookId = IntPtr.Zero;
        private static IntPtr _winEventHook = IntPtr.Zero;
        private static volatile bool _winEventHookActive = false;
        private static volatile bool _isWar3Foreground = false;
        private static IntPtr _lastKnownWar3Hwnd = IntPtr.Zero;

        private static bool _leftCtrlDown = false;
        private static bool _rightCtrlDown = false;
        private static Keys _lastDownKey = Keys.None;
        private static long _lastDispatchTicks = 0;

        static KeyboardHooker()
        {
            WarcraftReset += OnWarcraftReset;
        }

        private static void OnWarcraftReset()
        {
            _isWar3Foreground = false;
            _lastKnownWar3Hwnd = IntPtr.Zero;
            ResetModifierState();
            _dispatcher.ClearPending();
        }

        public static void InitializeUiContext(SynchronizationContext uiContext)
        {
            _uiContext = uiContext;
        }

        public static void RefreshForegroundState()
        {
            IntPtr war3Hwnd = Warcraft3Info.MainWindowHandle;
            _lastKnownWar3Hwnd = war3Hwnd;
            bool isWar3 = war3Hwnd != IntPtr.Zero && GetForegroundWindow() == war3Hwnd;
            bool wasWar3 = _isWar3Foreground;
            _isWar3Foreground = isWar3;
            if (wasWar3 && !isWar3)
            {
                ResetModifierState();
                _dispatcher.ClearPending();
            }
        }

        private static void ResetModifierState()
        {
            _leftCtrlDown = false;
            _rightCtrlDown = false;
            _lastDownKey = Keys.None;
        }

        private static void UpdateControlState(Keys vkCode, bool isDown)
        {
            if (vkCode == Keys.LControlKey)
                _leftCtrlDown = isDown;
            else if (vkCode == Keys.RControlKey)
                _rightCtrlDown = isDown;
        }

        private static void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (eventType != EVENT_SYSTEM_FOREGROUND) return;
            IntPtr war3Hwnd = Warcraft3Info.MainWindowHandle;
            _lastKnownWar3Hwnd = war3Hwnd;
            bool isWar3 = war3Hwnd != IntPtr.Zero && hwnd == war3Hwnd;
            bool wasWar3 = _isWar3Foreground;
            _isWar3Foreground = isWar3;
            if (wasWar3 && !isWar3)
            {
                ResetModifierState();
                _dispatcher.ClearPending();
            }
        }

        private static IntPtr HookCallback(int nCode, int wParam, ref KBDLLHOOKSTRUCT lParam)
        {
            if (nCode < 0)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            // Ignore our own injected key events (prevents re-entrancy loops).
            if (lParam.dwExtraInfo == InjectedMarker)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            Keys vkCode = lParam.vkCode;
            IntPtr war3Hwnd = Warcraft3Info.MainWindowHandle;
            if (war3Hwnd == IntPtr.Zero)
            {
                if (_isWar3Foreground)
                {
                    _isWar3Foreground = false;
                    ResetModifierState();
                    _dispatcher.ClearPending();
                }
                if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
                    UpdateControlState(vkCode, false);
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            if (war3Hwnd != _lastKnownWar3Hwnd)
                RefreshForegroundState();

            bool isWar3Fg = _winEventHookActive
                ? _isWar3Foreground
                : (GetForegroundWindow() == war3Hwnd);

            if (!isWar3Fg)
            {
                // Always clear sticky Ctrl release even if released after focus loss.
                if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
                    UpdateControlState(vkCode, false);
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
            {
                UpdateControlState(vkCode, false);
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            if (wParam == WM_SYSKEYDOWN)
            {
                UpdateControlState(vkCode, true);
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            if (wParam != WM_KEYDOWN)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            if (vkCode == Keys.LControlKey || vkCode == Keys.RControlKey)
            {
                UpdateControlState(vkCode, true);
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            bool isCtrlDown = _leftCtrlDown || _rightCtrlDown;
            bool isClipboardChord = isCtrlDown && (vkCode == Keys.C || vkCode == Keys.X);
            bool isCommandHideEnter = Settings.IsCommandHide && vkCode == Keys.Enter;
            HotkeyList list = hotkeyList;
            HotkeyEntry entry = list != null ? list.GetEntry((int)vkCode) : null;

            // Zero-RPM fast exit for unbound keys in Warcraft III.
            if (!isClipboardChord && !isCommandHideEnter && entry == null)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            // Fail-open if chat-box state cannot be read reliably.
            if (!States.TryIsChatBoxOpen(out bool isChatOpen))
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            if (isChatOpen)
            {
                _dispatcher.ClearPending();
                if (isClipboardChord)
                    ClipboardConverter.IsUTF8 = true;

                if (isCommandHideEnter)
                {
                    try
                    {
                        string msg = Memory.Message.GetMessage();
                        if (msg != null && msg.Length > 0 && msg[0] == '!')
                            Memory.Message.SetEmpty();
                    }
                    catch { }
                }
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
            }

            if (entry == null)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            // Dedicated fast suppression for BlockOnly keys (ESC / Space):
            // strictly fail-open unless WC3 is attached and confirmed in active gameplay.
            if (entry.BlockOnly)
            {
                if (!Warcraft3Info.IsAttached || !States.IsConfirmedInActiveGame())
                    return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
                return (IntPtr)1;
            }

            if (entry.OnlyInGame && !States.IsInGame)
                return CallNextHookEx(_hookId, nCode, wParam, ref lParam);

            long nowTicks = Stopwatch.GetTimestamp();
            if ((nowTicks - _lastDispatchTicks) >= RepeatThresholdTicks || vkCode != _lastDownKey)
            {
                _lastDispatchTicks = nowTicks;
                _lastDownKey = vkCode;
                Action<Keys> fn = entry.Function;
                if (fn != null)
                    _dispatcher.Enqueue(fn, entry.TargetKey, war3Hwnd, Warcraft3Info.Generation);
                if (!entry.Recall)
                    return (IntPtr)1;
            }

            return CallNextHookEx(_hookId, nCode, wParam, ref lParam);
        }

        /// <summary>
        /// Deterministic pure-dispatch helper for Cirnix.Tests unit tests and benchmarks.
        /// Returns 0 for pass-through (CallNextHookEx), 1 for suppressed/blocked.
        /// </summary>
        public static int SimulateDispatchForTest(int vkCode, bool isKeyDown, bool isWar3Foreground, bool isInGame, bool isChatOpen)
        {
            Keys key = (Keys)vkCode;
            if (!isKeyDown)
            {
                UpdateControlState(key, false);
                return 0;
            }

            if (!isWar3Foreground)
                return 0;

            if (key == Keys.LControlKey || key == Keys.RControlKey)
            {
                UpdateControlState(key, true);
                return 0;
            }

            HotkeyList list = hotkeyList;
            HotkeyEntry entry = list != null ? list.GetEntry(vkCode) : null;
            if (entry == null)
                return 0;

            if (isChatOpen)
                return 0;

            if (entry.BlockOnly)
                return isInGame ? 1 : 0;

            if (entry.OnlyInGame && !isInGame)
                return 0;

            return entry.Recall ? 0 : 1;
        }

        public static void HookStart()
        {
            SynchronizationContext ctx = _uiContext;
            if (ctx != null && !ReferenceEquals(SynchronizationContext.Current, ctx))
            {
                ctx.Post(_ => HookStartCore(), null);
                return;
            }
            HookStartCore();
        }

        public static void HookEnd()
        {
            SynchronizationContext ctx = _uiContext;
            if (ctx != null && !ReferenceEquals(SynchronizationContext.Current, ctx))
            {
                ctx.Post(_ => HookEndCore(), null);
                return;
            }
            HookEndCore();
        }

        private static void HookStartCore()
        {
            if (_hookId != IntPtr.Zero) return;

            _dispatcher.Start();

            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                IntPtr moduleHandle = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, moduleHandle, 0);
            }

            if (_winEventHook == IntPtr.Zero)
            {
                _winEventHook = SetWinEventHook(
                    EVENT_SYSTEM_FOREGROUND,
                    EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    WINEVENT_OUTOFCONTEXT);
                _winEventHookActive = _winEventHook != IntPtr.Zero;
            }

            RefreshForegroundState();
        }

        private static void HookEndCore()
        {
            _dispatcher.Stop();

            if (_winEventHook != IntPtr.Zero)
            {
                UnhookWinEvent(_winEventHook);
                _winEventHook = IntPtr.Zero;
            }
            _winEventHookActive = false;

            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }

            _isWar3Foreground = false;
            _lastKnownWar3Hwnd = IntPtr.Zero;
            ResetModifierState();
        }

        private sealed class HotkeyDispatcher
        {
            private const int MaxQueueCapacity = 16;

            private readonly struct DispatchItem
            {
                internal readonly Action<Keys> Function;
                internal readonly Keys TargetKey;
                internal readonly IntPtr ExpectedHwnd;
                internal readonly long Generation;
                internal readonly long Sequence;

                internal DispatchItem(Action<Keys> function, Keys targetKey, IntPtr expectedHwnd, long generation, long sequence)
                {
                    Function = function;
                    TargetKey = targetKey;
                    ExpectedHwnd = expectedHwnd;
                    Generation = generation;
                    Sequence = sequence;
                }
            }

            private readonly object _lock = new object();
            private readonly Queue<DispatchItem> _queue = new Queue<DispatchItem>(MaxQueueCapacity);
            private Thread _worker;
            private bool _stopping;
            private int _workerEpoch;
            private long _nextSequence;
            private long _cancelBeforeSequence;

            internal void Start()
            {
                lock (_lock)
                {
                    if (_worker != null && !_stopping && _worker.IsAlive)
                        return;

                    _stopping = false;
                    int epoch = ++_workerEpoch;
                    _worker = new Thread(() => RunLoop(epoch))
                    {
                        IsBackground = true,
                        Name = "Cirnix.HotkeyDispatcher"
                    };
                    _worker.Start();
                }
            }

            internal void Enqueue(Action<Keys> function, Keys targetKey, IntPtr expectedHwnd, long generation)
            {
                lock (_lock)
                {
                    if (_stopping) return;
                    if (_queue.Count >= MaxQueueCapacity)
                        _queue.Dequeue(); // Drop oldest to keep queue bounded and responsive.

                    long seq = ++_nextSequence;
                    _queue.Enqueue(new DispatchItem(function, targetKey, expectedHwnd, generation, seq));
                    Monitor.Pulse(_lock);
                }
            }

            internal void ClearPending()
            {
                lock (_lock)
                {
                    _cancelBeforeSequence = _nextSequence;
                    _queue.Clear();
                }
            }

            internal void Stop()
            {
                lock (_lock)
                {
                    _cancelBeforeSequence = _nextSequence;
                    _queue.Clear();
                    _stopping = true;
                    _workerEpoch++;
                    _worker = null;
                    Monitor.PulseAll(_lock);
                }
            }

            private void RunLoop(int epoch)
            {
                while (true)
                {
                    DispatchItem item;
                    lock (_lock)
                    {
                        while (_queue.Count == 0 && !_stopping && _workerEpoch == epoch)
                            Monitor.Wait(_lock);

                        if (_workerEpoch != epoch || (_stopping && _queue.Count == 0))
                            return;

                        item = _queue.Dequeue();
                        if (item.Sequence <= _cancelBeforeSequence)
                            continue;
                    }

                    // Re-verify target process, foreground window, and chat-box state before executing off-hook.
                    if (!Warcraft3Info.IsAttached || Warcraft3Info.Generation != item.Generation)
                        continue;
                    if (GetForegroundWindow() != item.ExpectedHwnd)
                        continue;
                    if (!States.TryIsChatBoxOpen(out bool isChatOpen) || isChatOpen)
                        continue;
                    if (item.Sequence <= Volatile.Read(ref _cancelBeforeSequence))
                        continue;

                    try
                    {
                        item.Function(item.TargetKey);
                    }
                    catch (Exception ex)
                    {
                        ExceptionSender.ExceptionSendAsync(ex);
                    }
                }
            }
        }
    }
}
