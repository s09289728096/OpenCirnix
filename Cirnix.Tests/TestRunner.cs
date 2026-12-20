using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Cirnix.Global;

namespace Cirnix.Tests
{
    internal static class TestRunner
    {
        private sealed class TestCase
        {
            public string Name { get; set; }
            public Action Body { get; set; }
        }

        public static int RunAll()
        {
            List<TestCase> tests = BuildTests();
            Console.WriteLine($"Running {tests.Count} test(s)...");
            Console.WriteLine();

            int passed = 0;
            int failed = 0;
            Stopwatch totalSw = Stopwatch.StartNew();

            foreach (TestCase test in tests)
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    test.Body();
                    sw.Stop();
                    passed++;
                    Console.WriteLine($"[PASS] {test.Name} ({sw.Elapsed.TotalMilliseconds:F2} ms)");
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    failed++;
                    Console.WriteLine($"[FAIL] {test.Name} ({sw.Elapsed.TotalMilliseconds:F2} ms)");
                    Console.WriteLine($"       {ex.GetType().Name}: {ex.Message}");
                }
            }

            totalSw.Stop();
            Console.WriteLine();
            Console.WriteLine($"Summary: {passed} passed, {failed} failed, {tests.Count} total ({totalSw.Elapsed.TotalMilliseconds:F2} ms)");
            return failed;
        }

        private static List<TestCase> BuildTests()
        {
            List<TestCase> tests = new List<TestCase>
            {
                new TestCase { Name = "Cryptography_KnownVectors_EmptyAndHello", Body = TestCryptographyKnownVectors },
                new TestCase { Name = "TgaReader_Synthetic_24bit_HeaderAndSize", Body = TestTgaReaderSynthetic24Bit },
                new TestCase { Name = "TgaReader_Synthetic_32bitRLE_HeaderAndSize", Body = TestTgaReaderSynthetic32BitRle },
                new TestCase { Name = "ReadFile_RoundTrip_SmallTempFile", Body = TestReadFileSmallTempFile },
                new TestCase { Name = "CommandList_RegisterAndCompare", Body = TestCommandListRegisterAndCompare },
            };

            RegressionTests.RegisterTests((name, body) => tests.Add(new TestCase { Name = name, Body = body }));
            return tests;
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException($"{message} (expected: {expected}, actual: {actual})");
            }
        }

        private static void TestCryptographyKnownVectors()
        {
            AssertEqual("d41d8cd98f00b204e9800998ecf8427e", Cryptography.HashToMD5(string.Empty), "MD5('') mismatch");
            AssertEqual("5d41402abc4b2a76b9719d911017c592", Cryptography.HashToMD5("hello"), "MD5('hello') mismatch");
            AssertEqual("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", Cryptography.HashToSHA256(string.Empty), "SHA256('') mismatch");
            AssertEqual("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", Cryptography.HashToSHA256("hello"), "SHA256('hello') mismatch");
        }

        private static void TestTgaReaderSynthetic24Bit()
        {
            byte[] tga = BaselineBenchmarks.CreateSynthetic24BitUncompressedTga(64, 32);
            using (Bitmap bmp = TgaReader.Load(tga))
            {
                AssertEqual(64, bmp.Width, "Width mismatch");
                AssertEqual(32, bmp.Height, "Height mismatch");
                AssertEqual(PixelFormat.Format32bppArgb, bmp.PixelFormat, "PixelFormat mismatch");
                string hash = BaselineBenchmarks.ComputeBitmapPixelSha256(bmp);
                AssertTrue(!string.IsNullOrEmpty(hash) && hash.Length == 64, "Invalid pixel SHA-256");
            }
        }

        private static void TestTgaReaderSynthetic32BitRle()
        {
            byte[] tga = BaselineBenchmarks.CreateSynthetic32BitRleTga(64, 64);
            using (Bitmap bmp = TgaReader.Load(tga))
            {
                AssertEqual(64, bmp.Width, "Width mismatch");
                AssertEqual(64, bmp.Height, "Height mismatch");
                AssertEqual(PixelFormat.Format32bppArgb, bmp.PixelFormat, "PixelFormat mismatch");
                string hash = BaselineBenchmarks.ComputeBitmapPixelSha256(bmp);
                AssertTrue(!string.IsNullOrEmpty(hash) && hash.Length == 64, "Invalid pixel SHA-256");
            }
        }

        private static void TestReadFileSmallTempFile()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"cirnix_test_{Guid.NewGuid():N}.bin");
            try
            {
                byte[] expected = Encoding.UTF8.GetBytes("OpenCirnix ReadFile sanity test payload 0123456789");
                File.WriteAllBytes(tempFile, expected);
                byte[] actual = Globals.ReadFile(tempFile).GetAwaiter().GetResult();
                AssertEqual(expected.Length, actual.Length, "ReadFile length mismatch");
                for (int i = 0; i < expected.Length; i++)
                {
                    AssertEqual(expected[i], actual[i], $"ReadFile byte mismatch at {i}");
                }
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        private static void TestCommandListRegisterAndCompare()
        {
            CommandList list = new CommandList();
            list.Register("dr", "ㅇㄱ", _ => { });
            CommandComponent found = list.Find(item => item.Tag == CommandTag.Default && item.CompareCommand("DR"));
            AssertTrue(found != null, "Expected to find command 'DR'");
            AssertTrue(found.CompareCommand("ㅇㄱ"), "Expected Korean alias match");
        }
    }
}
