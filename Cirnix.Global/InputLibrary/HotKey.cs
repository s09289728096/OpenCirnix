using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

using static Cirnix.Global.Globals;
using static Cirnix.Global.NativeMethods;

namespace Cirnix.Global
{
    public enum HotkeyOwner
    {
        None = 0,
        SmartKey = 1,
        KeyRemap = 2,
        ChatHotkey = 3,
        AutoMouse = 4,
        BlockKey = 5
    }

    public sealed class HotkeyEntry
    {
        public Keys VirtualKey { get; }
        public bool BlockOnly { get; }
        public Action<Keys> Function { get; }
        public Keys TargetKey { get; }
        public bool Recall { get; }
        public bool OnlyInGame { get; }
        public HotkeyOwner Owner { get; }
        public bool Paused { get; }

        public HotkeyEntry(
            Keys virtualKey,
            bool blockOnly,
            Action<Keys> function,
            Keys targetKey,
            bool recall,
            bool onlyInGame,
            HotkeyOwner owner,
            bool paused = false)
        {
            VirtualKey = virtualKey;
            BlockOnly = blockOnly;
            Function = function;
            TargetKey = targetKey;
            Recall = recall;
            OnlyInGame = onlyInGame;
            Owner = owner;
            Paused = paused;
        }
    }

    public static class Hotkey
    {
        [Flags]
        private enum MouseFlags : uint
        {
            LBDOWN = 2,
            LBUP = 4,
            RBDOWN = 8,
            RBUP = 0x10,
            MBDOWN = 0x20,
            MBUP = 0x40,
            WHEEL = 0x800
        }

        [Flags]
        public enum SmartKey : int
        {
            None = int.MinValue,
            Q = 1,
            W = 2,
            E = 4,
            R = 8,
            T = 0x10,
            D = 0x20,
            F = 0x40,
            G = 0x80,
            A = 0x100,
            Z = 0x200,
            X = 0x400,
            C = 0x800,
            V = 0x1000
        }

        public static void SetSmartKey(Keys key, bool isUse)
        {
            int flag = (int)ConvertToSmartKey(key);
            if (flag == (int)SmartKey.None)
                return;

            bool current = (Settings.SmartKeyFlag & flag) == flag;
            if (current == isUse)
                return;

            Settings.SmartKeyFlag = isUse
                ? (Settings.SmartKeyFlag | flag)
                : (Settings.SmartKeyFlag & ~flag);

            if (isKeyReMapped(key))
            {
                Keys targetKey = GetRemapTarget(key);
                hotkeyList.UnRegister(key);
                if (isUse)
                    hotkeyList.Register(key, SmartKeyFunc, targetKey, false, true, HotkeyOwner.SmartKey);
                else if (targetKey != Keys.None)
                    hotkeyList.Register(key, KeyRemapping, targetKey, false, true, HotkeyOwner.KeyRemap);
            }
            else
            {
                hotkeyList.UnRegister(key);
                if (isUse)
                    hotkeyList.Register(key, SmartKeyFunc, key, false, true, HotkeyOwner.SmartKey);
            }
        }

        public static bool isSmartKey(Keys key)
        {
            int flag = (int)ConvertToSmartKey(key);
            return flag != (int)SmartKey.None && (Settings.SmartKeyFlag & flag) == flag;
        }

        public static SmartKey ConvertToSmartKey(Keys key)
        {
            switch (key)
            {
                case Keys.Q: return SmartKey.Q;
                case Keys.W: return SmartKey.W;
                case Keys.E: return SmartKey.E;
                case Keys.R: return SmartKey.R;
                case Keys.T: return SmartKey.T;
                case Keys.D: return SmartKey.D;
                case Keys.F: return SmartKey.F;
                case Keys.G: return SmartKey.G;
                case Keys.A: return SmartKey.A;
                case Keys.Z: return SmartKey.Z;
                case Keys.X: return SmartKey.X;
                case Keys.C: return SmartKey.C;
                case Keys.V: return SmartKey.V;
                default:     return SmartKey.None;
            }
        }

        public static bool IsCross = false;

        public static void SmartKeyFunc(Keys key)
        {
            keybd_event((byte)key, 0, 0, 0x21);
            keybd_event((byte)key, 0, 2, 0x21);
            Thread.Sleep(1);
            mouse_event((uint)(MouseFlags.LBDOWN | MouseFlags.LBUP), 0, 0, 0, 0);
            Thread.Sleep(1);
        }

        public static void BlockKeyFunc(Keys key, bool mode)
        {
            hotkeyList.SetBlockedKey(key, mode, out _);
        }

        public static string GetSendKeyString(Keys key)
        {
            switch (key)
            {
                case Keys.Back:        return "{BACKSPACE}";
                case Keys.Pause:       return "{BREAK}";
                case Keys.CapsLock:    return "{CAPSLOCK}";
                case Keys.Delete:      return "{DELETE}";
                case Keys.Down:        return "{DOWN}";
                case Keys.End:         return "{END}";
                case Keys.Enter:       return "{ENTER}";
                case Keys.Escape:      return "{ESC}";
                case Keys.Help:        return "{HELP}";
                case Keys.Home:        return "{HOME}";
                case Keys.Insert:      return "{INSERT}";
                case Keys.Left:        return "{LEFT}";
                case Keys.NumLock:     return "{NUMLOCK}";
                case Keys.PageDown:    return "{PGDN}";
                case Keys.PageUp:      return "{PGUP}";
                case Keys.PrintScreen: return "{PRTSC}";
                case Keys.Right:       return "{RIGHT}";
                case Keys.Scroll:      return "{SCROLLLOCK}";
                case Keys.Tab:         return "{TAB}";
                case Keys.Up:          return "{UP}";
                case Keys.F1:          return "{F1}";
                case Keys.F2:          return "{F2}";
                case Keys.F3:          return "{F3}";
                case Keys.F4:          return "{F4}";
                case Keys.F5:          return "{F5}";
                case Keys.F6:          return "{F6}";
                case Keys.F7:          return "{F7}";
                case Keys.F8:          return "{F8}";
                case Keys.F9:          return "{F9}";
                case Keys.F10:         return "{F10}";
                case Keys.F11:         return "{F11}";
                case Keys.F12:         return "{F12}";
                case Keys.F13:         return "{F13}";
                case Keys.F14:         return "{F14}";
                case Keys.F15:         return "{F15}";
                case Keys.F16:         return "{F16}";
                case Keys.Add:         return "{ADD}";
                case Keys.Subtract:    return "{SUBTRACT}";
                case Keys.Multiply:    return "{MULTIPLY}";
                case Keys.Divide:      return "{DIVIDE}";
            }
            return Control.IsKeyLocked(Keys.CapsLock) ? key.ToString().ToUpperInvariant() : key.ToString().ToLowerInvariant();
        }

        public static string GetHotkeyString(Keys key)
        {
            string numPad = Locale.T("Key.NumPadPrefix");
            switch (key)
            {
                case 0:                    return Locale.T("Key.None");
                case Keys.Escape:          return "Esc";
                case Keys.Scroll:          return "Scroll Lock";
                case Keys.Oemtilde:        return "` ~";
                case Keys.D1:              return "1 !";
                case Keys.D2:              return "2 @";
                case Keys.D3:              return "3 #";
                case Keys.D4:              return "4 $";
                case Keys.D5:              return "5 %";
                case Keys.D6:              return "6 ^";
                case Keys.D7:              return "7 &&";
                case Keys.D8:              return "8 *";
                case Keys.D9:              return "9 (";
                case Keys.D0:              return "0 )";
                case Keys.OemMinus:        return "- _";
                case Keys.Oemplus:         return "= +";
                case Keys.Back:            return "Backspace";
                case Keys.NumLock:         return "Num Lock";
                case Keys.Divide:          return numPad + "/";
                case Keys.Multiply:        return numPad + "*";
                case Keys.Subtract:        return numPad + "-";
                case Keys.Add:             return numPad + "+";
                case Keys.NumPad1:         return numPad + "1";
                case Keys.NumPad2:         return numPad + "2";
                case Keys.NumPad3:         return numPad + "3";
                case Keys.NumPad4:         return numPad + "4";
                case Keys.NumPad5:         return numPad + "5";
                case Keys.NumPad6:         return numPad + "6";
                case Keys.NumPad7:         return numPad + "7";
                case Keys.NumPad8:         return numPad + "8";
                case Keys.NumPad9:         return numPad + "9";
                case Keys.NumPad0:         return numPad + "0";
                case Keys.Decimal:         return numPad + ".";
                case Keys.OemOpenBrackets: return "[ {";
                case Keys.Oem6:            return "] }";
                case Keys.Oem5:            return "\\ |";
                case Keys.Oem1:            return "; :";
                case Keys.Oem7:            return "' \"";
                case Keys.Oemcomma:        return ", <";
                case Keys.OemPeriod:       return ". >";
                case Keys.OemQuestion:     return "/ ?";
                case Keys.KanaMode:        return Locale.T("Key.KanaMode");
                case Keys.Apps:            return Locale.T("Key.Apps");
                case Keys.HanjaMode:       return Locale.T("Key.HanjaMode");
                case Keys.Left:            return "←";
                case Keys.Up:              return "↑";
                case Keys.Right:           return "→";
                case Keys.Down:            return "↓";
                case Keys.Capital:         return "Caps Lock";
            }
            return key.ToString();
        }

        private static Keys GetRemapTarget(Keys key)
        {
            if ((Keys)Settings.KeyMap7 == key) return Keys.NumPad7;
            if ((Keys)Settings.KeyMap8 == key) return Keys.NumPad8;
            if ((Keys)Settings.KeyMap4 == key) return Keys.NumPad4;
            if ((Keys)Settings.KeyMap5 == key) return Keys.NumPad5;
            if ((Keys)Settings.KeyMap1 == key) return Keys.NumPad1;
            if ((Keys)Settings.KeyMap2 == key) return Keys.NumPad2;
            return Keys.None;
        }

        public static bool isKeyReMapped(Keys key)
        {
            int keyInt = (int)key;
            if (keyInt == 0) return false;
            return keyInt == Settings.KeyMap7
                || keyInt == Settings.KeyMap8
                || keyInt == Settings.KeyMap4
                || keyInt == Settings.KeyMap5
                || keyInt == Settings.KeyMap1
                || keyInt == Settings.KeyMap2;
        }

        public static bool RegisterReMappedKey(Keys hotkey, Keys key)
        {
            if (hotkey == Keys.None || hotkeyList.IsRegistered(hotkey)) return false;
            switch (key)
            {
                case Keys.NumPad7: Settings.KeyMap7 = (int)hotkey; break;
                case Keys.NumPad8: Settings.KeyMap8 = (int)hotkey; break;
                case Keys.NumPad4: Settings.KeyMap4 = (int)hotkey; break;
                case Keys.NumPad5: Settings.KeyMap5 = (int)hotkey; break;
                case Keys.NumPad1: Settings.KeyMap1 = (int)hotkey; break;
                case Keys.NumPad2: Settings.KeyMap2 = (int)hotkey; break;
                default: return false;
            }
            hotkeyList.Register(hotkey, KeyRemapping, key, false, true, HotkeyOwner.KeyRemap);
            return true;
        }

        public static bool UnRegisterReMappedKey(Keys key)
        {
            if (isKeyReMapped(key))
                return hotkeyList.UnRegister(key);

            return hotkeyList.RemoveByTargetKey(key) > 0;
        }

        public static void KeyRemapping(Keys key)
        {
            keybd_event((byte)key, 0, 0, 0x21);
            keybd_event((byte)key, 0, 2, 0x21);
            Thread.Sleep(1);
        }
    }

    public sealed class HotkeyComponent
    {
        public Keys vk { get; private set; }
        public bool recall { get; private set; }
        public bool onlyInGame { get; private set; }
        public Action<Keys> function { get; private set; }
        public Keys fk { get; private set; }
        public bool blockOnly { get; private set; }
        public HotkeyOwner owner { get; private set; }
        internal int id { get; private set; }
        internal bool paused { get; set; }

        internal HotkeyComponent(
            Keys vk,
            bool recall,
            bool onlyInGame,
            Action<Keys> function,
            Keys fk,
            int id,
            bool blockOnly = false,
            HotkeyOwner owner = HotkeyOwner.None)
        {
            this.vk = vk;
            this.recall = recall;
            this.onlyInGame = onlyInGame;
            this.function = function;
            this.fk = fk;
            this.id = id;
            this.blockOnly = blockOnly;
            this.owner = owner;
        }
    }

    public sealed class HotkeyList : List<HotkeyComponent>
    {
        private readonly object _sync = new object();
        private HotkeyEntry[] _snapshot = new HotkeyEntry[256];
        private int _seq = 0;

        public HotkeyEntry GetEntry(int vkCode)
        {
            if ((uint)vkCode >= 256u) return null;
            return Volatile.Read(ref _snapshot)[vkCode];
        }

        public bool TryGetOwner(Keys key, out HotkeyOwner owner)
        {
            HotkeyEntry entry = GetEntry((int)key);
            if (entry != null && entry.Owner != HotkeyOwner.None)
            {
                owner = entry.Owner;
                return true;
            }
            owner = HotkeyOwner.None;
            return false;
        }

        public bool SetBlockedKey(Keys key, bool enabled, out HotkeyOwner conflictOwner)
        {
            conflictOwner = HotkeyOwner.None;
            int vk = (int)key;
            if ((uint)vk >= 256u) return false;

            lock (_sync)
            {
                HotkeyComponent existing = FindLast(item => item.vk == key);
                if (enabled)
                {
                    if (existing != null && existing.owner != HotkeyOwner.BlockKey)
                    {
                        conflictOwner = existing.owner;
                        return false;
                    }
                    if (existing != null && existing.owner == HotkeyOwner.BlockKey && existing.blockOnly && !existing.paused)
                    {
                        return true;
                    }

                    RemoveAll(item => item.vk == key);
                    Add(new HotkeyComponent(key, false, true, null, Keys.None, _seq++, blockOnly: true, owner: HotkeyOwner.BlockKey));
                    PublishSnapshotLocked();
                    return true;
                }

                if (existing != null && existing.owner != HotkeyOwner.BlockKey)
                {
                    conflictOwner = existing.owner;
                    return true;
                }

                int removed = RemoveAll(item => item.vk == key && item.owner == HotkeyOwner.BlockKey);
                if (removed > 0)
                    PublishSnapshotLocked();
                return true;
            }
        }

        public void Register(Keys vk, Action<Keys> function, Keys fk, bool recall = false, bool onlyInGame = true)
        {
            HotkeyOwner inferred = InferOwner(function, fk);
            Register(vk, function, fk, recall, onlyInGame, inferred);
        }

        public void Register(Keys vk, Action<Keys> function, Keys fk, bool recall, bool onlyInGame, HotkeyOwner owner)
        {
            if (vk == Keys.None) return;
            lock (_sync)
            {
                bool blockOnly = owner == HotkeyOwner.BlockKey && fk == Keys.None;
                RemoveAll(item => item.vk == vk);
                Add(new HotkeyComponent(vk, recall, onlyInGame, blockOnly ? null : function, fk, _seq++, blockOnly, owner));
                PublishSnapshotLocked();
            }
        }

        public bool IsRegistered(Keys vk)
        {
            return GetEntry((int)vk) != null;
        }

        public void Pause(Keys vk)
        {
            lock (_sync)
            {
                bool changed = false;
                for (int i = 0; i < Count; i++)
                {
                    if (this[i].vk == vk && !this[i].paused)
                    {
                        this[i].paused = true;
                        changed = true;
                    }
                }
                if (changed) PublishSnapshotLocked();
            }
        }

        public void Resume(Keys vk)
        {
            lock (_sync)
            {
                bool changed = false;
                for (int i = 0; i < Count; i++)
                {
                    if (this[i].vk == vk && this[i].paused)
                    {
                        this[i].paused = false;
                        changed = true;
                    }
                }
                if (changed) PublishSnapshotLocked();
            }
        }

        public bool UnRegister(Keys vk)
        {
            lock (_sync)
            {
                int removed = RemoveAll(item => item.vk == vk);
                if (removed > 0)
                {
                    PublishSnapshotLocked();
                    return true;
                }
                return false;
            }
        }

        public int RemoveByTargetKey(Keys fk)
        {
            lock (_sync)
            {
                int removed = RemoveAll(item => item.fk == fk && item.owner == HotkeyOwner.KeyRemap);
                if (removed == 0)
                    removed = RemoveAll(item => item.fk == fk);
                if (removed > 0)
                    PublishSnapshotLocked();
                return removed;
            }
        }

        public void ClearAll()
        {
            lock (_sync)
            {
                Clear();
                PublishSnapshotLocked();
            }
        }

        public void RebuildSnapshot()
        {
            lock (_sync)
            {
                PublishSnapshotLocked();
            }
        }

        private static HotkeyOwner InferOwner(Action<Keys> function, Keys fk)
        {
            if (function == Hotkey.SmartKeyFunc) return HotkeyOwner.SmartKey;
            if (function == Hotkey.KeyRemapping)
                return fk == Keys.None ? HotkeyOwner.BlockKey : HotkeyOwner.KeyRemap;
            return HotkeyOwner.ChatHotkey;
        }

        private void PublishSnapshotLocked()
        {
            HotkeyEntry[] next = new HotkeyEntry[256];
            for (int i = 0; i < Count; i++)
            {
                HotkeyComponent item = this[i];
                int vk = (int)item.vk;
                if ((uint)vk >= 256u) continue;
                next[vk] = new HotkeyEntry(
                    item.vk,
                    item.blockOnly,
                    item.function,
                    item.fk,
                    item.recall,
                    item.onlyInGame,
                    item.owner,
                    item.paused);
            }
            Volatile.Write(ref _snapshot, next);
        }
    }
}
