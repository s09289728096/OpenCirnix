using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Global.ServerStatus;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace Cirnix.Forms.ServerStatus
{
    internal partial class RoomListStatistics : DraggableLabelForm, ILocalizable
    {
        private static readonly Font DefaultChartFont = new Font("Malgun Gothic", 8F);
        private const int MaxElement = 18;

        private readonly DataPointCollection _points;
        private readonly ToolTip _toolTip = new ToolTip();
        private RoomListSnapshot _currentSnapshot;
        private bool _eventsDetached;

        internal RoomListStatistics()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            StatisticsChart.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            StatisticsChart.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            StatisticsChart.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            _points = StatisticsChart.Series[0].Points;
            _currentSnapshot = RoomListService.LatestSnapshot;

            Locale.LanguageChanged += OnLanguageChanged;
            RoomListService.SnapshotUpdated += OnSnapshotUpdated;

            ApplyLocale();
        }

        private bool IsMapStandard => RB_Map.Checked;

        public void ApplyLocale()
        {
            string title = Locale.T("RoomStats.Title");
            Text = title;
            Label_Title.Text = title;
            groupBox1.Text = Locale.T("RoomStats.GroupCriteria");
            RB_Map.Text = Locale.T("RoomStats.RadioMap");
            RB_Player.Text = Locale.T("RoomStats.RadioPlayer");
            CB_IgnoreVersion.Text = Locale.T("RoomStats.CBIgnoreVersion");
            CB_DisplayAll.Text = Locale.T("RoomStats.CBDisplayAll");
            label1.Text = Locale.T("RoomStats.LabelOpenRooms");
            label2.Text = Locale.T("RoomStats.LabelPlayerCount");
            label4.Text = Locale.T("RoomStats.LabelOnlineUsers");

            RenderStatistics();
        }

        private void RoomListStatistics_Shown(object sender, EventArgs e)
        {
            _currentSnapshot = RoomListService.LatestSnapshot;
            RenderStatistics();
        }

        private void OnLanguageChanged()
        {
            RunOnUiThread(ApplyLocale);
        }

        private void OnSnapshotUpdated(RoomListSnapshot snapshot, RoomListDiff diff)
        {
            RunOnUiThread(() =>
            {
                _currentSnapshot = snapshot;
                RenderStatistics();
            });
        }

        private void RunOnUiThread(Action action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
                return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed || Disposing)
                        return;
                    action();
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void DetachEvents()
        {
            if (_eventsDetached)
                return;
            _eventsDetached = true;
            Locale.LanguageChanged -= OnLanguageChanged;
            RoomListService.SnapshotUpdated -= OnSnapshotUpdated;
        }

        private void RoomStatisticsRefresh(object sender, EventArgs e)
        {
            RenderStatistics();
        }

        private void RenderStatistics()
        {
            _points.Clear();

            RoomListSnapshot snapshot = _currentSnapshot;
            if (snapshot == null || snapshot.Rooms == null || snapshot.Rooms.Count == 0)
            {
                Label_TotalRoom.Text = "0";
                Label_Players.Text = "0";
                Label_TotalPlayers.Text = snapshot != null && snapshot.TotalOnlineUsers.HasValue
                    ? snapshot.TotalOnlineUsers.Value.ToString()
                    : Locale.T("RoomStats.Unknown");
                _toolTip.SetToolTip(Label_TotalPlayers, BuildSummaryTooltip(snapshot, 0, 0));
                return;
            }

            List<RoomEntry> deduplicatedRooms = DeduplicateRooms(snapshot.Rooms);
            List<MapStat> stat = new List<MapStat>();
            Dictionary<string, MapStat> statByKey = new Dictionary<string, MapStat>(StringComparer.OrdinalIgnoreCase);

            int totalPlayers = 0;
            int totalRooms = deduplicatedRooms.Count;
            string unknownLabel = Locale.T("RoomStats.Unknown");

            for (int i = 0; i < deduplicatedRooms.Count; i++)
            {
                RoomEntry room = deduplicatedRooms[i];
                int players = room.CurrentPlayers;
                totalPlayers += players;

                string rawMapName = string.IsNullOrWhiteSpace(room.MapFileName)
                    ? string.Empty
                    : room.MapFileName.Trim();
                bool isUnknownMap = rawMapName.Length == 0;
                string groupKey = isUnknownMap ? "\0__UNKNOWN__" : rawMapName;
                string displayName = isUnknownMap ? unknownLabel : RoomEntry.StripExtension(rawMapName);

                int increment = IsMapStandard ? 1 : players;
                if (statByKey.TryGetValue(groupKey, out MapStat existing))
                {
                    existing.Count += increment;
                }
                else
                {
                    MapStat added = new MapStat(displayName, increment, isSynthetic: isUnknownMap);
                    statByKey[groupKey] = added;
                    stat.Add(added);
                }
            }

            if (CB_IgnoreVersion.Checked)
            {
                MergeByVersionPrefix(stat);
            }

            stat.Sort((a, b) => b.Count.CompareTo(a.Count));

            int? onlineUsers = snapshot.TotalOnlineUsers;
            bool addChannel = CB_DisplayAll.Checked
                && !IsMapStandard
                && onlineUsers.HasValue
                && onlineUsers.Value > totalPlayers;

            int reservedSlots = addChannel ? 1 : 0;
            int maxMapSlots = MaxElement - reservedSlots;
            int otherCount = 0;

            if (stat.Count > maxMapSlots)
            {
                int keepCount = Math.Max(0, maxMapSlots - 1);
                for (int i = keepCount; i < stat.Count; i++)
                    otherCount += stat[i].Count;
                stat.RemoveRange(keepCount, stat.Count - keepCount);
            }

            if (otherCount > 0)
            {
                stat.Add(new MapStat(Locale.T("RoomStats.OtherMaps"), otherCount, isSynthetic: true));
            }

            if (addChannel)
            {
                stat.Add(new MapStat(Locale.T("RoomStats.Channel"), onlineUsers.Value - totalPlayers, isSynthetic: true));
            }

            int denominator = IsMapStandard
                ? totalRooms
                : (addChannel ? onlineUsers.Value : totalPlayers);

            int rank = 0;
            int realRank = 0;
            int prevValue = -1;

            for (int i = 0; i < stat.Count; i++)
            {
                MapStat item = stat[i];
                if (item.Count <= 0)
                    continue;

                DataPoint dp = new DataPoint();
                dp.SetValueY(item.Count);
                realRank++;
                if (prevValue != item.Count)
                {
                    prevValue = item.Count;
                    rank = realRank;
                }

                double pct = denominator > 0 ? ((double)item.Count / denominator) * 100.0 : 0.0;
                dp.LegendText = $"{rank}. {item.DisplayName} ({pct:0.##}%)";
                dp.Font = DefaultChartFont;
                dp.IsValueShownAsLabel = true;
                _points.Add(dp);
            }

            Label_Players.Text = totalPlayers.ToString();
            Label_TotalRoom.Text = totalRooms.ToString();
            Label_TotalPlayers.Text = onlineUsers.HasValue
                ? onlineUsers.Value.ToString()
                : Locale.T("RoomStats.Unknown");
            _toolTip.SetToolTip(Label_TotalPlayers, BuildSummaryTooltip(snapshot, totalRooms, totalPlayers));
        }

        private static List<RoomEntry> DeduplicateRooms(IReadOnlyList<RoomEntry> rooms)
        {
            List<RoomEntry> result = new List<RoomEntry>(rooms.Count);
            HashSet<string> botRoomNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Include all Bot rooms first (they carry full map names and rosters).
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomEntry room = rooms[i];
                if (room == null || room.Source != RoomSource.Bot)
                    continue;

                result.Add(room);
                string trimmedName = room.Name != null ? room.Name.Trim() : string.Empty;
                if (trimmedName.Length > 0)
                    botRoomNames.Add(trimmedName);
            }

            // Include PvPGN rooms only if they do not duplicate an existing Bot room by name.
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomEntry room = rooms[i];
                if (room == null || room.Source != RoomSource.Pvpgn)
                    continue;

                string trimmedName = room.Name != null ? room.Name.Trim() : string.Empty;
                if (trimmedName.Length > 0 && botRoomNames.Contains(trimmedName))
                    continue;

                result.Add(room);
            }

            return result;
        }

        private static void MergeByVersionPrefix(List<MapStat> stat)
        {
            stat.Sort((a, b) => b.Count.CompareTo(a.Count));

            for (int i = 0; i < stat.Count; i++)
            {
                if (stat[i].IsSynthetic)
                    continue;

                string first = NormalizeVersionPrefix(stat[i].DisplayName, 5);
                if (first.Length == 0)
                    continue;

                for (int j = i + 1; j < stat.Count;)
                {
                    if (stat[j].IsSynthetic)
                    {
                        j++;
                        continue;
                    }

                    string second = stat[j].DisplayName ?? string.Empty;
                    if (second.Length > 2 && second[second.Length - 2] == '~')
                        second = second.Substring(0, second.Length - 2);

                    if (second.Length >= first.Length
                        && first.Equals(second.Substring(0, first.Length), StringComparison.OrdinalIgnoreCase))
                    {
                        stat[i].Count += stat[j].Count;
                        stat.RemoveAt(j);
                        continue;
                    }
                    j++;
                }
            }
        }

        private static string NormalizeVersionPrefix(string name, int maxLength)
        {
            if (string.IsNullOrEmpty(name))
                return string.Empty;

            string trimmed = name.Trim();
            if (trimmed.Length > 2 && trimmed[trimmed.Length - 2] == '~')
                trimmed = trimmed.Substring(0, trimmed.Length - 2);

            return trimmed.Length > maxLength ? trimmed.Substring(0, maxLength) : trimmed;
        }

        private static string BuildSummaryTooltip(RoomListSnapshot snapshot, int totalRooms, int totalPlayers)
        {
            if (snapshot == null)
                return Locale.T("RoomStats.Unknown");

            int activeBots = 0;
            int totalBots = snapshot.Bots != null ? snapshot.Bots.Count : 0;
            for (int i = 0; i < totalBots; i++)
            {
                if (snapshot.Bots[i] != null && snapshot.Bots[i].IsOnline)
                    activeBots++;
            }

            string botSummary = totalBots > 0
                ? $"{Locale.T("RoomList.SourceBot")}: {activeBots}/{totalBots}"
                : Locale.T("RoomList.SourceBot") + ": 0";
            string trackedSummary = $"{Locale.T("RoomStats.LabelOpenRooms")} {totalRooms}, {Locale.T("RoomStats.LabelPlayerCount")} {totalPlayers}";
            return $"{botSummary}\n{trackedSummary}";
        }

        private void RoomListStatistics_FormClosing(object sender, FormClosingEventArgs e)
        {
            DetachEvents();
        }

        private sealed class MapStat
        {
            public string DisplayName { get; }
            public int Count { get; set; }
            public bool IsSynthetic { get; }

            public MapStat(string displayName, int count = 1, bool isSynthetic = false)
            {
                DisplayName = displayName ?? string.Empty;
                Count = count;
                IsSynthetic = isSynthetic;
            }
        }
    }
}
