using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Global.ServerStatus;
using Cirnix.Memory;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Cirnix.Forms.Component;

namespace Cirnix.Forms.ServerStatus
{
    internal sealed partial class RoomListForm : DraggableLabelForm, ILocalizable
    {
        private static readonly string StartFilterLogPath = Path.Combine(Application.StartupPath, "CirnixStartFilter.log");

        // Cached static GDI resources for OwnerDrawFixed rendering (zero allocations/leaks per DrawItem).
        private static readonly SolidBrush LobbyTextBrush = new SolidBrush(Color.Black);
        private static readonly SolidBrush FullTextBrush = new SolidBrush(Color.DarkOrange);
        private static readonly SolidBrush LoadingTextBrush = new SolidBrush(Color.BlueViolet);
        private static readonly SolidBrush PlayingTextBrush = new SolidBrush(Color.Crimson);
        private static readonly SolidBrush UnknownTextBrush = new SolidBrush(Color.SlateGray);
        private static readonly SolidBrush StaleTextBrush = new SolidBrush(Color.DimGray);
        private static readonly SolidBrush StaleBgBrush = new SolidBrush(Color.FromArgb(245, 240, 230));
        private static readonly SolidBrush PvpgnBgBrush = new SolidBrush(Color.FromArgb(238, 244, 255));
        private static readonly StringFormat RoomItemFormat = new StringFormat(StringFormatFlags.NoWrap)
        {
            Trimming = StringTrimming.EllipsisCharacter,
            LineAlignment = StringAlignment.Center
        };

        private static readonly TimeSpan ClipboardNoticeDuration = TimeSpan.FromSeconds(6);

        private RoomListStatistics _statistics;
        private RoomListSnapshot _displayedSnapshot;
        private RoomEntry _currentRoom;
        private string _loadedMapFileName;
        private string _filterMapName;
        private bool _isMapSearch;
        private bool _isSearchResult;
        private bool _isJoining;
        private bool _isRefreshing;
        private bool _pollingStarted;
        private bool _eventsDetached;
        private bool _ownsMapImage;
        private bool _suppressSelectionEvents;
        private Image _unknownImage;
        private CancellationTokenSource _thumbnailCts;
        private DateTimeOffset _noticeExpiresAtUtc = DateTimeOffset.MinValue;
        private string _transientNoticeText;
        private Color _transientNoticeColor = Color.DimGray;

        public RoomListForm(string searchText = null)
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);

            _unknownImage = Properties.Resources.Unknown;
            MapImage.InitialImage = _unknownImage;
            MapImage.ErrorImage = _unknownImage;

            CB_DisplayAll.Visible = true;
            CB_DisplayAll.Checked = true;
            CB_ShowPrivate.Visible = false;

            TB_Search.Text = searchText ?? string.Empty;
            RoomList.Items.Clear();
            ReleaseFormInfo();

            Locale.LanguageChanged += OnLanguageChanged;
            ApplyLocale();
        }

        public void ApplySearchFilter(string searchText)
        {
            if (IsDisposed || Disposing)
                return;

            string target = searchText ?? string.Empty;
            _isMapSearch = false;
            Label_Search.Text = Locale.T("RoomList.FilterRoom");

            if (string.Equals(TB_Search.Text, target, StringComparison.Ordinal))
            {
                RebuildRoomList();
            }
            else
            {
                TB_Search.Text = target;
            }
        }

        public void ApplyLocale()
        {
            string title = Locale.T("RoomList.Title");
            Text = title;
            Label_Title.Text = title;

            CB_RealTimeSet.Text = Locale.T("RoomList.CBRealTime");
            CB_DisplayAll.Text = Locale.T("RoomList.CBDisplayAll");
            CB_ShowPrivate.Text = Locale.T("RoomList.CBShowPrivate");
            BTN_Refresh.Text = Locale.T("RoomList.BtnRefresh");
            Label_Search.Text = _isMapSearch ? Locale.T("RoomList.FilterMap") : Locale.T("RoomList.FilterRoom");
            Label_WaitRoom.Text = Locale.T("RoomList.LabelWaitRoom");
            Label_Room.Text = Locale.T("RoomList.LabelRoom");
            Label_RegDate.Text = Locale.T("RoomList.LabelRegDate");
            Label_StartTime.Text = Locale.T("RoomList.LabelStartTime");
            Label_Current.Text = Locale.T("RoomList.LabelCurrent");
            Label_Player.Text = Locale.T("RoomList.LabelPlayer");
            BTN_ReserveRoom.Text = Locale.T("RoomList.BtnReserve");
            BTN_Statistics.Text = Locale.T("RoomList.BtnStatistics");
            BTN_SearchPlayer.Text = Locale.T("RoomList.BtnSearchPlayer");
            BTN_MapLog.Text = string.IsNullOrWhiteSpace(_filterMapName)
                ? Locale.T("RoomList.BtnLog")
                : Locale.T("RoomList.BtnStop");
            BTN_RoomJoin.Text = Locale.T("RoomList.BtnJoin");
            Label_RosterNote.Text = Locale.T("RoomList.PvpgnNoRosterNote");

            if (_displayedSnapshot == null)
            {
                Label_Loading.Text = Locale.T("RoomList.Loading");
            }

            if (_currentRoom != null)
            {
                UpdateRoomDetailsText(_currentRoom);
                UpdateMapExistLabel(_currentRoom, MapThumbnailCache.Shared.TryGetMapExists(_currentRoom.MapFileName));
            }

            UpdateServiceStatusLabel(_displayedSnapshot);
            RoomList.Invalidate();
        }

        private void RoomListForm_Shown(object sender, EventArgs e)
        {
            if (_eventsDetached)
                return;

            RoomListService.SnapshotUpdated += OnSnapshotUpdated;
            RoomListService.FetchFailed += OnFetchFailed;

            if (!_pollingStarted)
            {
                _pollingStarted = true;
                RoomListService.StartPolling();
            }

            MapThumbnailCache.Shared.StartIndexing();

            RoomListSnapshot existing = RoomListService.LatestSnapshot;
            if (existing != null)
            {
                ApplySnapshot(existing);
            }
            else
            {
                Label_Loading.Text = Locale.T("RoomList.Loading");
                Label_Loading.Visible = true;
            }
        }

        private void RoomListForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            DetachEventsAndStop();
        }

        private void DetachEventsAndStop()
        {
            if (_eventsDetached)
                return;
            _eventsDetached = true;

            CancelThumbnailLoad();
            ElapsedTimer.Stop();

            Locale.LanguageChanged -= OnLanguageChanged;
            RoomListService.SnapshotUpdated -= OnSnapshotUpdated;
            RoomListService.FetchFailed -= OnFetchFailed;

            if (_pollingStarted)
            {
                _pollingStarted = false;
                RoomListService.StopPolling();
            }

            if (_statistics != null && !_statistics.IsDisposed)
            {
                _statistics.Dispose();
                _statistics = null;
            }

            SetMapImage(null, ownsImage: false);
            MapImage.InitialImage = null;
            MapImage.ErrorImage = null;
            if (_unknownImage != null)
            {
                _unknownImage.Dispose();
                _unknownImage = null;
            }
        }

        private void OnLanguageChanged()
        {
            RunOnUiThread(ApplyLocale);
        }

        private void OnSnapshotUpdated(RoomListSnapshot snapshot, RoomListDiff diff)
        {
            RunOnUiThread(() =>
            {
                AppendStartFilterLog(snapshot, diff);

                if (!CB_RealTimeSet.Checked && _displayedSnapshot != null)
                {
                    UpdateServiceStatusLabel(snapshot);
                    return;
                }

                ApplySnapshot(snapshot);
            });
        }

        private void OnFetchFailed(Exception error, TimeSpan retryDelay)
        {
            RunOnUiThread(() =>
            {
                int seconds = Math.Max(1, (int)Math.Ceiling(retryDelay.TotalSeconds));
                string msg = Locale.T("RoomList.FetchFailed", seconds);

                if (_displayedSnapshot == null)
                {
                    Label_Loading.Text = msg;
                    Label_Loading.Visible = true;
                }

                if (!HasActiveTransientNotice())
                {
                    Label_ServiceStatus.ForeColor = Color.Crimson;
                    Label_ServiceStatus.Text = msg;
                    ServiceToolTip.SetToolTip(Label_ServiceStatus, error != null ? $"{msg}\n{error.Message}" : msg);
                }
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

        private void ApplySnapshot(RoomListSnapshot snapshot)
        {
            _displayedSnapshot = snapshot;
            Label_Loading.Visible = false;
            RebuildRoomList();
            UpdateServiceStatusLabel(snapshot);
        }

        private void RebuildRoomList()
        {
            string selectedKey = _currentRoom?.RoomKey;
            int prevTopIndex = RoomList.TopIndex;

            RoomList.BeginUpdate();
            _suppressSelectionEvents = true;
            try
            {
                RoomList.Items.Clear();

                RoomEntry refreshedCurrent = null;
                int restoreIndex = -1;
                int openRoomCount = 0;
                int totalRoomCount = 0;

                if (_displayedSnapshot != null && _displayedSnapshot.Rooms != null)
                {
                    IReadOnlyList<RoomEntry> rooms = _displayedSnapshot.Rooms;
                    totalRoomCount = rooms.Count;

                    string filterText = TB_Search.Text;
                    bool hasFilter = !string.IsNullOrEmpty(filterText);

                    for (int i = 0; i < rooms.Count; i++)
                    {
                        RoomEntry room = rooms[i];
                        if (room == null)
                            continue;

                        if (selectedKey != null && string.Equals(room.RoomKey, selectedKey, StringComparison.Ordinal))
                        {
                            refreshedCurrent = room;
                        }

                        if (!PassesFilter(room, filterText, hasFilter))
                            continue;

                        int index = RoomList.Items.Add(room);
                        if (room.IsJoinable)
                            openRoomCount++;

                        if (selectedKey != null && string.Equals(room.RoomKey, selectedKey, StringComparison.Ordinal))
                            restoreIndex = index;
                    }
                }

                TB_WaitRoom.Text = openRoomCount.ToString();
                TB_Room.Text = totalRoomCount.ToString();

                if (restoreIndex >= 0)
                {
                    RoomList.SelectedIndex = restoreIndex;
                    _isSearchResult = false;
                    if (prevTopIndex >= 0 && prevTopIndex < RoomList.Items.Count)
                        RoomList.TopIndex = prevTopIndex;
                    SetRoomInfo(refreshedCurrent, preserveLoadedMap: true);
                }
                else if (_isSearchResult && refreshedCurrent != null)
                {
                    RoomList.SelectedIndex = -1;
                    SetRoomInfo(refreshedCurrent, preserveLoadedMap: true);
                }
                else
                {
                    _isSearchResult = false;
                    RoomList.SelectedIndex = -1;
                    ReleaseFormInfo();
                }
            }
            finally
            {
                _suppressSelectionEvents = false;
                RoomList.EndUpdate();
            }
        }

        private bool PassesFilter(RoomEntry room, string filterText, bool hasFilter)
        {
            if (!CB_DisplayAll.Checked && !room.IsJoinable)
                return false;

            if (!hasFilter)
                return true;

            if (_isMapSearch)
            {
                return !string.IsNullOrEmpty(room.MapFileName)
                    && room.MapFileName.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            return !string.IsNullOrEmpty(room.Name)
                && room.Name.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ReleaseFormInfo()
        {
            CancelThumbnailLoad();
            ElapsedTimer.Stop();

            _currentRoom = null;
            _loadedMapFileName = null;

            SetMapImage(null, ownsImage: false);
            Label_Status.Text = string.Empty;
            Label_Flag.Text = string.Empty;
            Label_MapExist.Text = string.Empty;
            Label_ID.Visible = false;
            TB_ID.Text = string.Empty;
            RTB_Name.Text = string.Empty;
            RTB_MapName.Text = string.Empty;
            TB_RegDate.Text = string.Empty;
            TB_StartTime.Text = string.Empty;
            TB_Player.Text = "0";

            LB_Players.BeginUpdate();
            try
            {
                LB_Players.Items.Clear();
            }
            finally
            {
                LB_Players.EndUpdate();
            }
            LB_Players.Visible = true;
            Label_RosterNote.Visible = false;

            ServiceToolTip.SetToolTip(Label_Flag, string.Empty);
            ServiceToolTip.SetToolTip(TB_StartTime, string.Empty);
            ServiceToolTip.SetToolTip(RTB_Name, string.Empty);
            ServiceToolTip.SetToolTip(RTB_MapName, string.Empty);
            UpdateJoinButtonState();
        }

        private void SetRoomInfo(RoomEntry room, bool preserveLoadedMap = false)
        {
            if (room == null)
            {
                ReleaseFormInfo();
                return;
            }

            _currentRoom = room;
            UpdateRoomDetailsText(room);
            UpdateJoinButtonState();

            if (room.Phase == RoomPhase.Playing && room.StartedAtUtc.HasValue)
                ElapsedTimer.Start();
            else
                ElapsedTimer.Stop();

            string mapFileName = room.MapFileName ?? string.Empty;
            if (string.IsNullOrEmpty(mapFileName))
            {
                CancelThumbnailLoad();
                _loadedMapFileName = string.Empty;
                Label_MapExist.Text = string.Empty;
                RTB_MapName.Text = string.Empty;
                ServiceToolTip.SetToolTip(RTB_MapName, string.Empty);
                SetMapImage(_unknownImage, ownsImage: false);
                return;
            }

            if (preserveLoadedMap && string.Equals(_loadedMapFileName, mapFileName, StringComparison.OrdinalIgnoreCase))
            {
                UpdateMapExistLabel(room, MapThumbnailCache.Shared.TryGetMapExists(mapFileName));
                return;
            }

            LoadMapThumbnailAsync(room);
        }

        private void UpdateRoomDetailsText(RoomEntry room)
        {
            ApplyPhaseBadge(room);
            ApplySourceBadge(room);

            if (!string.IsNullOrEmpty(room.RoomId))
            {
                Label_ID.Visible = true;
                TB_ID.Text = room.RoomId;
            }
            else
            {
                Label_ID.Visible = false;
                TB_ID.Text = string.Empty;
            }

            SetRTBText(ref RTB_Name, room.Name ?? string.Empty, true, true, true);
            ServiceToolTip.SetToolTip(RTB_Name, room.Name ?? string.Empty);

            TB_RegDate.Text = room.CreatedAtUtc.HasValue
                ? room.CreatedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                : string.Empty;

            UpdateStartTimeDisplay(room);

            TB_Player.Text = room.MaxPlayers.HasValue
                ? $"{room.CurrentPlayers}/{room.MaxPlayers.Value}"
                : room.CurrentPlayers.ToString();

            if (!room.HasPlayerRoster)
            {
                LB_Players.BeginUpdate();
                try
                {
                    LB_Players.Items.Clear();
                }
                finally
                {
                    LB_Players.EndUpdate();
                }
                Label_RosterNote.Text = Locale.T("RoomList.PvpgnNoRosterNote");
                Label_RosterNote.Visible = true;
                ServiceToolTip.SetToolTip(Label_RosterNote, Label_RosterNote.Text);
            }
            else
            {
                Label_RosterNote.Visible = false;
                string obTag = Locale.T("RoomList.TagObserver");
                string rcTag = Locale.T("RoomList.TagReconnecting");

                LB_Players.BeginUpdate();
                try
                {
                    LB_Players.Items.Clear();
                    IReadOnlyList<RoomPlayer> players = room.Players;
                    for (int i = 0; i < players.Count; i++)
                    {
                        RoomPlayer player = players[i];
                        if (player == null)
                            continue;

                        string display = player.Name;
                        if (player.IsObserver)
                            display = display.Length > 0 ? $"{display} {obTag}" : obTag;
                        if (player.IsReconnecting)
                            display = display.Length > 0 ? $"{display} {rcTag}" : rcTag;

                        LB_Players.Items.Add($"{i + 1}. {display}");
                    }
                }
                finally
                {
                    LB_Players.EndUpdate();
                }
            }
        }

        private void ApplyPhaseBadge(RoomEntry room)
        {
            switch (room.Phase)
            {
                case RoomPhase.Playing:
                    Label_Status.Text = Locale.T("RoomList.StatusPlaying");
                    Label_Status.ForeColor = room.IsStale ? Color.DimGray : Color.Crimson;
                    break;
                case RoomPhase.Full:
                    Label_Status.Text = Locale.T("RoomList.StatusFull");
                    Label_Status.ForeColor = room.IsStale ? Color.DimGray : Color.DarkOrange;
                    break;
                case RoomPhase.Loading:
                    Label_Status.Text = Locale.T("RoomList.StatusLoading");
                    Label_Status.ForeColor = room.IsStale ? Color.DimGray : Color.BlueViolet;
                    break;
                case RoomPhase.Lobby:
                    Label_Status.Text = Locale.T("RoomList.StatusLobby");
                    Label_Status.ForeColor = room.IsStale ? Color.DimGray : Color.Black;
                    break;
                default:
                    Label_Status.Text = Locale.T("RoomList.StatusUnknown");
                    Label_Status.ForeColor = Color.SlateGray;
                    break;
            }
        }

        private void ApplySourceBadge(RoomEntry room)
        {
            if (room.Source == RoomSource.Bot)
            {
                string botLabel = !string.IsNullOrEmpty(room.BotName)
                    ? room.BotName
                    : Locale.T("RoomList.SourceBot");
                Label_Flag.Text = botLabel;
                Label_Flag.ForeColor = room.IsStale ? Color.DimGray : Color.SeaGreen;
                ServiceToolTip.SetToolTip(Label_Flag, $"{Locale.T("RoomList.SourceBot")}: {botLabel}");
            }
            else
            {
                string pvpgnLabel = Locale.T("RoomList.SourcePvpgn");
                Label_Flag.Text = pvpgnLabel;
                Label_Flag.ForeColor = room.IsStale ? Color.DimGray : Color.RoyalBlue;
                string tip = string.IsNullOrEmpty(room.RoomId) ? pvpgnLabel : $"{pvpgnLabel} #{room.RoomId}";
                ServiceToolTip.SetToolTip(Label_Flag, tip);
            }
        }

        private void UpdateStartTimeDisplay(RoomEntry room)
        {
            if (!room.StartedAtUtc.HasValue)
            {
                TB_StartTime.Text = string.Empty;
                ServiceToolTip.SetToolTip(TB_StartTime, string.Empty);
                return;
            }

            DateTimeOffset localStart = room.StartedAtUtc.Value.ToLocalTime();
            ServiceToolTip.SetToolTip(TB_StartTime, localStart.ToString("yyyy-MM-dd HH:mm:ss"));

            if (room.Phase == RoomPhase.Playing)
            {
                TimeSpan? elapsed = room.GetElapsedTime(DateTimeOffset.UtcNow);
                TB_StartTime.Text = elapsed.HasValue
                    ? $"{localStart:HH:mm:ss} ({FormatElapsed(elapsed.Value)})"
                    : localStart.ToString("yyyy-MM-dd HH:mm:ss");
            }
            else
            {
                TB_StartTime.Text = localStart.ToString("yyyy-MM-dd HH:mm:ss");
            }
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed.TotalHours >= 1)
                return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
            return $"{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        }

        private void ElapsedTimer_Tick(object sender, EventArgs e)
        {
            if (_currentRoom == null || _currentRoom.Phase != RoomPhase.Playing || !_currentRoom.StartedAtUtc.HasValue)
            {
                ElapsedTimer.Stop();
                return;
            }
            UpdateStartTimeDisplay(_currentRoom);
        }

        private void UpdateMapExistLabel(RoomEntry room, bool? exists)
        {
            if (room == null || string.IsNullOrEmpty(room.MapFileName))
            {
                Label_MapExist.Text = string.Empty;
                return;
            }

            if (!exists.HasValue)
            {
                Label_MapExist.Text = string.Empty;
                return;
            }

            if (exists.Value)
            {
                Label_MapExist.Text = Locale.T("RoomList.MapExists");
                Label_MapExist.ForeColor = Color.ForestGreen;
            }
            else
            {
                Label_MapExist.Text = Locale.T("RoomList.MapMissing");
                Label_MapExist.ForeColor = Color.Crimson;
            }
        }

        private async void LoadMapThumbnailAsync(RoomEntry room)
        {
            CancelThumbnailLoad();
            CancellationTokenSource cts = new CancellationTokenSource();
            _thumbnailCts = cts;

            string targetRoomKey = room.RoomKey;
            string mapFileName = room.MapFileName;
            _loadedMapFileName = mapFileName;

            SetRTBText(ref RTB_MapName, room.MapNameWithoutExtension ?? mapFileName, true, true, true);
            ServiceToolTip.SetToolTip(RTB_MapName, mapFileName);
            UpdateMapExistLabel(room, MapThumbnailCache.Shared.TryGetMapExists(mapFileName));
            SetMapImage(_unknownImage, ownsImage: false);

            MapThumbnailResult result = null;
            try
            {
                result = await MapThumbnailCache.Shared.GetThumbnailAsync(mapFileName, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                LogManager.Write($"[RoomListForm] Thumbnail load failed for '{mapFileName}': {ex.Message}");
                return;
            }

            if (cts.IsCancellationRequested
                || IsDisposed
                || Disposing
                || _currentRoom == null
                || !string.Equals(_currentRoom.RoomKey, targetRoomKey, StringComparison.Ordinal))
            {
                result?.Image?.Dispose();
                return;
            }

            if (result == null)
            {
                UpdateMapExistLabel(_currentRoom, false);
                SetMapImage(_unknownImage, ownsImage: false);
                return;
            }

            UpdateMapExistLabel(_currentRoom, result.MapExists);

            string displayTitle = !string.IsNullOrEmpty(result.Title)
                ? result.Title
                : (_currentRoom.MapNameWithoutExtension ?? mapFileName);
            SetRTBText(ref RTB_MapName, displayTitle, true, true, true);
            ServiceToolTip.SetToolTip(RTB_MapName, $"{displayTitle}\n{mapFileName}");

            if (result.Image != null)
            {
                SetMapImage(result.Image, ownsImage: true);
            }
            else
            {
                SetMapImage(_unknownImage, ownsImage: false);
            }
        }

        private void CancelThumbnailLoad()
        {
            CancellationTokenSource cts = _thumbnailCts;
            _thumbnailCts = null;
            if (cts == null)
                return;
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException) { }
            cts.Dispose();
        }

        private void SetMapImage(Image nextImage, bool ownsImage)
        {
            Image previous = MapImage.Image;
            bool disposePrevious = _ownsMapImage && previous != null && !ReferenceEquals(previous, nextImage);

            MapImage.Image = nextImage;
            _ownsMapImage = ownsImage;

            if (disposePrevious)
            {
                previous.Dispose();
            }
        }

        private void UpdateServiceStatusLabel(RoomListSnapshot snapshot)
        {
            if (HasActiveTransientNotice())
            {
                Label_ServiceStatus.ForeColor = _transientNoticeColor;
                Label_ServiceStatus.Text = _transientNoticeText;
                return;
            }

            if (snapshot == null)
            {
                Label_ServiceStatus.ForeColor = Color.DimGray;
                Label_ServiceStatus.Text = Locale.T("RoomList.Loading");
                ServiceToolTip.SetToolTip(Label_ServiceStatus, string.Empty);
                return;
            }

            StringBuilder sb = new StringBuilder();
            StringBuilder tip = new StringBuilder();

            int botTotal = snapshot.Bots != null ? snapshot.Bots.Count : 0;
            int botOnline = 0;
            for (int i = 0; i < botTotal; i++)
            {
                BotStatus bot = snapshot.Bots[i];
                if (bot == null)
                    continue;
                if (bot.IsOnline)
                    botOnline++;
                if (tip.Length > 0)
                    tip.AppendLine();
                tip.Append($"{bot.Name}: {(bot.IsOnline ? "ON" : "OFF")} ({bot.GameCount})");
            }

            sb.Append($"{Locale.T("RoomList.SourceBot")}: {botOnline}/{botTotal}");

            bool hasWarning = false;
            if (snapshot.BotsStale)
            {
                hasWarning = true;
                sb.Append(" ⚠");
            }

            if (snapshot.PvpgnError || snapshot.PvpgnStale)
            {
                hasWarning = true;
                sb.Append($" | {Locale.T("RoomList.SourcePvpgn")} ⚠");
                if (tip.Length > 0)
                    tip.AppendLine();
                tip.Append($"{Locale.T("RoomList.SourcePvpgn")}: {Locale.T("RoomList.Reconnecting")}");
            }

            sb.Append($" | {snapshot.ServerTimeUtc.ToLocalTime():HH:mm:ss}");

            Label_ServiceStatus.ForeColor = hasWarning ? Color.DarkOrange : Color.DimGray;
            Label_ServiceStatus.Text = sb.ToString();
            ServiceToolTip.SetToolTip(Label_ServiceStatus, tip.ToString());
        }

        private void ShowTransientNotice(string message, Color color, TimeSpan duration)
        {
            _transientNoticeText = message ?? string.Empty;
            _transientNoticeColor = color;
            _noticeExpiresAtUtc = DateTimeOffset.UtcNow + duration;

            Label_ServiceStatus.ForeColor = color;
            Label_ServiceStatus.Text = _transientNoticeText;
            ServiceToolTip.SetToolTip(Label_ServiceStatus, _transientNoticeText);
        }

        private bool HasActiveTransientNotice()
        {
            return !string.IsNullOrEmpty(_transientNoticeText) && DateTimeOffset.UtcNow < _noticeExpiresAtUtc;
        }

        private void AppendStartFilterLog(RoomListSnapshot snapshot, RoomListDiff diff)
        {
            if (diff == null
                || diff.IsInitialSnapshot
                || diff.IsReconnectRecovery
                || diff.Added.Count == 0
                || string.IsNullOrWhiteSpace(_filterMapName))
            {
                return;
            }

            string targetPrefix = ExtractVersionPrefix(_filterMapName, 5);
            if (targetPrefix.Length == 0)
                return;

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < diff.Added.Count; i++)
            {
                RoomEntry room = diff.Added[i];
                if (room == null || string.IsNullOrEmpty(room.MapNameWithoutExtension))
                    continue;

                string candidate = room.MapNameWithoutExtension;
                if (candidate.Length > 2 && candidate[candidate.Length - 2] == '~')
                    candidate = candidate.Substring(0, candidate.Length - 2);

                if (candidate.Length < targetPrefix.Length)
                    continue;

                if (!targetPrefix.Equals(candidate.Substring(0, targetPrefix.Length), StringComparison.OrdinalIgnoreCase))
                    continue;

                DateTimeOffset ts = (room.CreatedAtUtc ?? snapshot?.ServerTimeUtc ?? DateTimeOffset.UtcNow).ToLocalTime();
                builder.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss}] {1} - {2}", ts, room.MapFileName, room.HostDisplay);
                builder.AppendLine();
            }

            if (builder.Length == 0)
                return;

            try
            {
                File.AppendAllText(StartFilterLogPath, builder.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                LogManager.Write($"[RoomListForm] Failed to write StartFilter log: {ex.Message}");
            }
        }

        private static string ExtractVersionPrefix(string mapName, int maxLength)
        {
            string baseName = RoomEntry.StripExtension(RoomEntry.ExtractMapFileName(mapName));
            if (baseName.Length > 2 && baseName[baseName.Length - 2] == '~')
                baseName = baseName.Substring(0, baseName.Length - 2);

            return baseName.Length > maxLength ? baseName.Substring(0, maxLength) : baseName;
        }

        private void UpdateJoinButtonState()
        {
            BTN_RoomJoin.Enabled = !_isJoining && _currentRoom != null && _currentRoom.IsJoinable;
        }

        private async Task JoinRoomAsync(RoomEntry room)
        {
            if (_isJoining || room == null || !room.IsJoinable || string.IsNullOrWhiteSpace(room.Name))
                return;

            string roomName = room.Name;
            bool wc3Attached = ComponentAccessorIsWc3Attached();

            if (!wc3Attached)
            {
                try
                {
                    Clipboard.SetText(roomName);
                    string notice = Locale.T("RoomList.CopiedToClipboard", roomName).Replace("\r", " ").Replace("\n", " ");
                    ShowTransientNotice(notice, Color.RoyalBlue, ClipboardNoticeDuration);
                }
                catch (ExternalException ex)
                {
                    LogManager.Write($"[RoomListForm] Clipboard copy failed: {ex.Message}");
                }
                catch (Exception ex)
                {
                    LogManager.Write($"[RoomListForm] Clipboard copy failed: {ex.Message}");
                }
                return;
            }

            _isJoining = true;
            UpdateJoinButtonState();
            try
            {
                await Join.RoomJoinAsync(roomName);
            }
            catch (Exception ex)
            {
                LogManager.Write($"[RoomListForm] RoomJoinAsync failed: {ex.Message}");
            }
            finally
            {
                _isJoining = false;
                if (!IsDisposed && !Disposing)
                    UpdateJoinButtonState();
            }
        }

        private static bool ComponentAccessorIsWc3Attached()
        {
            return Cirnix.Memory.Component.Warcraft3Info.IsAttached
                && Cirnix.Memory.Component.Warcraft3Info.MainWindowHandle != IntPtr.Zero;
        }

        #region [    RoomList & Filter Events    ]
        private void RoomList_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= RoomList.Items.Count)
            {
                e.DrawBackground();
                return;
            }

            RoomEntry room = RoomList.Items[e.Index] as RoomEntry;
            if (room == null)
            {
                e.DrawBackground();
                return;
            }

            bool isSelected = (e.State & DrawItemState.Selected) != 0;
            Brush textBrush;

            if (isSelected)
            {
                e.DrawBackground();
                textBrush = SystemBrushes.HighlightText;
            }
            else
            {
                if (room.IsStale)
                    e.Graphics.FillRectangle(StaleBgBrush, e.Bounds);
                else if (room.Source == RoomSource.Pvpgn)
                    e.Graphics.FillRectangle(PvpgnBgBrush, e.Bounds);
                else
                    e.DrawBackground();

                if (room.IsStale)
                {
                    textBrush = StaleTextBrush;
                }
                else
                {
                    switch (room.Phase)
                    {
                        case RoomPhase.Playing: textBrush = PlayingTextBrush; break;
                        case RoomPhase.Full: textBrush = FullTextBrush; break;
                        case RoomPhase.Loading: textBrush = LoadingTextBrush; break;
                        case RoomPhase.Lobby: textBrush = LobbyTextBrush; break;
                        default: textBrush = UnknownTextBrush; break;
                    }
                }
            }

            string countPrefix = room.MaxPlayers.HasValue
                ? $"[{room.CurrentPlayers}/{room.MaxPlayers.Value}] "
                : $"[{room.CurrentPlayers}] ";
            string displayText = countPrefix + room.Name;

            e.Graphics.DrawString(displayText, e.Font, textBrush, e.Bounds, RoomItemFormat);
            e.DrawFocusRectangle();
        }

        private void RoomList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressSelectionEvents)
                return;

            if (RoomList.SelectedIndex < 0 || RoomList.SelectedIndex >= RoomList.Items.Count)
            {
                ReleaseFormInfo();
                return;
            }

            _isSearchResult = false;
            SetRoomInfo(RoomList.Items[RoomList.SelectedIndex] as RoomEntry);
        }

        private void FilterControlChanged(object sender, EventArgs e)
        {
            RebuildRoomList();
        }

        private void CB_RealTimeSet_CheckedChanged(object sender, EventArgs e)
        {
            if (CB_RealTimeSet.Checked)
            {
                RoomListSnapshot latest = RoomListService.LatestSnapshot;
                if (latest != null)
                    ApplySnapshot(latest);
            }
        }

        private async void BTN_Refresh_Click(object sender, EventArgs e)
        {
            if (_isRefreshing)
                return;

            _isRefreshing = true;
            BTN_Refresh.Enabled = false;
            try
            {
                RoomListSnapshot snapshot = await RoomListService.RefreshNowAsync();
                if (!IsDisposed && !Disposing && snapshot != null)
                {
                    ApplySnapshot(snapshot);
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"[RoomListForm] Manual refresh failed: {ex.Message}");
            }
            finally
            {
                _isRefreshing = false;
                if (!IsDisposed && !Disposing)
                    BTN_Refresh.Enabled = true;
            }
        }

        private void BTN_ChangeType_Click(object sender, EventArgs e)
        {
            _isMapSearch = !_isMapSearch;
            Label_Search.Text = _isMapSearch ? Locale.T("RoomList.FilterMap") : Locale.T("RoomList.FilterRoom");
            if (!string.IsNullOrEmpty(TB_Search.Text))
                RebuildRoomList();
        }

        private void BTN_MapLog_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_filterMapName))
            {
                using (RoomListStartLogDialog dialog = new RoomListStartLogDialog())
                {
                    if (dialog.ShowDialog() != DialogResult.OK)
                        return;
                    _filterMapName = dialog.MapName;
                }
                BTN_MapLog.Text = Locale.T("RoomList.BtnStop");
            }
            else
            {
                _filterMapName = null;
                BTN_MapLog.Text = Locale.T("RoomList.BtnLog");
            }
        }

        private async void BTN_RoomJoin_Click(object sender, EventArgs e)
        {
            await JoinRoomAsync(_currentRoom);
        }

        private async void RoomList_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            int selectedIndex = RoomList.IndexFromPoint(e.Location);
            if (selectedIndex < 0 || selectedIndex >= RoomList.Items.Count)
                return;

            RoomEntry room = RoomList.Items[selectedIndex] as RoomEntry;
            if (room == null)
                return;

            if (RoomList.SelectedIndex != selectedIndex)
                RoomList.SelectedIndex = selectedIndex;

            await JoinRoomAsync(room);
        }

        private void BTN_SearchPlayer_Click(object sender, EventArgs e)
        {
            RoomListSnapshot snapshot = RoomListService.LatestSnapshot;
            if (snapshot == null || snapshot.Rooms.Count == 0)
            {
                MetroDialog.OK(Locale.T("RoomList.NoListTitle"), Locale.T("RoomList.NoListMsg"));
                return;
            }

            using (RoomListSearchPlayerDialog dialog = new RoomListSearchPlayerDialog())
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;

                if (dialog.ResultRoom == null)
                {
                    MetroDialog.OK(
                        Locale.T("RoomList.PlayerNotFoundTitle"),
                        Locale.T("RoomList.PlayerNotFoundMsg", dialog.PlayerName));
                    return;
                }

                string targetKey = dialog.ResultRoom.RoomKey;
                for (int i = 0; i < RoomList.Items.Count; i++)
                {
                    if (RoomList.Items[i] is RoomEntry entry && string.Equals(entry.RoomKey, targetKey, StringComparison.Ordinal))
                    {
                        _isSearchResult = false;
                        RoomList.SelectedIndex = i;
                        return;
                    }
                }

                _isSearchResult = true;
                RoomList.SelectedIndex = -1;
                SetRoomInfo(dialog.ResultRoom);
            }
        }

        private void BTN_Statistics_Click(object sender, EventArgs e)
        {
            RoomListSnapshot snapshot = RoomListService.LatestSnapshot;
            if (snapshot == null || snapshot.Rooms.Count == 0)
            {
                MetroDialog.OK(Locale.T("RoomList.NoListTitle"), Locale.T("RoomList.NoListMsg"));
                return;
            }

            if (_statistics != null && !_statistics.IsDisposed)
            {
                _statistics.Activate();
                return;
            }

            _statistics = new RoomListStatistics();
            _statistics.Show();
        }
        #endregion
    }
}
