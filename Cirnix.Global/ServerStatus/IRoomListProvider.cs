using System;
using System.Threading;
using System.Threading.Tasks;

namespace Cirnix.Global.ServerStatus
{
    public interface IRoomListProvider
    {
        string ProviderId { get; }
        string DisplayName { get; }
        TimeSpan RecommendedPollInterval { get; }
        Task<RoomListSnapshot> FetchAsync(CancellationToken ct = default);
    }
}
