using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

using Cirnix.Global;

using static Cirnix.Global.Globals;
using static Cirnix.Global.NativeMethods;

namespace Cirnix.Worker
{
    public static class AutoMouse
    {
        private const int DefaultIntervalMs = 100;
        private static readonly object Sync = new object();
        private static readonly System.Threading.Timer LeftTimer = new System.Threading.Timer(state => mouse_event(6, 0, 0, 0, 0));
        private static readonly System.Threading.Timer RightTimer = new System.Threading.Timer(state => mouse_event(24, 0, 0, 0, 0));

        private static bool _Enabled;
        private static bool _IsRunning;
        private static Keys _LeftStartKey;
        private static Keys _RightStartKey;
        private static Keys _EndKey;
        private static int _Interval = DefaultIntervalMs;

        public static bool Enabled
        {
            get
            {
                lock (Sync) return _Enabled;
            }
            set
            {
                lock (Sync)
                {
                    if (_Enabled != value)
                    {
                        if (value)
                        {
                            RegisterKeyLocked(_LeftStartKey, OnLeft, null);
                            RegisterKeyLocked(_RightStartKey, OnRight, null);
                            RegisterKeyLocked(_EndKey, Off, null);
                        }
                        else
                        {
                            UnregisterOwnedKeyLocked(_LeftStartKey);
                            UnregisterOwnedKeyLocked(_RightStartKey);
                            UnregisterOwnedKeyLocked(_EndKey);
                            StopTimersLocked();
                        }
                        _Enabled = value;
                    }
                    SaveLocked();
                }
            }
        }

        public static Keys LeftStartKey
        {
            get
            {
                lock (Sync) return _LeftStartKey;
            }
            set
            {
                lock (Sync)
                {
                    if (_Enabled)
                    {
                        UnregisterOwnedKeyLocked(_LeftStartKey);
                        RegisterKeyLocked(value, OnLeft, null);
                    }
                    _LeftStartKey = value;
                    SaveLocked();
                }
            }
        }

        public static Keys RightStartKey
        {
            get
            {
                lock (Sync) return _RightStartKey;
            }
            set
            {
                lock (Sync)
                {
                    if (_Enabled)
                    {
                        UnregisterOwnedKeyLocked(_RightStartKey);
                        RegisterKeyLocked(value, OnRight, null);
                    }
                    _RightStartKey = value;
                    SaveLocked();
                }
            }
        }

        public static Keys EndKey
        {
            get
            {
                lock (Sync) return _EndKey;
            }
            set
            {
                lock (Sync)
                {
                    if (_Enabled)
                    {
                        UnregisterOwnedKeyLocked(_EndKey);
                        RegisterKeyLocked(value, Off, null);
                    }
                    _EndKey = value;
                    SaveLocked();
                }
            }
        }

        public static int Interval
        {
            get
            {
                lock (Sync) return _Interval;
            }
            set
            {
                lock (Sync)
                {
                    _Interval = value > 0 ? value : DefaultIntervalMs;
                    SaveLocked();
                }
            }
        }

        public static bool IsRegistered(Keys key)
        {
            if (key == Keys.None) return false;
            lock (Sync)
                return _LeftStartKey == key || _RightStartKey == key || _EndKey == key;
        }

        static AutoMouse()
        {
            // No hotkey registration side effects in static constructor;
            // unified registration runs in InitFunction.InitHotkey().
            Read();
        }

        public static void RegisterConfiguredHotkeys()
        {
            RegisterConfiguredHotkeys(null);
        }

        internal static void RegisterConfiguredHotkeys(List<string> conflicts)
        {
            lock (Sync)
            {
                if (!_Enabled) return;
                RegisterKeyLocked(_LeftStartKey, OnLeft, conflicts);
                RegisterKeyLocked(_RightStartKey, OnRight, conflicts);
                RegisterKeyLocked(_EndKey, Off, conflicts);
            }
        }

        private static bool RegisterKeyLocked(Keys key, Action<Keys> handler, List<string> conflicts)
        {
            if (key == Keys.None || hotkeyList == null)
                return false;

            if (hotkeyList.TryGetOwner(key, out HotkeyOwner existing) && existing != HotkeyOwner.AutoMouse)
            {
                conflicts?.Add(Locale.T("Worker.Hotkey.Conflict") + $" ({Hotkey.GetHotkeyString(key)})");
                return false;
            }

            hotkeyList.Register(key, handler, key, false, true, HotkeyOwner.AutoMouse);
            return true;
        }

        private static void UnregisterOwnedKeyLocked(Keys key)
        {
            if (key == Keys.None || hotkeyList == null)
                return;

            if (hotkeyList.TryGetOwner(key, out HotkeyOwner existing) && existing == HotkeyOwner.AutoMouse)
                hotkeyList.UnRegister(key);
        }

        private static void SaveLocked()
        {
            Settings.AutoMouse = $"{_Interval}∫{(int)_LeftStartKey}∫{(int)_RightStartKey}∫{(int)_EndKey}∫{_Enabled}";
        }

        private static void Read()
        {
            lock (Sync)
            {
                string raw = Settings.AutoMouse ?? string.Empty;
                string[] text = raw.Split(new[] { "∫" }, StringSplitOptions.None);
                if (text.Length != 5)
                {
                    _Interval = DefaultIntervalMs;
                    _LeftStartKey = Keys.None;
                    _RightStartKey = Keys.None;
                    _EndKey = Keys.None;
                    _Enabled = false;
                    SaveLocked();
                    return;
                }

                if (!int.TryParse(text[0], out int interval) || interval <= 0)
                    interval = DefaultIntervalMs;
                _Interval = interval;

                _LeftStartKey = int.TryParse(text[1], out int left) ? (Keys)left : Keys.None;
                _RightStartKey = int.TryParse(text[2], out int right) ? (Keys)right : Keys.None;
                _EndKey = int.TryParse(text[3], out int end) ? (Keys)end : Keys.None;
                if (!bool.TryParse(text[4], out _Enabled))
                    _Enabled = false;
            }
        }

        private static void OnLeft(Keys vk)
        {
            lock (Sync)
            {
                if (!_Enabled) return;
                int interval = _Interval > 0 ? _Interval : DefaultIntervalMs;
                _IsRunning = true;
                RightTimer.Change(Timeout.Infinite, Timeout.Infinite);
                LeftTimer.Change(0, interval);
            }
        }

        private static void OnRight(Keys vk)
        {
            lock (Sync)
            {
                if (!_Enabled) return;
                int interval = _Interval > 0 ? _Interval : DefaultIntervalMs;
                _IsRunning = true;
                LeftTimer.Change(Timeout.Infinite, Timeout.Infinite);
                RightTimer.Change(0, interval);
            }
        }

        private static void Off(Keys vk)
        {
            lock (Sync)
            {
                if (!_Enabled) return;
                StopTimersLocked();
            }
        }

        private static void StopTimersLocked()
        {
            LeftTimer.Change(Timeout.Infinite, Timeout.Infinite);
            RightTimer.Change(Timeout.Infinite, Timeout.Infinite);
            _IsRunning = false;
        }

        internal static void CheckOff()
        {
            lock (Sync)
            {
                if (_IsRunning)
                    StopTimersLocked();
            }
        }
    }
}
