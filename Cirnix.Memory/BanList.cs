using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;

using Cirnix.Global;

using static Cirnix.Memory.Component;
using static Cirnix.Memory.Message;

namespace Cirnix.Memory
{
    public static class BanList
    {
        private const int EntrySize = 142;
        private const int ScanBufferSize = 3000;
        private const int IpOffsetInEntry = 92;
        private const int NameOffsetInEntry = 125;

        private static readonly byte[] SearchPattern = { 0x1B, 0xA3, 0x1E, 0x0F, 0x1B };
        private static readonly object _banLock = new object();
        private static readonly List<BanlistModel> _banList = new List<BanlistModel>();
        private static readonly Dictionary<string, BanlistModel> _idIndex = new Dictionary<string, BanlistModel>(StringComparer.OrdinalIgnoreCase);
        private static BanlistModel[] _ipPrefixSnapshot = Array.Empty<BanlistModel>();

        internal static IntPtr Offset = IntPtr.Zero;

        static BanList()
        {
            WarcraftReset += () => Offset = IntPtr.Zero;
        }

        private static bool GetOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                Offset = IntPtr.Zero;
                return false;
            }
            return TryResolveCachedNode(ref Offset, StormDllOffset + 0x5809C, SearchPattern);
        }

        public static async Task CheckBanList()
        {
            if (!GetOffset()) return;
            byte[] scanBuffer = new byte[ScanBufferSize];
            if (!TryReadBytes(Offset, scanBuffer, scanBuffer.Length)) return;

            List<byte[]> entries = CheckArea(scanBuffer, scanBuffer.Length);
            SendMsg(true, Locale.T("Memory.BanList.ScanningUsers"));
            byte[] ipBytes = new byte[4];
            foreach (byte[] entry in entries)
            {
                Array.Copy(entry, IpOffsetInEntry, ipBytes, 0, 4);
                IPAddress ipaddress = new IPAddress(ipBytes);
                string playerId = StringFromArray(entry, NameOffsetInEntry);

                BanlistModel match = Matching(ipaddress.ToString(), playerId);
                if (match != null)
                {
                    SendMsg(true, Locale.T("Memory.BanList.FoundUser", playerId, ipaddress));
                    await Task.Delay(300).ConfigureAwait(false);
                    SendMsg(true, Locale.T("Memory.BanList.Reason", match.Reason));
                }
                await Task.Delay(300).ConfigureAwait(false);
            }
            SendMsg(true, Locale.T("Memory.BanList.ScanComplete"));
        }

        public static async Task IPAddrMaching()
        {
            if (!GetOffset()) return;
            byte[] scanBuffer = new byte[ScanBufferSize];
            if (!TryReadBytes(Offset, scanBuffer, scanBuffer.Length)) return;

            List<byte[]> entries = CheckArea(scanBuffer, scanBuffer.Length);
            byte[] ipBytes = new byte[4];
            foreach (byte[] entry in entries)
            {
                Array.Copy(entry, IpOffsetInEntry, ipBytes, 0, 4);
                string playerId = StringFromArray(entry, NameOffsetInEntry);
                SendMsg(true, Locale.T("Memory.BanList.UserIpEntry", playerId, new IPAddress(ipBytes)));
                await Task.Delay(300).ConfigureAwait(false);
            }
        }

        internal static string StringFromArray(byte[] data, int offset)
        {
            if (data == null || offset < 0 || offset >= data.Length)
                return string.Empty;

            int end = offset;
            while (end < data.Length && data[end] != 0)
                end++;

            if (end <= offset) return string.Empty;
            return Encoding.UTF8.GetString(data, offset, end - offset);
        }

        internal static List<byte[]> CheckArea(byte[] tmp, int validLength = -1)
        {
            List<byte[]> list = new List<byte[]>();
            if (tmp == null) return list;
            int length = validLength < 0 ? tmp.Length : Math.Min(validLength, tmp.Length);
            int maxStart = length - EntrySize;
            for (int i = 0; i <= maxStart; i++)
            {
                if (tmp[i] == 255 && tmp[i + 1] == 255 && tmp[i + 2] == 255 && tmp[i + 3] == 255)
                {
                    byte[] entry = new byte[EntrySize];
                    Array.Copy(tmp, i, entry, 0, EntrySize);
                    list.Add(entry);
                    i += EntrySize - 1;
                }
            }
            return list;
        }

        public static void Add(string ID, string IP, string Reason)
        {
            Add(new BanlistModel
            {
                ID = ID,
                IP = IP,
                Reason = Reason
            });
        }

        public static void Add(BanlistModel data)
        {
            if (data == null) return;
            lock (_banLock)
            {
                _banList.Add(data);
                if (!string.IsNullOrEmpty(data.ID) && !_idIndex.ContainsKey(data.ID))
                    _idIndex[data.ID] = data;
                if (!string.IsNullOrEmpty(data.IP))
                    RebuildIpSnapshotLocked();
            }
        }

        public static void ReplaceAll(IEnumerable<BanlistModel> items)
        {
            lock (_banLock)
            {
                _banList.Clear();
                _idIndex.Clear();
                if (items != null)
                {
                    foreach (BanlistModel item in items)
                    {
                        if (item == null) continue;
                        _banList.Add(item);
                        if (!string.IsNullOrEmpty(item.ID) && !_idIndex.ContainsKey(item.ID))
                            _idIndex[item.ID] = item;
                    }
                }
                RebuildIpSnapshotLocked();
            }
        }

        public static void Clear()
        {
            lock (_banLock)
            {
                _banList.Clear();
                _idIndex.Clear();
                _ipPrefixSnapshot = Array.Empty<BanlistModel>();
            }
        }

        private static void RebuildIpSnapshotLocked()
        {
            List<BanlistModel> withIp = new List<BanlistModel>();
            for (int i = 0; i < _banList.Count; i++)
            {
                BanlistModel item = _banList[i];
                if (!string.IsNullOrEmpty(item.IP))
                    withIp.Add(item);
            }
            _ipPrefixSnapshot = withIp.Count == 0 ? Array.Empty<BanlistModel>() : withIp.ToArray();
        }

        public static BanlistModel Matching(string ip, string id)
        {
            BanlistModel[] ipSnapshot;
            lock (_banLock)
            {
                if (!string.IsNullOrEmpty(id) && _idIndex.TryGetValue(id, out BanlistModel idMatch))
                    return idMatch;
                ipSnapshot = _ipPrefixSnapshot;
            }

            if (!string.IsNullOrEmpty(ip))
            {
                for (int i = 0; i < ipSnapshot.Length; i++)
                {
                    BanlistModel entry = ipSnapshot[i];
                    if (ip.IndexOf(entry.IP, StringComparison.Ordinal) != -1)
                        return entry;
                }
            }
            return null;
        }
    }

    public static class SaveBanlistUsers
    {
        public static bool TryLoad(out List<BanlistModel> data, out bool fileMissing)
            => SaveLoad.TryLoad("Banlist", out data, out fileMissing);

        public static List<BanlistModel> Load()
            => SaveLoad.TryLoad("Banlist", out List<BanlistModel> data, out _) ? data : null;

        public static void Save(List<BanlistModel> data) => SaveLoad.Save("Banlist", data);

        public static bool TryLoadUseBanlist(out bool enabled, out bool fileMissing)
            => SaveLoad.TryLoad("UseBanlist", out enabled, out fileMissing);

        public static bool Load2()
            => SaveLoad.TryLoad("UseBanlist", out bool enabled, out _) && enabled;

        public static void Save2(bool data) => SaveLoad.Save("UseBanlist", data);
    }
}
