using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

using CirnoLib;

using static Cirnix.Memory.NativeMethods;

namespace Cirnix.Memory
{

    public static class Component
    {
        public const int MaxReadLength = 65536;
        internal const int MaxPointerHops = 65536;

        private const uint ReadableProtectMask =
            (uint)(MemProtect.PAGE_READONLY
                 | MemProtect.PAGE_READWRITE
                 | MemProtect.PAGE_WRITECOPY
                 | MemProtect.PAGE_EXECUTE_READ
                 | MemProtect.PAGE_EXECUTE_READWRITE
                 | MemProtect.PAGE_EXECUTE_WRITECOPY);

        private static readonly ReaderWriterLockSlim _handleLock = new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion);
        private static readonly int MemoryBasicInfoSize = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));

        public static readonly WarcraftInfo Warcraft3Info = new WarcraftInfo();
        public static event Action WarcraftReset;

        internal static IntPtr GameDllOffset = IntPtr.Zero;
        internal static IntPtr StormDllOffset = IntPtr.Zero;

        #region [    Custom Enum    ]
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        internal struct PROCESS_BASIC_INFORMATION
        {
            internal int ExitProcess;
            internal IntPtr PebBaseAddress;
            internal UIntPtr AffinityMask;
            internal int BasePriority;
            internal UIntPtr UniqueProcessId;
            internal UIntPtr InheritedFromUniqueProcessId;

            internal uint Size => (uint)Marshal.SizeOf(typeof(PROCESS_BASIC_INFORMATION));
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        internal struct UNICODE_STRING
        {
            internal ushort Length;
            internal ushort MaximumLength;
            internal IntPtr buffer;
        }

        public struct MEMORY_BASIC_INFORMATION
        {
            public IntPtr BaseAddress;
            public IntPtr AllocationBase;
            public MemProtect AllocationProtect;
            public IntPtr RegionSize;
            public MemState State;
            public MemProtect Protect;
            public MemType Type;
        }
        [Flags]
        public enum MemProtect : uint
        {
            PAGE_EXECUTE = 0x00000010,
            PAGE_EXECUTE_READ = 0x00000020,
            PAGE_EXECUTE_READWRITE = 0x00000040,
            PAGE_EXECUTE_WRITECOPY = 0x00000080,
            PAGE_NOACCESS = 0x00000001,
            PAGE_READONLY = 0x00000002,
            PAGE_READWRITE = 0x00000004,
            PAGE_WRITECOPY = 0x00000008,
            PAGE_GUARD = 0x00000100,
            PAGE_NOCACHE = 0x00000200,
            PAGE_WRITECOMBINE = 0x00000400
        }

        public enum MemState : uint
        {
            MEM_COMMIT = 0x1000,
            MEM_FREE = 0x10000,
            MEM_RESERVE = 0x2000
        }

        public enum MemType : uint
        {
            MEM_IMAGE = 0x1000000,
            MEM_MAPPED = 0x40000,
            MEM_PRIVATE = 0x20000
        }

        public enum WarcraftState : byte
        {
            None = 0,
            Closed = 1,
            Error = 3,
            OK = 2
        }

        internal enum ChatMode : int
        {
            Private = 0,
            Team = 1,
            Spectator = 2,
            All = 3
        }

        public enum MusicState : byte
        {
            None = 0,
            Offline = 1,
            BattleNet = 2,
            InGameDefault = 3,
            InGameCustom = 4,
            Stopped = 5
        }
        #endregion

        public sealed class WarcraftInfo
        {
            private Process _process;
            private IntPtr _handle;
            private uint _pid;
            private IntPtr _baseAddress;
            private IntPtr _mainWindowHandle;
            private long _generation;

            internal WarcraftInfo() { }

            public long Generation => Volatile.Read(ref _generation);
            public uint ID => (uint)Volatile.Read(ref _pid);
            public IntPtr BaseAddress => _baseAddress;
            public IntPtr MainWindowHandle => _mainWindowHandle;
            public IntPtr Handle => _handle;
            public bool IsAttached => _handle != IntPtr.Zero && _process != null;

            public Process Process
            {
                get => _process;
                set
                {
                    if (value == null)
                    {
                        Reset();
                        return;
                    }

                    int targetId;
                    try
                    {
                        targetId = value.Id;
                    }
                    catch
                    {
                        Reset();
                        return;
                    }

                    if ((uint)targetId == Volatile.Read(ref _pid) && !HasExited)
                        return;

                    Reset();

                    IntPtr newHandle = IntPtr.Zero;
                    bool attached = false;
                    Action resetHandlers = null;
                    try
                    {
                        ProcessModule mainModule = value.MainModule;
                        if (mainModule == null
                            || mainModule.FileVersionInfo.FileVersion != "1.28.5.7680"
                            || value.MainWindowHandle == IntPtr.Zero)
                        {
                            return;
                        }

                        IntPtr baseAddr = mainModule.BaseAddress;
                        IntPtr mainHwnd = value.MainWindowHandle;

                        newHandle = OpenProcess(PROCESS_ACCESS_PRIMARY, false, (uint)targetId);
                        if (newHandle == IntPtr.Zero)
                            newHandle = OpenProcess(PROCESS_ACCESS_FALLBACK, false, (uint)targetId);
                        if (newHandle == IntPtr.Zero)
                            return;

                        value.EnableRaisingEvents = true;
                        value.Exited += OnProcessExited;

                        _handleLock.EnterWriteLock();
                        try
                        {
                            _process = value;
                            _handle = newHandle;
                            _pid = (uint)targetId;
                            _baseAddress = baseAddr;
                            _mainWindowHandle = mainHwnd;
                            Interlocked.Increment(ref _generation);
                            attached = true;
                        }
                        finally
                        {
                            _handleLock.ExitWriteLock();
                        }
                    }
                    catch
                    {
                        // Cleanup below if attach did not complete.
                    }
                    finally
                    {
                        if (!attached)
                        {
                            try { value.Exited -= OnProcessExited; } catch { }
                            if (newHandle != IntPtr.Zero)
                                CloseHandle(newHandle);
                            resetHandlers = WarcraftReset;
                        }
                    }

                    if (!attached)
                        resetHandlers?.Invoke();
                }
            }

            private void OnProcessExited(object sender, EventArgs e)
            {
                if (sender == null) return;
                Process exitedProc = sender as Process;
                bool isCurrent;
                _handleLock.EnterReadLock();
                try
                {
                    isCurrent = ReferenceEquals(_process, exitedProc);
                }
                finally
                {
                    _handleLock.ExitReadLock();
                }
                if (isCurrent)
                    Reset(exitedProc);
            }

            public bool HasExited
            {
                get
                {
                    Process proc = _process;
                    if (proc == null)
                        return true;
                    try
                    {
                        return proc.HasExited;
                    }
                    catch
                    {
                        return true;
                    }
                }
            }

            public void Refresh()
            {
                _handleLock.EnterReadLock();
                Process proc;
                try
                {
                    proc = _process;
                    if (proc == null) return;
                    try
                    {
                        proc.Refresh();
                        IntPtr hwnd = proc.MainWindowHandle;
                        if (hwnd != IntPtr.Zero)
                            _mainWindowHandle = hwnd;
                    }
                    catch { }
                }
                finally
                {
                    _handleLock.ExitReadLock();
                }
            }

            public bool Close()
            {
                Process proc = _process;
                try
                {
                    if (proc != null && !proc.HasExited)
                        proc.Kill();
                    return true;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    Reset();
                }
            }

            public void Reset() => Reset(null);

            private void Reset(Process expectedProcess)
            {
                Process procToDispose = null;
                IntPtr handleToClose = IntPtr.Zero;
                bool didReset = false;

                _handleLock.EnterWriteLock();
                try
                {
                    if (expectedProcess != null && !ReferenceEquals(_process, expectedProcess))
                        return;

                    procToDispose = _process;
                    handleToClose = _handle;

                    _process = null;
                    _handle = IntPtr.Zero;
                    _pid = 0;
                    _baseAddress = IntPtr.Zero;
                    _mainWindowHandle = IntPtr.Zero;
                    Interlocked.Increment(ref _generation);
                    didReset = true;

                    GameDllOffset =
                    StormDllOffset =
                    ChannelChat.ChannelOffset =
                    ChannelChat.MessageOffset =
                    ControlDelay.Offset =
                    LoadedFiles.Offset =
                    Message.CEditBoxOffset =
                    Message.MessageOffset =
                    Message.SelectedReceiverOffset =
                    Message.TargetReceiverOffset =
                    States.OsTcpOffset =
                    BanList.Offset = IntPtr.Zero;
                }
                finally
                {
                    _handleLock.ExitWriteLock();
                }

                if (!didReset) return;

                if (procToDispose != null)
                {
                    try { procToDispose.Exited -= OnProcessExited; } catch { }
                    try { procToDispose.Dispose(); } catch { }
                }

                if (handleToClose != IntPtr.Zero)
                {
                    CloseHandle(handleToClose);
                }

                Action handlers = WarcraftReset;
                handlers?.Invoke();
            }
        }

        #region [    Zero-Alloc Typed RPM & Write/Patch    ]
        public static unsafe bool TryReadPointer(IntPtr hProcess, IntPtr address, byte* destination, int count)
        {
            if (hProcess == IntPtr.Zero || address == IntPtr.Zero || destination == null || count <= 0 || count > MaxReadLength)
                return false;
            return ReadProcessMemory(hProcess, address, (IntPtr)destination, count, out int bytesRead)
                && bytesRead == count;
        }

        public static unsafe bool TryReadPointer(IntPtr address, byte* destination, int count)
        {
            if (address == IntPtr.Zero || destination == null || count <= 0 || count > MaxReadLength)
                return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                return ReadProcessMemory(handle, address, (IntPtr)destination, count, out int bytesRead)
                    && bytesRead == count;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        public static unsafe bool TryReadUnmanaged<T>(IntPtr hProcess, IntPtr address, out T value) where T : unmanaged
        {
            value = default;
            int size = sizeof(T);
            if (hProcess == IntPtr.Zero || address == IntPtr.Zero || size <= 0 || size > MaxReadLength)
                return false;
            fixed (T* ptr = &value)
            {
                return ReadProcessMemory(hProcess, address, (IntPtr)ptr, size, out int bytesRead)
                    && bytesRead == size;
            }
        }

        public static unsafe bool TryReadUnmanaged<T>(IntPtr address, out T value) where T : unmanaged
        {
            value = default;
            int size = sizeof(T);
            if (address == IntPtr.Zero || size <= 0 || size > MaxReadLength)
                return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                fixed (T* ptr = &value)
                {
                    return ReadProcessMemory(handle, address, (IntPtr)ptr, size, out int bytesRead)
                        && bytesRead == size;
                }
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        public static bool TryReadByte(IntPtr hProcess, IntPtr address, out byte value) => TryReadUnmanaged(hProcess, address, out value);
        public static bool TryReadByte(IntPtr address, out byte value) => TryReadUnmanaged(address, out value);

        public static bool TryReadInt16(IntPtr hProcess, IntPtr address, out short value) => TryReadUnmanaged(hProcess, address, out value);
        public static bool TryReadInt16(IntPtr address, out short value) => TryReadUnmanaged(address, out value);

        public static bool TryReadInt32(IntPtr hProcess, IntPtr address, out int value) => TryReadUnmanaged(hProcess, address, out value);
        public static bool TryReadInt32(IntPtr address, out int value) => TryReadUnmanaged(address, out value);

        public static bool TryReadInt64(IntPtr hProcess, IntPtr address, out long value) => TryReadUnmanaged(hProcess, address, out value);
        public static bool TryReadInt64(IntPtr address, out long value) => TryReadUnmanaged(address, out value);

        public static bool TryReadSingle(IntPtr hProcess, IntPtr address, out float value) => TryReadUnmanaged(hProcess, address, out value);
        public static bool TryReadSingle(IntPtr address, out float value) => TryReadUnmanaged(address, out value);

        public static bool TryReadBytes(IntPtr hProcess, IntPtr address, byte[] buffer, int count)
        {
            if (hProcess == IntPtr.Zero || address == IntPtr.Zero || buffer == null || count <= 0 || count > buffer.Length || count > MaxReadLength)
                return false;
            return ReadProcessMemory(hProcess, address, buffer, count, out int bytesRead)
                && bytesRead == count;
        }

        public static bool TryReadBytes(IntPtr address, byte[] buffer, int count)
        {
            if (address == IntPtr.Zero || buffer == null || count <= 0 || count > buffer.Length || count > MaxReadLength)
                return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                return ReadProcessMemory(handle, address, buffer, count, out int bytesRead)
                    && bytesRead == count;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        public static unsafe bool TryReadBytes(IntPtr address, byte[] buffer, int bufferOffset, int count)
        {
            if (address == IntPtr.Zero || buffer == null || bufferOffset < 0 || count <= 0 || count > MaxReadLength || bufferOffset > buffer.Length - count)
                return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                fixed (byte* ptr = &buffer[bufferOffset])
                {
                    return ReadProcessMemory(handle, address, (IntPtr)ptr, count, out int bytesRead)
                        && bytesRead == count;
                }
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        internal static bool DirectPatch(IntPtr offset, params byte[] buffer)
        {
            if (offset == IntPtr.Zero || buffer == null || buffer.Length == 0) return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                return WriteProcessMemory(handle, offset, buffer, buffer.Length, out int written)
                    && written == buffer.Length;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        internal static bool TryWriteBytes(IntPtr offset, byte[] buffer, int count)
        {
            if (offset == IntPtr.Zero || buffer == null || count <= 0 || count > buffer.Length) return false;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return false;
                return WriteProcessMemory(handle, offset, buffer, count, out int written)
                    && written == count;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        internal static void Patch(IntPtr offset, params byte[] buffer)
        {
            if (buffer == null || buffer.Length == 0) return;
            Patch(offset, buffer.Length, buffer);
        }

        internal static void Patch(IntPtr offset, int size, params byte[] buffer)
        {
            if (offset == IntPtr.Zero || buffer == null || size <= 0 || size > buffer.Length) return;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return;
                if (!VirtualProtectEx(handle, offset, size, (uint)MemProtect.PAGE_EXECUTE_READWRITE, out uint lpflOldProtect))
                    return;
                try
                {
                    WriteProcessMemory(handle, offset, buffer, size, out _);
                }
                finally
                {
                    VirtualProtectEx(handle, offset, size, lpflOldProtect, out _);
                }
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        internal static bool DirectBring(IntPtr offset, int size, out byte[] buffer)
        {
            buffer = null;
            if (offset == IntPtr.Zero || size <= 0 || size > MaxReadLength) return false;
            byte[] local = new byte[size];
            if (!TryReadBytes(offset, local, size))
                return false;
            buffer = local;
            return true;
        }

        internal static byte[] Bring(IntPtr offset, int size)
        {
            return DirectBring(offset, size, out byte[] buffer) ? buffer : null;
        }
        #endregion

        internal static bool CompareArrays(byte[] a, byte[] b, int num)
        {
            if (a == null || b == null || num < 0 || a.Length < num || b.Length < num)
                return false;
            for (int i = 0; i < num; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        private static unsafe bool CompareBufferToArray(byte* ptr, int offset, byte[] expected, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (ptr[offset + i] != expected[i])
                    return false;
            }
            return true;
        }

        internal static unsafe bool TryResolveCachedNode(ref IntPtr cachedNode, IntPtr rootOffset, byte[] signature)
        {
            if (rootOffset == IntPtr.Zero || signature == null || signature.Length == 0)
            {
                cachedNode = IntPtr.Zero;
                return false;
            }

            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero)
                {
                    cachedNode = IntPtr.Zero;
                    return false;
                }

                IntPtr current = cachedNode;
                if (current != IntPtr.Zero && signature.Length <= 256)
                {
                    byte* sigBuf = stackalloc byte[signature.Length];
                    if (ReadProcessMemory(handle, current + 4, (IntPtr)sigBuf, signature.Length, out int read)
                        && read == signature.Length
                        && CompareBufferToArray(sigBuf, 0, signature, signature.Length))
                    {
                        return true;
                    }
                }

                current = FollowPointerCore(handle, rootOffset, signature);
                cachedNode = current;
                return current != IntPtr.Zero;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        internal static IntPtr SearchAddress(byte[] search, uint maxAdd, int offset, uint interval = 0x10000)
        {
            if (search == null || search.Length == 0 || interval == 0) return IntPtr.Zero;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return IntPtr.Zero;
                byte[] lpBuffer = new byte[search.Length];
                for (ulong num = 0x10000UL; num <= maxAdd; num += interval)
                {
                    long candidate = (long)num + offset;
                    if (candidate <= 0 || candidate > 0x7FFFFFFFL) break;
                    IntPtr lpBaseAddress = new IntPtr(unchecked((int)candidate));
                    if (ReadProcessMemory(handle, lpBaseAddress, lpBuffer, search.Length, out int innerNum)
                        && innerNum == search.Length
                        && CompareArrays(search, lpBuffer, innerNum))
                    {
                        return lpBaseAddress;
                    }
                }
                return IntPtr.Zero;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        public static IntPtr SearchMemoryRegion(IntPtr hProcess, byte[] signature, int offset = 4, ulong maxAdd = 0x70000000UL)
        {
            if (hProcess == IntPtr.Zero || signature == null || signature.Length == 0 || signature.Length > MaxReadLength)
                return IntPtr.Zero;

            byte[] buffer = new byte[signature.Length];
            ulong addr = 0UL;
            UIntPtr mbiSize = (UIntPtr)MemoryBasicInfoSize;

            while (addr < maxAdd)
            {
                IntPtr queryAddr = IntPtr.Size == 4
                    ? new IntPtr(unchecked((int)(uint)addr))
                    : new IntPtr(unchecked((long)addr));
                if (VirtualQueryEx(hProcess, queryAddr, out MEMORY_BASIC_INFORMATION info, mbiSize) == UIntPtr.Zero)
                    break;

                ulong regionSize = IntPtr.Size == 4
                    ? (ulong)unchecked((uint)info.RegionSize.ToInt32())
                    : unchecked((ulong)info.RegionSize.ToInt64());
                if (regionSize == 0)
                    break;

                uint protect = (uint)info.Protect;
                bool isCommittedReadable =
                    info.State == MemState.MEM_COMMIT
                    && (protect & (uint)MemProtect.PAGE_GUARD) == 0
                    && (protect & (uint)MemProtect.PAGE_NOACCESS) == 0
                    && (protect & ReadableProtectMask) != 0;

                if (isCommittedReadable && offset >= 0 && (ulong)offset <= regionSize && (ulong)signature.Length <= regionSize - (ulong)offset)
                {
                    ulong targetAddr = addr + (ulong)offset;
                    IntPtr lpAddress = IntPtr.Size == 4
                        ? new IntPtr(unchecked((int)(uint)targetAddr))
                        : new IntPtr(unchecked((long)targetAddr));
                    if (ReadProcessMemory(hProcess, lpAddress, buffer, signature.Length, out int bytesRead)
                        && bytesRead == signature.Length
                        && CompareArrays(buffer, signature, signature.Length))
                    {
                        return lpAddress;
                    }
                }

                if (regionSize > ulong.MaxValue - addr)
                    break;
                addr += regionSize;
            }
            return IntPtr.Zero;
        }

        internal static IntPtr SearchMemoryRegion(byte[] signature, int offset = 4, uint maxAdd = 0x70000000)
        {
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return IntPtr.Zero;
                return SearchMemoryRegion(handle, signature, offset, maxAdd);
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        private static readonly bool IsWindows10OrNewer = Environment.OSVersion.Version.Major >= 10;
        internal static IntPtr SearchAddress(byte[] search, int offset = 4)
        {
            if (IsWindows10OrNewer)
                return SearchMemoryRegion(search, offset);
            else
                return SearchAddress(search, 0x7FFFFFFF, offset);
        }

        public static IntPtr FollowPointer(IntPtr hProcess, IntPtr offset, params byte[] signature)
        {
            return FollowPointerCore(hProcess, offset, signature);
        }

        internal static IntPtr FollowPointer(IntPtr offset, params byte[] signature)
        {
            if (offset == IntPtr.Zero) return IntPtr.Zero;
            _handleLock.EnterReadLock();
            try
            {
                IntPtr handle = Warcraft3Info.Handle;
                if (handle == IntPtr.Zero) return IntPtr.Zero;
                return FollowPointerCore(handle, offset, signature);
            }
            finally
            {
                _handleLock.ExitReadLock();
            }
        }

        private static unsafe IntPtr FollowPointerCore(IntPtr hProcess, IntPtr offset, byte[] signature)
        {
            if (hProcess == IntPtr.Zero || offset == IntPtr.Zero || signature == null || signature.Length == 0 || signature.Length > MaxReadLength - 4)
                return IntPtr.Zero;

            int length = signature.Length;
            int readLen = 4 + length;
            if (!TryReadInt32(hProcess, offset, out int startAddr) || startAddr == 0)
                return IntPtr.Zero;

            IntPtr current = new IntPtr(startAddr);
            IntPtr prev = IntPtr.Zero;
            IntPtr tortoise = current;
            int power = 1;
            int step = 0;

            if (readLen <= 260)
            {
                byte* stackBuf = stackalloc byte[readLen];
                for (int hop = 0; hop < MaxPointerHops; hop++)
                {
                    if (!ReadProcessMemory(hProcess, current, (IntPtr)stackBuf, readLen, out int bytesRead) || bytesRead != readLen)
                        return IntPtr.Zero;
                    if (CompareBufferToArray(stackBuf, 4, signature, length))
                        return current;

                    int nextVal = *(int*)stackBuf;
                    if (nextVal == 0) return IntPtr.Zero;
                    IntPtr next = new IntPtr(nextVal);
                    if (next == current || next == prev || next == tortoise)
                        return IntPtr.Zero;

                    if (step == power)
                    {
                        tortoise = current;
                        power <<= 1;
                        step = 0;
                    }
                    prev = current;
                    current = next;
                    step++;
                }
            }
            else
            {
                byte[] heapBuf = new byte[readLen];
                fixed (byte* heapPtr = heapBuf)
                {
                    for (int hop = 0; hop < MaxPointerHops; hop++)
                    {
                        if (!ReadProcessMemory(hProcess, current, (IntPtr)heapPtr, readLen, out int bytesRead) || bytesRead != readLen)
                            return IntPtr.Zero;
                        if (CompareBufferToArray(heapPtr, 4, signature, length))
                            return current;

                        int nextVal = *(int*)heapPtr;
                        if (nextVal == 0) return IntPtr.Zero;
                        IntPtr next = new IntPtr(nextVal);
                        if (next == current || next == prev || next == tortoise)
                            return IntPtr.Zero;

                        if (step == power)
                        {
                            tortoise = current;
                            power <<= 1;
                            step = 0;
                        }
                        prev = current;
                        current = next;
                        step++;
                    }
                }
            }
            return IntPtr.Zero;
        }

        internal static IntPtr FollowPointer(IntPtr offset)
        {
            return TryReadInt32(offset, out int target) ? new IntPtr(target) : IntPtr.Zero;
        }

        private static T ByteArrayToStructure<T>(byte[] bytes) where T : struct
        {
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                return (T)Marshal.PtrToStructure(handle.AddrOfPinnedObject(), typeof(T));
            }
            finally
            {
                handle.Free();
            }
        }

        public static string GetCommandLine(uint processId)
        {
            IntPtr proc = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, false, processId);
            if (proc == IntPtr.Zero) return null;
            try
            {
                PROCESS_BASIC_INFORMATION pbi = new PROCESS_BASIC_INFORMATION();
                if (NtQueryInformationProcess(proc, 0, ref pbi, pbi.Size, IntPtr.Zero) == 0 && pbi.PebBaseAddress != IntPtr.Zero)
                {
                    if (TryReadInt32(proc, pbi.PebBaseAddress + 0x10, out int ruppPtr) && ruppPtr != 0)
                    {
                        int ucsSize = Marshal.SizeOf(typeof(UNICODE_STRING));
                        byte[] cmdl = new byte[ucsSize];
                        if (TryReadBytes(proc, new IntPtr(ruppPtr) + 0x40, cmdl, ucsSize))
                        {
                            UNICODE_STRING ucsData = ByteArrayToStructure<UNICODE_STRING>(cmdl);
                            if (ucsData.buffer != IntPtr.Zero && ucsData.Length > 0)
                            {
                                byte[] parms = new byte[ucsData.Length];
                                if (TryReadBytes(proc, ucsData.buffer, parms, ucsData.Length))
                                    return Encoding.Unicode.GetString(parms);
                            }
                        }
                    }
                }
            }
            finally
            {
                CloseHandle(proc);
            }
            return null;
        }

        public static string[] GetArguments(uint processId)
        {
            string commandLine = GetCommandLine(processId);
            if (string.IsNullOrEmpty(commandLine)) return null;
            List<string> args = new List<string>(SplitArgs(commandLine));
            if (args.Count > 0)
                args.RemoveAt(0);
            return args.ToArray();
        }

        private static string[] SplitArgs(string unsplitArgumentLine)
        {
            IntPtr ptrToSplitArgs = CommandLineToArgvW(unsplitArgumentLine, out int numberOfArgs);

            if (ptrToSplitArgs == IntPtr.Zero) throw new ArgumentException("Unable to split argument.", new Win32Exception());

            try
            {
                string[] splitArgs = new string[numberOfArgs];
                for (int i = 0; i < numberOfArgs; i++)
                    splitArgs[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptrToSplitArgs, i * IntPtr.Size));

                return splitArgs;
            }
            finally
            {
                LocalFree(ptrToSplitArgs);
            }
        }
    }
}
