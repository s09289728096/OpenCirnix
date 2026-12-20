using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Cirnix.Global;
using Newtonsoft.Json;

namespace Cirnix.Tests
{
    internal static class BaselineBenchmarks
    {
        #region Native Win32 helpers (isolated test page & self-process handle)
        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint PROCESS_ACCESS_LEGACY = PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE; // 0x38

        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RESERVE = 0x2000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);
        #endregion

        #region Data Models
        public sealed class BenchmarkReport
        {
            public string TimestampUtc { get; set; }
            public string Label { get; set; }
            public string RuntimeVersion { get; set; }
            public string OSVersion { get; set; }
            public bool Is64BitProcess { get; set; }
            public int ProcessorCount { get; set; }
            public Dictionary<string, string> ReferenceHashes { get; set; } = new Dictionary<string, string>();
            public List<BenchmarkResult> Results { get; set; } = new List<BenchmarkResult>();
        }

        public sealed class BenchmarkResult
        {
            public string Name { get; set; }
            public int WarmupIterations { get; set; }
            public int Iterations { get; set; }
            public long OpsPerIteration { get; set; }
            public double MeanMs { get; set; }
            public double MedianMs { get; set; }
            public double MinMs { get; set; }
            public double MaxMs { get; set; }
            public double MeanNsPerOp { get; set; }
            public double MedianNsPerOp { get; set; }
            public int GcGen0 { get; set; }
            public int GcGen1 { get; set; }
            public int GcGen2 { get; set; }
            public long MemBeforeForcedBytes { get; set; }
            public long MemAfterForcedBytes { get; set; }
            public long MemDeltaForcedBytes { get; set; }
            public long MemDeltaUnforcedBytes { get; set; }
            public string Status { get; set; }
            public string Notes { get; set; }
        }

        [Serializable]
        public sealed class SampleSaveModel
        {
            public string Version { get; set; }
            public DateTime UpdatedAt { get; set; }
            public List<SampleSaveEntry> Entries { get; set; }
        }

        [Serializable]
        public sealed class SampleSaveEntry
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public string Reason { get; set; }
            public string Ip { get; set; }
            public string Created { get; set; }
        }
        #endregion

        private static long _sink;

        public static void RunAll(string outputPath)
        {
            Console.WriteLine($"OpenCirnix Benchmarks (After)");
            Console.WriteLine($"Runtime: {Environment.Version} | x64: {Environment.Is64BitProcess} | CPUs: {Environment.ProcessorCount}");
            Console.WriteLine($"Output:  {outputPath}");
            Console.WriteLine();

            BenchmarkReport report = new BenchmarkReport
            {
                TimestampUtc = DateTime.UtcNow.ToString("o"),
                Label = "After",
                RuntimeVersion = Environment.Version.ToString(),
                OSVersion = Environment.OSVersion.ToString(),
                Is64BitProcess = Environment.Is64BitProcess,
                ProcessorCount = Environment.ProcessorCount
            };

            string tempDir = Path.Combine(Path.GetTempPath(), $"opencirnix_bench_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                RunP1ReadFile(report, tempDir);
                RunP2TgaReader(report);
                RunP3MemoryBring(report);
                RunP4KeyboardHookSimulate(report);
                RunP5CheatPatternScan(report);
                RunP6SettingsCachedRead(report);
                RunP7SaveLoadRoundTrip(report);
                RunP9SetRTBText(report);
                RunP12Cryptography(report);
                RunP10HotkeyAndCommandLookup(report);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Warning: failed to delete temp dir: " + ex.Message);
                }
            }

            string outDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            string json = JsonConvert.SerializeObject(report, Formatting.Indented);
            File.WriteAllText(outputPath, json, Encoding.UTF8);

            Console.WriteLine();
            Console.WriteLine($"Recorded {report.Results.Count} benchmark(s) to {outputPath} (sink={_sink})");
            PrintSummaryTable(report);
        }

        private static BenchmarkResult Measure(
            string name,
            int warmupIterations,
            int iterations,
            long opsPerIteration,
            Action action,
            Func<string> getNotes = null,
            string status = "OK")
        {
            Console.Write($"  Running {name} (warmup={warmupIterations}, iter={iterations}, ops/iter={opsPerIteration})... ");

            for (int w = 0; w < warmupIterations; w++)
            {
                action();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long memBeforeForced = GC.GetTotalMemory(true);
            long memBeforeUnforced = GC.GetTotalMemory(false);
            int g0Before = GC.CollectionCount(0);
            int g1Before = GC.CollectionCount(1);
            int g2Before = GC.CollectionCount(2);

            double[] elapsedMs = new double[iterations];
            Stopwatch sw = new Stopwatch();

            for (int i = 0; i < iterations; i++)
            {
                sw.Restart();
                action();
                sw.Stop();
                elapsedMs[i] = sw.Elapsed.TotalMilliseconds;
            }

            int g0After = GC.CollectionCount(0);
            int g1After = GC.CollectionCount(1);
            int g2After = GC.CollectionCount(2);
            long memAfterUnforced = GC.GetTotalMemory(false);
            long memAfterForced = GC.GetTotalMemory(true);

            double[] sorted = (double[])elapsedMs.Clone();
            Array.Sort(sorted);
            double meanMs = elapsedMs.Average();
            double medianMs = sorted.Length % 2 == 1
                ? sorted[sorted.Length / 2]
                : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) * 0.5;
            double minMs = sorted[0];
            double maxMs = sorted[sorted.Length - 1];

            double meanNsPerOp = opsPerIteration > 0 ? (meanMs * 1_000_000.0) / opsPerIteration : 0;
            double medianNsPerOp = opsPerIteration > 0 ? (medianMs * 1_000_000.0) / opsPerIteration : 0;

            BenchmarkResult res = new BenchmarkResult
            {
                Name = name,
                WarmupIterations = warmupIterations,
                Iterations = iterations,
                OpsPerIteration = opsPerIteration,
                MeanMs = Math.Round(meanMs, 4),
                MedianMs = Math.Round(medianMs, 4),
                MinMs = Math.Round(minMs, 4),
                MaxMs = Math.Round(maxMs, 4),
                MeanNsPerOp = Math.Round(meanNsPerOp, 2),
                MedianNsPerOp = Math.Round(medianNsPerOp, 2),
                GcGen0 = g0After - g0Before,
                GcGen1 = g1After - g1Before,
                GcGen2 = g2After - g2Before,
                MemBeforeForcedBytes = memBeforeForced,
                MemAfterForcedBytes = memAfterForced,
                MemDeltaForcedBytes = memAfterForced - memBeforeForced,
                MemDeltaUnforcedBytes = memAfterUnforced - memBeforeUnforced,
                Status = status,
                Notes = getNotes != null ? getNotes() : string.Empty
            };

            Console.WriteLine($"median={res.MedianMs:F3} ms, mean={res.MeanMs:F3} ms, GC=({res.GcGen0}/{res.GcGen1}/{res.GcGen2})");
            return res;
        }

        private static void PrintSummaryTable(BenchmarkReport report)
        {
            Console.WriteLine();
            Console.WriteLine($"{"Benchmark",-38} {"Median(ms)",11} {"Mean(ms)",11} {"Med(ns/op)",13} {"GC(0/1/2)",11} {"MemDelta(B)",13} {"Status",-12}");
            Console.WriteLine(new string('-', 115));
            foreach (BenchmarkResult r in report.Results)
            {
                string gc = $"{r.GcGen0}/{r.GcGen1}/{r.GcGen2}";
                Console.WriteLine($"{r.Name,-38} {r.MedianMs,11:F3} {r.MeanMs,11:F3} {r.MedianNsPerOp,13:F1} {gc,11} {r.MemDeltaForcedBytes,13} {r.Status,-12}");
            }
        }

        #region P1: Globals.ReadFile (10 KB & 2 MB)
        private static void RunP1ReadFile(BenchmarkReport report, string tempDir)
        {
            string file10K = Path.Combine(tempDir, "sample_10kb.bin");
            string file2M = Path.Combine(tempDir, "sample_2mb.bin");

            byte[] data10K = CreateDeterministicBytes(10 * 1024, 42);
            byte[] data2M = CreateDeterministicBytes(2 * 1024 * 1024, 43);
            File.WriteAllBytes(file10K, data10K);
            File.WriteAllBytes(file2M, data2M);

            int lastLen10K = 0;
            report.Results.Add(Measure(
                "P1_ReadFile_10KB",
                warmupIterations: 1,
                iterations: 10,
                opsPerIteration: 1,
                action: () =>
                {
                    byte[] read = Globals.ReadFile(file10K).GetAwaiter().GetResult();
                    lastLen10K = read.Length;
                    _sink += read.Length;
                },
                getNotes: () => $"fileBytes={data10K.Length}; readBytes={lastLen10K}; legacy allocates 0x8000000 (128 MB) buffer + byte-by-byte copy"));

            int lastLen2M = 0;
            report.Results.Add(Measure(
                "P1_ReadFile_2MB",
                warmupIterations: 1,
                iterations: 5,
                opsPerIteration: 1,
                action: () =>
                {
                    byte[] read = Globals.ReadFile(file2M).GetAwaiter().GetResult();
                    lastLen2M = read.Length;
                    _sink += read.Length;
                },
                getNotes: () => $"fileBytes={data2M.Length}; readBytes={lastLen2M}; legacy allocates 0x8000000 (128 MB) buffer + byte-by-byte copy"));
        }
        #endregion

        #region P2: TgaReader (1920x1080 24-bit uncompressed & 512x512 32-bit RLE)
        private static void RunP2TgaReader(BenchmarkReport report)
        {
            byte[] tga1080p = CreateSynthetic24BitUncompressedTga(1920, 1080);
            byte[] tga512Rle = CreateSynthetic32BitRleTga(512, 512);

            string hash1080p;
            using (Bitmap bmp = TgaReader.Load(tga1080p))
            {
                hash1080p = ComputeBitmapPixelSha256(bmp);
            }
            if (!string.Equals(hash1080p, "5a9e76b7f8ff7b0394ee46363c13b446ae5cf6a018ea6ff6a12711dd32e4f252", StringComparison.Ordinal))
                throw new InvalidOperationException($"P2_TgaReader_1080p_24bit SHA-256 parity mismatch: {hash1080p}");
            report.ReferenceHashes["P2_TgaReader_1080p_24bit"] = hash1080p;

            string hash512Rle;
            using (Bitmap bmp = TgaReader.Load(tga512Rle))
            {
                hash512Rle = ComputeBitmapPixelSha256(bmp);
            }
            if (!string.Equals(hash512Rle, "5127e75e8137fa521e7777de31c158af6c95b9ccf87000d440cac48bd4cd258c", StringComparison.Ordinal))
                throw new InvalidOperationException($"P2_TgaReader_512_32bitRLE SHA-256 parity mismatch: {hash512Rle}");
            report.ReferenceHashes["P2_TgaReader_512_32bitRLE"] = hash512Rle;

            report.Results.Add(Measure(
                "P2_TgaReader_1080p_24bit",
                warmupIterations: 1,
                iterations: 10,
                opsPerIteration: 1,
                action: () =>
                {
                    using (Bitmap bmp = TgaReader.Load(tga1080p))
                    {
                        _sink += bmp.Width + bmp.Height;
                    }
                },
                getNotes: () => $"tgaBytes={tga1080p.Length}; size=1920x1080x24b; sha256={hash1080p}"));

            report.Results.Add(Measure(
                "P2_TgaReader_512_32bitRLE",
                warmupIterations: 1,
                iterations: 20,
                opsPerIteration: 1,
                action: () =>
                {
                    using (Bitmap bmp = TgaReader.Load(tga512Rle))
                    {
                        _sink += bmp.Width + bmp.Height;
                    }
                },
                getNotes: () => $"tgaBytes={tga512Rle.Length}; size=512x512x32bRLE; sha256={hash512Rle}"));
        }

        internal static byte[] CreateSynthetic24BitUncompressedTga(int width, int height)
        {
            int pixelBytes = width * height * 3;
            byte[] tga = new byte[18 + pixelBytes];
            tga[2] = 2; // uncompressed true-color
            WriteUInt16LE(tga, 12, (ushort)width);
            WriteUInt16LE(tga, 14, (ushort)height);
            tga[16] = 24;
            tga[17] = 0; // bottom-left origin

            int pos = 18;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    tga[pos++] = (byte)((x * 3 + y * 5) & 0xFF);       // B
                    tga[pos++] = (byte)((x * 7 + y * 2 + 64) & 0xFF);  // G
                    tga[pos++] = (byte)((x * 11 + y * 13 + 128) & 0xFF); // R
                }
            }
            return tga;
        }

        internal static byte[] CreateSynthetic32BitRleTga(int width, int height)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] header = new byte[18];
                header[2] = 10; // RLE true-color
                WriteUInt16LE(header, 12, (ushort)width);
                WriteUInt16LE(header, 14, (ushort)height);
                header[16] = 32;
                header[17] = 0; // bottom-left origin
                ms.Write(header, 0, header.Length);

                int totalPixels = width * height;
                int pixelIndex = 0;
                int packetIdx = 0;

                while (pixelIndex < totalPixels)
                {
                    int remaining = totalPixels - pixelIndex;
                    if ((packetIdx & 1) == 0)
                    {
                        // Run-length packet (up to 64 pixels)
                        int run = Math.Min(remaining, 16 + (packetIdx % 48));
                        ms.WriteByte((byte)(0x80 | (run - 1)));
                        byte b = (byte)((packetIdx * 29) & 0xFF);
                        byte g = (byte)((packetIdx * 53 + 40) & 0xFF);
                        byte r = (byte)((packetIdx * 97 + 80) & 0xFF);
                        byte a = (byte)((packetIdx * 13 + 160) & 0xFF);
                        ms.WriteByte(b);
                        ms.WriteByte(g);
                        ms.WriteByte(r);
                        ms.WriteByte(a);
                        pixelIndex += run;
                    }
                    else
                    {
                        // Raw packet (up to 32 pixels)
                        int run = Math.Min(remaining, 8 + (packetIdx % 25));
                        ms.WriteByte((byte)(run - 1));
                        for (int j = 0; j < run; j++)
                        {
                            int p = pixelIndex + j;
                            ms.WriteByte((byte)((p * 17) & 0xFF));
                            ms.WriteByte((byte)((p * 31 + 19) & 0xFF));
                            ms.WriteByte((byte)((p * 47 + 73) & 0xFF));
                            ms.WriteByte((byte)((p * 7 + 127) & 0xFF));
                        }
                        pixelIndex += run;
                    }
                    packetIdx++;
                }

                return ms.ToArray();
            }
        }

        internal static string ComputeBitmapPixelSha256(Bitmap bmp)
        {
            Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = bmp.Width * 4;
                byte[] pixels = new byte[rowBytes * bmp.Height];
                for (int y = 0; y < bmp.Height; y++)
                {
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(rowPtr, pixels, y * rowBytes, rowBytes);
                }
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(pixels);
                    return BytesToLowerHex(hash);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void WriteUInt16LE(byte[] buf, int offset, ushort value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
        #endregion

        #region P3: Cirnix.Memory.Component.Bring (self-process via delegate to actual internal method)
        private static void RunP3MemoryBring(BenchmarkReport report)
        {
            uint pid = (uint)Process.GetCurrentProcess().Id;
            IntPtr selfHandle = OpenProcess(PROCESS_ACCESS_LEGACY, false, pid);
            if (selfHandle == IntPtr.Zero)
            {
                report.Results.Add(new BenchmarkResult
                {
                    Name = "P3_Memory_Bring_SelfProcess",
                    Status = "ERROR",
                    Notes = $"OpenProcess failed with Win32 error {Marshal.GetLastWin32Error()}"
                });
                return;
            }

            IntPtr page = VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (page == IntPtr.Zero)
            {
                CloseHandle(selfHandle);
                report.Results.Add(new BenchmarkResult
                {
                    Name = "P3_Memory_Bring_SelfProcess",
                    Status = "ERROR",
                    Notes = $"VirtualAlloc failed with Win32 error {Marshal.GetLastWin32Error()}"
                });
                return;
            }

            byte[] seed = CreateDeterministicBytes(256, 99);
            Marshal.Copy(seed, 0, page, seed.Length);

            Type memCompType = typeof(Cirnix.Memory.Component);
            MethodInfo bringMethod = memCompType.GetMethod("Bring", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(IntPtr), typeof(int) }, null);
            FieldInfo handleField = typeof(Cirnix.Memory.Component.WarcraftInfo).GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic);

            if (bringMethod == null || handleField == null)
            {
                VirtualFree(page, UIntPtr.Zero, MEM_RELEASE);
                CloseHandle(selfHandle);
                report.Results.Add(new BenchmarkResult
                {
                    Name = "P3_Memory_Bring_SelfProcess",
                    Status = "ERROR",
                    Notes = "Could not bind Cirnix.Memory.Component.Bring or WarcraftInfo._handle"
                });
                return;
            }

            Func<IntPtr, int, byte[]> bring = (Func<IntPtr, int, byte[]>)Delegate.CreateDelegate(typeof(Func<IntPtr, int, byte[]>), bringMethod);
            Cirnix.Memory.Component.WarcraftInfo info = Cirnix.Memory.Component.Warcraft3Info;
            IntPtr savedHandle = (IntPtr)handleField.GetValue(info);

            try
            {
                handleField.SetValue(info, selfHandle);

                byte[] check = bring(page, 256);
                if (check == null || !check.SequenceEqual(seed))
                {
                    report.Results.Add(new BenchmarkResult
                    {
                        Name = "P3_Memory_Bring_SelfProcess",
                        Status = "ERROR",
                        Notes = "Initial Bring(page, 256) returned null or mismatched data"
                    });
                    return;
                }

                byte[] readBuf256 = new byte[256];
                if (!Cirnix.Memory.Component.TryReadBytes(page, readBuf256, 256) || !readBuf256.SequenceEqual(seed))
                {
                    report.Results.Add(new BenchmarkResult
                    {
                        Name = "P3_Memory_TryReadBytes_256B",
                        Status = "ERROR",
                        Notes = "Initial TryReadBytes(page, 256) failed or mismatched data"
                    });
                    return;
                }

                int expectedInt32 = BitConverter.ToInt32(seed, 0);
                if (!Cirnix.Memory.Component.TryReadInt32(page, out int actualInt32) || actualInt32 != expectedInt32)
                {
                    report.Results.Add(new BenchmarkResult
                    {
                        Name = "P3_Memory_TryReadInt32_4B",
                        Status = "ERROR",
                        Notes = "Initial TryReadInt32(page) failed or mismatched data"
                    });
                    return;
                }

                const int opsPerIter = 10000;
                report.Results.Add(Measure(
                    "P3_Memory_Bring_SelfProcess_256B",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: opsPerIter,
                    action: () =>
                    {
                        for (int i = 0; i < opsPerIter; i++)
                        {
                            byte[] buf = bring(page, 256);
                            _sink += buf[0];
                        }
                    },
                    getNotes: () => "Cirnix.Memory.Component.Bring via static delegate (no VirtualProtectEx)"));

                report.Results.Add(Measure(
                    "P3_Memory_Bring_SelfProcess_4B",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: opsPerIter,
                    action: () =>
                    {
                        for (int i = 0; i < opsPerIter; i++)
                        {
                            byte[] buf = bring(page, 4);
                            _sink += buf[0];
                        }
                    },
                    getNotes: () => "Cirnix.Memory.Component.Bring(addr, 4) via static delegate (no VirtualProtectEx)"));

                report.Results.Add(Measure(
                    "P3_Memory_TryReadBytes_256B",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: opsPerIter,
                    action: () =>
                    {
                        for (int i = 0; i < opsPerIter; i++)
                        {
                            Cirnix.Memory.Component.TryReadBytes(page, readBuf256, 256);
                            _sink += readBuf256[0];
                        }
                    },
                    getNotes: () => "Zero-alloc Cirnix.Memory.Component.TryReadBytes(page, buf, 256)"));

                report.Results.Add(Measure(
                    "P3_Memory_TryReadInt32_4B",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: opsPerIter,
                    action: () =>
                    {
                        for (int i = 0; i < opsPerIter; i++)
                        {
                            Cirnix.Memory.Component.TryReadInt32(page, out int val);
                            _sink += val;
                        }
                    },
                    getNotes: () => "Zero-alloc Cirnix.Memory.Component.TryReadInt32(page, out int)"));
            }
            finally
            {
                handleField.SetValue(info, savedHandle);
                VirtualFree(page, UIntPtr.Zero, MEM_RELEASE);
                CloseHandle(selfHandle);
            }
        }
        #endregion

        #region P5: CheatSetPhases pattern scan on synthetic 5 MB war3map.j
        private static void RunP5CheatPatternScan(BenchmarkReport report)
        {
            FieldInfo phasesField = typeof(Globals).GetField("CheatSetPhases", BindingFlags.Static | BindingFlags.NonPublic);
            string[] phases = phasesField != null ? (string[])phasesField.GetValue(null) : null;
            if (phases == null || phases.Length == 0)
            {
                phases = Cirnix.Global.Properties.Resources.CheatSetPhrase.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            }

            // Build synthetic clean 5 MB war3map.j byte[] (worst-case scan: no cheat phrases present)
            const int targetSize = 5 * 1024 * 1024;
            const string lineTemplate = "function Trig_Bench_Func_001 takes nothing returns nothing\r\n    call DisplayTextToPlayer(Player(0), 0, 0, \"Clean map script line 0123456789ABCDEF\")\r\nendfunction\r\n";
            byte[] templateBytes = Encoding.UTF8.GetBytes(lineTemplate);
            byte[] jassBytes = new byte[targetSize];
            int offset = 0;
            while (offset < targetSize)
            {
                int copy = Math.Min(templateBytes.Length, targetSize - offset);
                Buffer.BlockCopy(templateBytes, 0, jassBytes, offset, copy);
                offset += copy;
            }

            bool lastFound = false;
            report.Results.Add(Measure(
                "P5_IsCheatMap_PatternScan_LegacyWithGC",
                warmupIterations: 1,
                iterations: 5,
                opsPerIteration: 1,
                action: () =>
                {
                    bool result = Globals.ScanCheatScriptBytes(jassBytes);
                    lastFound = result;
                    _sink += result ? 1 : 0;
                },
                getNotes: () => $"jassBytes={jassBytes.Length}; phraseCount={phases.Length}; matched={lastFound}; optimized ByteAhoCorasick via Globals.ScanCheatScriptBytes (no UTF-16 decode, no GC.Collect)"));

            report.Results.Add(Measure(
                "P5_IsCheatMap_PatternScan_NoGC",
                warmupIterations: 1,
                iterations: 10,
                opsPerIteration: 1,
                action: () =>
                {
                    bool result = Globals.ScanCheatScriptBytes(jassBytes);
                    lastFound = result;
                    _sink += result ? 1 : 0;
                },
                getNotes: () => $"jassBytes={jassBytes.Length}; phraseCount={phases.Length}; matched={lastFound}; optimized ByteAhoCorasick via Globals.ScanCheatScriptBytes"));
        }

        private static void RunP4KeyboardHookSimulate(BenchmarkReport report)
        {
            HotkeyList savedHotkeys = Globals.hotkeyList;
            HotkeyList benchHotkeys = new HotkeyList();
            benchHotkeys.SetBlockedKey(Keys.Escape, true, out _);
            benchHotkeys.SetBlockedKey(Keys.Space, true, out _);
            Globals.hotkeyList = benchHotkeys;

            const int ops = 1_000_000;
            try
            {
                report.Results.Add(Measure(
                    "P4_KeyboardHook_Simulate_1M",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: ops,
                    action: () =>
                    {
                        int sum = 0;
                        // 1M iterations spanning non-War3, unbound War3, and BlockOnly ESC/Space
                        for (int i = 0; i < ops; i++)
                        {
                            int mode = i & 3;
                            if (mode == 0)
                                sum += Cirnix.KeyHook.KeyboardHooker.SimulateDispatchForTest((int)Keys.A, true, false, true, false);
                            else if (mode == 1)
                                sum += Cirnix.KeyHook.KeyboardHooker.SimulateDispatchForTest((int)Keys.B, true, true, true, false);
                            else if (mode == 2)
                                sum += Cirnix.KeyHook.KeyboardHooker.SimulateDispatchForTest((int)Keys.Escape, true, true, true, false);
                            else
                                sum += Cirnix.KeyHook.KeyboardHooker.SimulateDispatchForTest((int)Keys.Space, true, true, true, false);
                        }
                        _sink += sum;
                    },
                    getNotes: () => "1M SimulateDispatchForTest calls (non-War3 + unbound War3 + BlockOnly ESC/Space)"));
            }
            finally
            {
                Globals.hotkeyList = savedHotkeys;
            }
        }

        private static void RunP6SettingsCachedRead(BenchmarkReport report)
        {
            // Prime cache once via reads (no writes)
            _sink += Settings.GlobalDelay;
            _sink += Settings.GameDelay;
            _sink += Settings.IsBlockEsc ? 1 : 0;
            _sink += (Settings.Language ?? string.Empty).Length;

            const int ops = 100000;
            report.Results.Add(Measure(
                "P6_Settings_CachedRead_100k",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: ops,
                action: () =>
                {
                    int acc = 0;
                    for (int i = 0; i < ops; i++)
                    {
                        int sel = i & 3;
                        if (sel == 0) acc += Settings.GlobalDelay;
                        else if (sel == 1) acc += Settings.GameDelay;
                        else if (sel == 2) acc += Settings.IsBlockEsc ? 1 : 0;
                        else acc += (Settings.Language ?? string.Empty).Length;
                    }
                    _sink += acc;
                },
                getNotes: () => "100k cached Settings reads (GlobalDelay/GameDelay/IsBlockEsc/Language)"));
        }
        #endregion

        #region P7: SaveLoad.Save & SaveLoad.Load<T> (~20 KB sample model)
        private static void RunP7SaveLoadRoundTrip(BenchmarkReport report)
        {
            SampleSaveModel model = BuildSampleSaveModel(20 * 1024);
            string sampleJson = JsonConvert.SerializeObject(model);
            int jsonBytes = Encoding.UTF8.GetByteCount(sampleJson);

            bool createdDir = false;
            if (!Directory.Exists(Globals.ResourcePath))
            {
                Directory.CreateDirectory(Globals.ResourcePath);
                createdDir = true;
            }

            string tempFileName = $"cirnix_bench_saveload_{Guid.NewGuid():N}.gz";
            string fullPath = Path.Combine(Globals.ResourcePath, tempFileName);
            long gzBytes = 0;
            string roundTripStatus = "unknown";

            try
            {
                // Verify round-trip once cleanly without crashing suite if B1 triggers
                SaveLoad.Save(tempFileName, model);
                if (File.Exists(fullPath)) gzBytes = new FileInfo(fullPath).Length;

                try
                {
                    SampleSaveModel loaded = SaveLoad.Load<SampleSaveModel>(tempFileName);
                    if (loaded == null)
                    {
                        roundTripStatus = "LOAD_RETURNED_DEFAULT_B1";
                    }
                    else if (loaded.Entries == null || loaded.Entries.Count != model.Entries.Count)
                    {
                        roundTripStatus = $"LOAD_MISMATCH_B1 (expected={model.Entries.Count}, actual={loaded.Entries?.Count ?? -1})";
                    }
                    else
                    {
                        roundTripStatus = "ROUNDTRIP_OK";
                    }
                }
                catch (Exception ex)
                {
                    roundTripStatus = $"LOAD_THREW_{ex.GetType().Name}";
                }

                string statusLabel = roundTripStatus == "ROUNDTRIP_OK" ? "OK" : "BUG_B1";

                report.Results.Add(Measure(
                    "P7_SaveLoad_RoundTrip_20KB",
                    warmupIterations: 1,
                    iterations: 30,
                    opsPerIteration: 1,
                    action: () =>
                    {
                        SaveLoad.Save(tempFileName, model);
                        SampleSaveModel loaded = SaveLoad.Load<SampleSaveModel>(tempFileName);
                        _sink += loaded?.Entries?.Count ?? 0;
                    },
                    getNotes: () => $"jsonBytes={jsonBytes}; gzipBytes={gzBytes}; entries={model.Entries.Count}; verify={roundTripStatus}",
                    status: statusLabel));
            }
            finally
            {
                try
                {
                    if (File.Exists(fullPath)) File.Delete(fullPath);
                    if (createdDir && Directory.Exists(Globals.ResourcePath) && !Directory.EnumerateFileSystemEntries(Globals.ResourcePath).Any())
                    {
                        Directory.Delete(Globals.ResourcePath);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Warning: failed to cleanup SaveLoad temp file: " + ex.Message);
                }
            }
        }

        private static SampleSaveModel BuildSampleSaveModel(int approxJsonBytes)
        {
            List<SampleSaveEntry> entries = new List<SampleSaveEntry>();
            int id = 1;
            int approxPerEntry = 135;
            int count = Math.Max(10, approxJsonBytes / approxPerEntry);
            for (int i = 0; i < count; i++)
            {
                entries.Add(new SampleSaveEntry
                {
                    Id = id++,
                    Name = $"Player_{i:D4}_OpenCirnix",
                    Reason = $"Synthetic benchmark entry payload for SaveLoad round-trip #{i:D4}",
                    Ip = $"192.168.{(i / 250) % 256}.{i % 250 + 1}",
                    Created = "2026-12-20T06:00:00Z"
                });
            }
            return new SampleSaveModel
            {
                Version = "1.0-bench",
                UpdatedAt = new DateTime(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc),
                Entries = entries
            };
        }
        #endregion

        #region P9: Cirnix.Forms.Component.SetRTBText (500 tagged lines on STA thread)
        private static void RunP9SetRTBText(BenchmarkReport report)
        {
            StringBuilder sb = new StringBuilder(500 * 64);
            for (int i = 0; i < 500; i++)
            {
                sb.Append("|Cffff0000[Line ").Append(i.ToString("D3")).Append("] Sample tagged line content|R|n");
            }
            string payload = sb.ToString();

            BenchmarkResult result = null;
            Exception threadEx = null;

            Action staWork = () =>
            {
                try
                {
                    using (RichTextBox rtb = new RichTextBox())
                    {
                        rtb.Size = new Size(800, 600);
                        IntPtr handle = rtb.Handle; // ensure underlying Win32 RichEdit handle exists
                        _sink += handle.ToInt64();

                        int finalTextLen = 0;
                        int finalLines = 0;
                        RichTextBox rtbLocal = rtb;

                        result = Measure(
                            "P9_SetRTBText_500Lines",
                            warmupIterations: 1,
                            iterations: 5,
                            opsPerIteration: 1,
                            action: () =>
                            {
                                Cirnix.Forms.Component.SetRTBText(ref rtbLocal, payload, IsNew: true, IsNegative: false, IsMiddleSort: false);
                                finalTextLen = rtbLocal.TextLength;
                                finalLines = rtbLocal.Lines.Length;
                                _sink += finalTextLen;
                            },
                            getNotes: () => $"inputChars={payload.Length}; tags=500*(|C...|R|n); outTextLen={finalTextLen}; outLines={finalLines}");
                    }
                }
                catch (Exception ex)
                {
                    threadEx = ex;
                }
            };

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                staWork();
            }
            else
            {
                Thread staThread = new Thread(() => staWork());
                staThread.SetApartmentState(ApartmentState.STA);
                staThread.Start();
                staThread.Join();
            }

            if (threadEx != null)
            {
                report.Results.Add(new BenchmarkResult
                {
                    Name = "P9_SetRTBText_500Lines",
                    Status = "ERROR",
                    Notes = $"{threadEx.GetType().Name}: {threadEx.Message}"
                });
            }
            else if (result != null)
            {
                report.Results.Add(result);
            }
        }
        #endregion

        #region P12: Cryptography SHA256 & MD5 (4 KB & 64 KB)
        private static void RunP12Cryptography(BenchmarkReport report)
        {
            string data4K = Encoding.ASCII.GetString(CreateDeterministicAsciiBytes(4 * 1024, 123));
            string data64K = Encoding.ASCII.GetString(CreateDeterministicAsciiBytes(64 * 1024, 456));

            string md5_4k = Cryptography.HashToMD5(data4K);
            string md5_64k = Cryptography.HashToMD5(data64K);
            string sha256_4k = Cryptography.HashToSHA256(data4K);
            string sha256_64k = Cryptography.HashToSHA256(data64K);

            if (!string.Equals(md5_4k, "b3e46bf899d0b9180d56b74b2ba62280", StringComparison.Ordinal))
                throw new InvalidOperationException($"P12_MD5_4KB mismatch: {md5_4k}");
            if (!string.Equals(md5_64k, "92f05bf342933badcc756f68ad5faebd", StringComparison.Ordinal))
                throw new InvalidOperationException($"P12_MD5_64KB mismatch: {md5_64k}");
            if (!string.Equals(sha256_4k, "d73539d2b3e856daeba233976ed45e7f77824f1e61432d9163c63990d9360cb2", StringComparison.Ordinal))
                throw new InvalidOperationException($"P12_SHA256_4KB mismatch: {sha256_4k}");
            if (!string.Equals(sha256_64k, "55bed5fdfa438b5a24a50033c5024546b172247c0f3c90eae845e1af370b9205", StringComparison.Ordinal))
                throw new InvalidOperationException($"P12_SHA256_64KB mismatch: {sha256_64k}");

            report.ReferenceHashes["P12_MD5_4KB"] = md5_4k;
            report.ReferenceHashes["P12_MD5_64KB"] = md5_64k;
            report.ReferenceHashes["P12_SHA256_4KB"] = sha256_4k;
            report.ReferenceHashes["P12_SHA256_64KB"] = sha256_64k;

            const int ops4K = 1000;
            const int ops64K = 200;

            report.Results.Add(Measure(
                "P12_Cryptography_MD5_4KB",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: ops4K,
                action: () =>
                {
                    for (int i = 0; i < ops4K; i++)
                    {
                        _sink += Cryptography.HashToMD5(data4K)[0];
                    }
                },
                getNotes: () => $"chars={data4K.Length}; hash={md5_4k}"));

            report.Results.Add(Measure(
                "P12_Cryptography_MD5_64KB",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: ops64K,
                action: () =>
                {
                    for (int i = 0; i < ops64K; i++)
                    {
                        _sink += Cryptography.HashToMD5(data64K)[0];
                    }
                },
                getNotes: () => $"chars={data64K.Length}; hash={md5_64k}"));

            report.Results.Add(Measure(
                "P12_Cryptography_SHA256_4KB",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: ops4K,
                action: () =>
                {
                    for (int i = 0; i < ops4K; i++)
                    {
                        _sink += Cryptography.HashToSHA256(data4K)[0];
                    }
                },
                getNotes: () => $"chars={data4K.Length}; hash={sha256_4k}"));

            report.Results.Add(Measure(
                "P12_Cryptography_SHA256_64KB",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: ops64K,
                action: () =>
                {
                    for (int i = 0; i < ops64K; i++)
                    {
                        _sink += Cryptography.HashToSHA256(data64K)[0];
                    }
                },
                getNotes: () => $"chars={data64K.Length}; hash={sha256_64k}"));
        }
        #endregion

        private struct CmdDef
        {
            public readonly string Eng;
            public readonly string Kor;
            public readonly CommandTag Tag;
            public CmdDef(string eng, string kor, CommandTag tag)
            {
                Eng = eng;
                Kor = kor;
                Tag = tag;
            }
        }

        #region P10: HotkeyList / CommandList linear lookup (100k lookups)
        private static void RunP10HotkeyAndCommandLookup(BenchmarkReport report)
        {
            HotkeyList savedHotkeys = Globals.hotkeyList;
            HotkeyList benchHotkeys = new HotkeyList();
            Action<Keys> noopKey = _ => { };
            Keys[] registeredKeys = new[]
            {
                Keys.Q, Keys.W, Keys.E, Keys.R, Keys.T, Keys.D, Keys.F, Keys.G, Keys.A, Keys.Z, Keys.X, Keys.C, Keys.V,
                Keys.NumPad7, Keys.NumPad8, Keys.NumPad4, Keys.NumPad5, Keys.NumPad1, Keys.NumPad2,
                Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10,
                Keys.Insert, Keys.Delete, Keys.End
            };
            foreach (Keys k in registeredKeys)
            {
                benchHotkeys.Register(k, noopKey, k);
            }

            // 64 lookup probes: 32 hits (0..31) + 32 misses (unregistered keys)
            Keys[] keyProbes = new Keys[64];
            for (int i = 0; i < 32; i++) keyProbes[i] = registeredKeys[i];
            Keys[] missKeys = new[]
            {
                Keys.B, Keys.H, Keys.I, Keys.J, Keys.K, Keys.L, Keys.M, Keys.N, Keys.O, Keys.P, Keys.S, Keys.U, Keys.Y,
                Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9,
                Keys.F11, Keys.F12, Keys.Home, Keys.PageUp, Keys.PageDown, Keys.Tab, Keys.Space, Keys.Escape, Keys.Back
            };
            for (int i = 0; i < 32; i++) keyProbes[32 + i] = missKeys[i];

            try
            {
                Globals.hotkeyList = benchHotkeys;
                const int totalLookups = 100000;
                report.Results.Add(Measure(
                    "P10_Hotkey_LinearLookup_100k",
                    warmupIterations: 2,
                    iterations: 10,
                    opsPerIteration: totalLookups,
                    action: () =>
                    {
                        int hits = 0;
                        for (int i = 0; i < totalLookups; i++)
                        {
                            if (benchHotkeys.GetEntry((int)keyProbes[i & 63]) != null) hits++;
                        }
                        _sink += hits;
                    },
                    getNotes: () => $"listCount={benchHotkeys.Count}; lookups={totalLookups}; probes=50% hit / 50% miss via O(1) HotkeyList.GetEntry(vk)"));
            }
            finally
            {
                Globals.hotkeyList = savedHotkeys;
            }

            CommandList benchCommands = new CommandList();
            Action<string[]> noopCmd = _ => { };
            CmdDef[] cmdDefs = new[]
            {
                new CmdDef("lc", "ㅣㅊ", CommandTag.Default), new CmdDef("tlc", "싳", CommandTag.Default), new CmdDef("olc", "ㅐㅣㅊ", CommandTag.Default),
                new CmdDef("dr", "ㅇㄱ", CommandTag.Default), new CmdDef("ss", "ㄴㄴ", CommandTag.Default), new CmdDef("hp", "ㅗㅔ", CommandTag.Default),
                new CmdDef("dice", "주사위", CommandTag.Default), new CmdDef("rg", "ㄱㅎ", CommandTag.Default), new CmdDef("save", "", CommandTag.Chat),
                new CmdDef("cam", "시야", CommandTag.Default), new CmdDef("camx", "ㅊ믙", CommandTag.Default), new CmdDef("camy", "ㅊ므ㅛ", CommandTag.Default),
                new CmdDef("mo", "ㅡㅐ", CommandTag.Default), new CmdDef("exit", "종료", CommandTag.Default), new CmdDef("cmd", "층", CommandTag.Default),
                new CmdDef("set", "ㄴㄷㅅ", CommandTag.Default), new CmdDef("chk", "체크", CommandTag.Default), new CmdDef("map", "맵", CommandTag.Default),
                new CmdDef("mset", "ㅡㄴㄷㅅ", CommandTag.Default), new CmdDef("kr", "키리맵핑", CommandTag.Default), new CmdDef("rs", "ㄱㄴ", CommandTag.Default),
                new CmdDef("ms", "ㅡㄴ", CommandTag.Default), new CmdDef("rework", "ㄱㄷ재가", CommandTag.Default), new CmdDef("j", "ㅓ", CommandTag.Default),
                new CmdDef("c", "ㅊ", CommandTag.Default), new CmdDef("dbg", "윻", CommandTag.Default), new CmdDef("wa", "ㅈㅁ", CommandTag.Default),
                new CmdDef("va", "ㅍㅁ", CommandTag.Default), new CmdDef("max", "ㅡㅁㅌ", CommandTag.Default), new CmdDef("min", "ㅡㅑㅜ", CommandTag.Default),
                new CmdDef("as", "ㅁㄴ", CommandTag.Default), new CmdDef("rl", "기", CommandTag.Default)
            };
            foreach (CmdDef def in cmdDefs)
            {
                benchCommands.Register(def.Eng, def.Kor, noopCmd, def.Tag);
            }

            string[] cmdProbes = new string[64];
            for (int i = 0; i < 32; i++)
            {
                cmdProbes[i] = (i & 1) == 0 ? cmdDefs[i].Eng.ToUpperInvariant() : (string.IsNullOrEmpty(cmdDefs[i].Kor) ? cmdDefs[i].Eng : cmdDefs[i].Kor);
            }
            for (int i = 0; i < 32; i++)
            {
                cmdProbes[32 + i] = $"unknown_cmd_{i:D2}";
            }

            const int cmdLookups = 100000;
            report.Results.Add(Measure(
                "P10_Command_LinearLookup_100k",
                warmupIterations: 2,
                iterations: 10,
                opsPerIteration: cmdLookups,
                action: () =>
                {
                    int hits = 0;
                    for (int i = 0; i < cmdLookups; i++)
                    {
                        string query = cmdProbes[i & 63];
                        if (benchCommands.TryGetCommand(query, CommandTag.Default, out _)) hits++;
                    }
                    _sink += hits;
                },
                getNotes: () => $"listCount={benchCommands.Count}; lookups={cmdLookups}; probes=50% hit (eng/kor) / 50% miss via O(1) CommandList.TryGetCommand"));
        }
        #endregion

        #region Helpers
        private static byte[] CreateDeterministicBytes(int length, int seed)
        {
            Random rng = new Random(seed);
            byte[] data = new byte[length];
            rng.NextBytes(data);
            return data;
        }

        private static byte[] CreateDeterministicAsciiBytes(int length, int seed)
        {
            Random rng = new Random(seed);
            byte[] data = new byte[length];
            for (int i = 0; i < length; i++)
            {
                data[i] = (byte)(32 + rng.Next(95)); // printable ASCII
            }
            return data;
        }

        private static string BytesToLowerHex(byte[] bytes)
        {
            char[] chars = new char[bytes.Length * 2];
            const string hex = "0123456789abcdef";
            for (int i = 0; i < bytes.Length; i++)
            {
                int b = bytes[i];
                chars[i * 2] = hex[b >> 4];
                chars[i * 2 + 1] = hex[b & 0x0F];
            }
            return new string(chars);
        }
        #endregion
    }
}
