using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Cirnix.Global;

using static Cirnix.Global.NativeMethods;
using static Cirnix.Memory.Component;
using static Cirnix.Memory.Message;

namespace Cirnix.Memory
{
    public static class Join
    {
        private const int RoomNameEditBoxOffset = 0x6E8;
        private const int RoomNameMaxBytesIncludingNull = 0x100;
        private static int _activeOperation = 0;

        public static void RoomJoin(string roomname)
        {
            ObserveFireAndForget(RoomJoinAsync(roomname));
        }

        public static void RoomCreate(string roomname)
        {
            ObserveFireAndForget(RoomCreateAsync(roomname));
        }

        public static async Task<bool> RoomJoinAsync(string roomName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(roomName)) return false;
            string trimmed = roomName.Trim();
            int byteCount = Encoding.UTF8.GetByteCount(trimmed);
            if (byteCount <= 0 || byteCount >= RoomNameMaxBytesIncludingNull)
                return false;

            if (Interlocked.CompareExchange(ref _activeOperation, 1, 0) != 0)
                return false;

            try
            {
                if (!TryCaptureTarget(out long generation, out IntPtr hWnd))
                    return false;

                PostKeyPress(hWnd, 18, 71); // Alt+G
                try
                {
                    await Task.Delay(3000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                if (!IsSameTarget(generation, hWnd) || !GetOffset())
                    return false;

                IntPtr editAddr = CEditBoxOffset + RoomNameEditBoxOffset;
                if (!TryReadByte(editAddr, out _))
                    return false;

                byte[] buffer = EncodeNullTerminatedUtf8(trimmed, RoomNameMaxBytesIncludingNull);
                if (!TryWriteBytes(editAddr, buffer, buffer.Length))
                    return false;

                if (!IsSameTarget(generation, hWnd))
                    return false;

                PostMessage(hWnd, 0x100, 13, 0);
                PostMessage(hWnd, 0x101, 13, 0);
                return true;
            }
            finally
            {
                Volatile.Write(ref _activeOperation, 0);
            }
        }

        public static async Task<bool> RoomCreateAsync(string roomName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(roomName)) return false;
            string trimmed = roomName.Trim();
            int byteCount = Encoding.UTF8.GetByteCount(trimmed);
            if (byteCount <= 0 || byteCount >= RoomNameMaxBytesIncludingNull)
                return false;

            if (Interlocked.CompareExchange(ref _activeOperation, 1, 0) != 0)
                return false;

            try
            {
                if (!TryCaptureTarget(out long generation, out IntPtr hWnd))
                    return false;

                PostKeyPress(hWnd, 18, 71); // Alt+G
                try
                {
                    await Task.Delay(3000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                if (!IsSameTarget(generation, hWnd))
                    return false;

                PostKeyPress(hWnd, 18, 67); // Alt+C
                try
                {
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                if (!IsSameTarget(generation, hWnd) || !GetOffset())
                    return false;

                IntPtr editAddr = CEditBoxOffset + RoomNameEditBoxOffset;
                if (!TryReadByte(editAddr, out _))
                    return false;

                byte[] buffer = EncodeNullTerminatedUtf8(trimmed, RoomNameMaxBytesIncludingNull);
                if (!TryWriteBytes(editAddr, buffer, buffer.Length))
                    return false;

                try
                {
                    await Task.Delay(3000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                if (!IsSameTarget(generation, hWnd))
                    return false;

                PostKeyPress(hWnd, 18, 67); // Alt+C
                return true;
            }
            finally
            {
                Volatile.Write(ref _activeOperation, 0);
            }
        }

        private static bool TryCaptureTarget(out long generation, out IntPtr hWnd)
        {
            generation = Warcraft3Info.Generation;
            hWnd = Warcraft3Info.MainWindowHandle;
            return Warcraft3Info.IsAttached && hWnd != IntPtr.Zero && !Warcraft3Info.HasExited;
        }

        private static bool IsSameTarget(long expectedGeneration, IntPtr expectedHwnd)
        {
            return Warcraft3Info.IsAttached
                && Warcraft3Info.Generation == expectedGeneration
                && Warcraft3Info.MainWindowHandle == expectedHwnd
                && expectedHwnd != IntPtr.Zero
                && !Warcraft3Info.HasExited;
        }

        private static void PostKeyPress(IntPtr hWnd, uint modVk, uint keyVk)
        {
            PostMessage(hWnd, 0x100, modVk, 0);
            PostMessage(hWnd, 0x100, keyVk, 0);
            PostMessage(hWnd, 0x101, keyVk, 0);
            PostMessage(hWnd, 0x101, modVk, 0);
        }

        private static void ObserveFireAndForget(Task<bool> task)
        {
            task.ContinueWith(t =>
            {
                if (t.Exception != null)
                    ExceptionSender.ExceptionSendAsync(t.Exception.GetBaseException());
            }, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
