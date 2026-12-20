using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

using Cirnix.Global;

using static Cirnix.Global.Globals;
using static Cirnix.Memory.Message;

namespace Cirnix.Worker
{
    public sealed class ChatHotkey
    {
        public string ChatMessage { get; set; }
        public Keys Hotkey { get; set; }
        public bool IsRegisted { get; set; }

        internal ChatHotkey()
        {
            ChatMessage = string.Empty;
            Hotkey = Keys.None;
            IsRegisted = false;
        }
    }

    public sealed class ChatHotkeyList : List<ChatHotkey>
    {
        private const int SlotCount = 10;
        private readonly object _sync = new object();

        internal ChatHotkeyList()
        {
            Read();
        }

        public void Save()
        {
            lock (_sync)
            {
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < Count; i++)
                {
                    if (i > 0) builder.Append("∫");
                    builder.AppendFormat("{0}∫{1}∫{2}", this[i].ChatMessage ?? string.Empty, (int)this[i].Hotkey, this[i].IsRegisted);
                }
                Settings.HotkeyChat = builder.ToString();
            }
        }

        private void Read()
        {
            lock (_sync)
            {
                Clear();
                string raw = Settings.HotkeyChat ?? string.Empty;
                string[] text = raw.Split(new[] { "∫" }, StringSplitOptions.None);
                for (int i = 0; i < SlotCount; i++)
                {
                    ChatHotkey slot = new ChatHotkey();
                    int baseIdx = i * 3;
                    if (baseIdx + 2 < text.Length)
                    {
                        slot.ChatMessage = text[baseIdx] ?? string.Empty;
                        if (int.TryParse(text[baseIdx + 1], out int vk))
                            slot.Hotkey = (Keys)vk;
                        if (bool.TryParse(text[baseIdx + 2], out bool isRegistered))
                            slot.IsRegisted = isRegistered;
                    }
                    Add(slot);
                }
            }
        }

        internal void RegisterConfiguredHotkeys(List<string> conflicts)
        {
            lock (_sync)
            {
                if (hotkeyList == null) return;
                for (int i = 0; i < Count; i++)
                {
                    ChatHotkey slot = this[i];
                    if (!slot.IsRegisted || slot.Hotkey == Keys.None) continue;
                    if (!TryRegisterLocked(i, out _))
                    {
                        conflicts?.Add(Locale.T("Worker.Hotkey.Conflict") + $" ({Hotkey.GetHotkeyString(slot.Hotkey)})");
                    }
                }
            }
        }

        public bool IsKeyRegisted(int index)
        {
            lock (_sync)
            {
                return index >= 0 && index < Count && this[index].Hotkey != Keys.None;
            }
        }

        public bool Register(int index)
        {
            lock (_sync)
            {
                if (!TryRegisterLocked(index, out _))
                    return false;
                this[index].IsRegisted = true;
                return true;
            }
        }

        private bool TryRegisterLocked(int index, out HotkeyOwner conflictOwner)
        {
            conflictOwner = HotkeyOwner.None;
            if (hotkeyList == null || index < 0 || index >= Count)
                return false;

            ChatHotkey entry = this[index];
            if (entry.Hotkey == Keys.None)
                return false;

            if (hotkeyList.TryGetOwner(entry.Hotkey, out conflictOwner))
                return false;

            hotkeyList.Register(
                entry.Hotkey,
                vk => SendMsg(false, entry.ChatMessage ?? string.Empty),
                entry.Hotkey,
                false,
                false,
                HotkeyOwner.ChatHotkey);
            return true;
        }

        public bool UnRegister(int index)
        {
            lock (_sync)
            {
                if (hotkeyList == null || index < 0 || index >= Count)
                    return false;

                ChatHotkey entry = this[index];
                if (entry.Hotkey == Keys.None)
                {
                    entry.IsRegisted = false;
                    return false;
                }

                if (!hotkeyList.TryGetOwner(entry.Hotkey, out HotkeyOwner owner) || owner != HotkeyOwner.ChatHotkey)
                    return false;

                hotkeyList.UnRegister(entry.Hotkey);
                entry.IsRegisted = false;
                return true;
            }
        }
    }
}
