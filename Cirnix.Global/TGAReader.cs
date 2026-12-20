using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;

/*

Decoder for Targa (.TGA) images.
Supports pretty much the full Targa specification (all bit
depths, etc).  At the very least, it decodes all TGA images that
I've found in the wild.  If you find one that it fails to decode,
let me know!

Copyright 2013-2016 Dmitry Brant
http://dmitrybrant.com

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

   http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.

*/

namespace Cirnix.Global
{
    /// <summary>
    /// Handles reading Targa (.TGA) images.
    /// </summary>
    public static class TgaReader
    {
        /// <summary>
        /// Decodes a TGA byte array and saves it to disk with the given extension.
        /// </summary>
        public static bool SaveTo(byte[] buffer, string filePath, string extension)
        {
            if (buffer == null || buffer.Length == 0 || string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(extension))
                return false;

            try
            {
                ImageFormat format;
                string normalizedExt;
                switch (extension.Replace(".", string.Empty).ToUpperInvariant())
                {
                    case "PNG":
                        format = ImageFormat.Png;
                        normalizedExt = ".png";
                        break;
                    case "JPG":
                    case "JPEG":
                        format = ImageFormat.Jpeg;
                        normalizedExt = ".jpg";
                        break;
                    case "BMP":
                        format = ImageFormat.Bmp;
                        normalizedExt = ".bmp";
                        break;
                    case "GIF":
                        format = ImageFormat.Gif;
                        normalizedExt = ".gif";
                        break;
                    default:
                        return false;
                }

                using (MemoryStream f = new MemoryStream(buffer, false))
                using (Bitmap bmp = Load(f))
                {
                    if (bmp == null) return false;
                    bmp.Save(filePath + normalizedExt, format);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reads a Targa (.TGA) image from a byte array.
        /// </summary>
        public static Bitmap Load(byte[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            using (MemoryStream f = new MemoryStream(buffer, false))
            {
                return Load(f);
            }
        }

        /// <summary>
        /// Reads a Targa (.TGA) image from a stream directly into a locked 32bpp ARGB Bitmap,
        /// folding orientation flags into the row/column traversal with zero RotateFlip or LOH intermediate array.
        /// </summary>
        public static unsafe Bitmap Load(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));

            byte[] header = new byte[18];
            if (ReadExact(stream, header, 0, 18) < 18)
                throw new InvalidDataException("TGA header is truncated.");

            byte idFieldLength = header[0];
            byte colorMap = header[1];
            byte imageType = header[2];
            ushort colorMapOffset = ReadUInt16LE(header, 3);
            ushort colorsUsed = ReadUInt16LE(header, 5);
            byte bitsPerColorMap = header[7];
            ushort imgWidth = ReadUInt16LE(header, 12);
            ushort imgHeight = ReadUInt16LE(header, 14);
            byte bitsPerPixel = header[16];
            byte imgFlags = header[17];

            if (colorMap > 1)
                throw new ApplicationException("This is not a valid TGA file.");

            if (idFieldLength > 0)
            {
                byte[] idBytes = new byte[idFieldLength];
                ReadExact(stream, idBytes, 0, idFieldLength);
            }

            if ((imageType > 11) || ((imageType > 3) && (imageType < 9)))
                throw new ApplicationException("This image type (" + imageType + ") is not supported.");

            if (bitsPerPixel != 8 && bitsPerPixel != 15 && bitsPerPixel != 16 && bitsPerPixel != 24 && bitsPerPixel != 32)
                throw new ApplicationException("Number of bits per pixel (" + bitsPerPixel + ") is not supported.");

            if (colorMap > 0 && bitsPerColorMap != 15 && bitsPerColorMap != 16 && bitsPerColorMap != 24 && bitsPerColorMap != 32)
                throw new ApplicationException("Number of bits per color map (" + bitsPerColorMap + ") is not supported.");

            if (imgWidth == 0 || imgHeight == 0)
                throw new InvalidDataException("TGA image dimensions must be positive.");

            long totalBytes = (long)imgWidth * imgHeight * 4L;
            if (totalBytes <= 0 || totalBytes > int.MaxValue)
                throw new InvalidDataException("TGA image dimensions overflow buffer limits.");

            uint[] palette = null;
            if (colorMap > 0)
            {
                int paletteEntries = colorMapOffset + colorsUsed;
                if (paletteEntries > 65536)
                    throw new InvalidDataException("TGA palette size exceeds valid bounds.");
                palette = new uint[paletteEntries];
                if (bitsPerColorMap == 24)
                {
                    byte[] palBuf = new byte[colorsUsed * 3];
                    ReadExact(stream, palBuf, 0, palBuf.Length);
                    for (int i = 0; i < colorsUsed; i++)
                    {
                        int p = i * 3;
                        palette[colorMapOffset + i] = 0xFF000000u
                            | ((uint)palBuf[p] << 16)
                            | ((uint)palBuf[p + 1] << 8)
                            | palBuf[p + 2];
                    }
                }
                else if (bitsPerColorMap == 32)
                {
                    byte[] palBuf = new byte[colorsUsed * 4];
                    ReadExact(stream, palBuf, 0, palBuf.Length);
                    for (int i = 0; i < colorsUsed; i++)
                    {
                        int p = i * 4;
                        palette[colorMapOffset + i] = 0xFF000000u
                            | ((uint)palBuf[p] << 16)
                            | ((uint)palBuf[p + 1] << 8)
                            | palBuf[p + 2];
                    }
                }
                else // 15 or 16
                {
                    byte[] palBuf = new byte[colorsUsed * 2];
                    ReadExact(stream, palBuf, 0, palBuf.Length);
                    for (int i = 0; i < colorsUsed; i++)
                    {
                        int hi = palBuf[i * 2];
                        int lo = palBuf[i * 2 + 1];
                        palette[colorMapOffset + i] = 0xFF000000u
                            | ((uint)((hi & 0x1F) << 3) << 16)
                            | ((uint)((((lo & 0x3) << 3) + ((hi & 0xE0) >> 5)) << 3) << 8)
                            | (uint)(((lo & 0x7F) >> 2) << 3);
                    }
                }
            }

            // Orientation bit 4 = flip horizontally, bit 5 = top-left origin.
            // Baseline drew bottom-to-top, left-to-right, then applied RotateFlip:
            //   0 => row imgHeight-1 -> 0, col 0 -> imgWidth-1
            //   1 => FlipX: row imgHeight-1 -> 0, col imgWidth-1 -> 0
            //   2 => FlipY: row 0 -> imgHeight-1, col 0 -> imgWidth-1
            //   3 => FlipXY: row 0 -> imgHeight-1, col imgWidth-1 -> 0
            int imgOrientation = (imgFlags >> 4) & 0x3;
            bool flipX = (imgOrientation & 0x1) != 0;
            bool flipY = (imgOrientation & 0x2) != 0;

            int startY = flipY ? 0 : imgHeight - 1;
            int stepY = flipY ? 1 : -1;
            int startX = flipX ? imgWidth - 1 : 0;
            int stepX = flipX ? -1 : 1;

            int width = imgWidth;
            int height = imgHeight;
            int bytesPerPixel = bitsPerPixel / 8;

            Bitmap theBitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            bool unlocked = false;
            BitmapData bmpBits = null;
            try
            {
                bmpBits = theBitmap.LockBits(
                    new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppArgb);

                byte* basePtr = (byte*)bmpBits.Scan0.ToPointer();
                int stride = bmpBits.Stride;

                if (imageType == 1 || imageType == 2 || imageType == 3)
                {
                    byte[] scanline = new byte[width * bytesPerPixel];
                    fixed (byte* pScan = scanline)
                    {
                        for (int row = 0; row < height; row++)
                        {
                            int y = startY + row * stepY;
                            uint* dst = (uint*)(basePtr + (long)y * stride) + startX;

                            int read = ReadExact(stream, scanline, 0, scanline.Length);
                            if (read <= 0) break;

                            switch (bitsPerPixel)
                            {
                                case 8:
                                    if (imageType == 1 && palette != null)
                                    {
                                        int palLen = palette.Length;
                                        for (int x = 0; x < width; x++)
                                        {
                                            int idx = pScan[x];
                                            uint pVal = (uint)idx < (uint)palLen ? palette[idx] : 0u;
                                            uint b = (pVal >> 16) & 0xFFu;
                                            uint g = (pVal >> 8) & 0xFFu;
                                            uint r = pVal & 0xFFu;
                                            *dst = 0xFF000000u | (r << 16) | (g << 8) | b;
                                            dst += stepX;
                                        }
                                    }
                                    else if (imageType == 3)
                                    {
                                        for (int x = 0; x < width; x++)
                                        {
                                            uint v = pScan[x];
                                            *dst = 0xFF000000u | (v << 16) | (v << 8) | v;
                                            dst += stepX;
                                        }
                                    }
                                    break;

                                case 15:
                                case 16:
                                    for (int x = 0; x < width; x++)
                                    {
                                        int off = x * 2;
                                        if (off + 1 >= read) break;
                                        int hi = pScan[off];
                                        int lo = pScan[off + 1];
                                        uint b = (uint)((hi & 0x1F) << 3);
                                        uint g = (uint)((((lo & 0x3) << 3) + ((hi & 0xE0) >> 5)) << 3);
                                        uint r = (uint)(((lo & 0x7F) >> 2) << 3);
                                        *dst = 0xFF000000u | (r << 16) | (g << 8) | b;
                                        dst += stepX;
                                    }
                                    break;

                                case 24:
                                    if (!flipX)
                                    {
                                        int pixelsAvail = read / 3;
                                        byte* s = pScan;
                                        for (int x = 0; x < pixelsAvail; x++)
                                        {
                                            dst[x] = 0xFF000000u | ((uint)s[2] << 16) | ((uint)s[1] << 8) | s[0];
                                            s += 3;
                                        }
                                    }
                                    else
                                    {
                                        int pixelsAvail = read / 3;
                                        byte* s = pScan;
                                        for (int x = 0; x < pixelsAvail; x++)
                                        {
                                            *dst = 0xFF000000u | ((uint)s[2] << 16) | ((uint)s[1] << 8) | s[0];
                                            s += 3;
                                            dst--;
                                        }
                                    }
                                    break;

                                case 32:
                                    if (!flipX)
                                    {
                                        int pixelsAvail = read / 4;
                                        uint* s = (uint*)pScan;
                                        for (int x = 0; x < pixelsAvail; x++)
                                        {
                                            dst[x] = s[x] | 0xFF000000u;
                                        }
                                    }
                                    else
                                    {
                                        int pixelsAvail = read / 4;
                                        uint* s = (uint*)pScan;
                                        for (int x = 0; x < pixelsAvail; x++)
                                        {
                                            *dst = s[x] | 0xFF000000u;
                                            dst--;
                                        }
                                    }
                                    break;
                            }
                        }
                    }
                }
                else if (imageType == 9 || imageType == 10 || imageType == 11)
                {
                    byte[] rleData;
                    int rleOffset;
                    int rleEnd;
                    if (stream is MemoryStream ms && ms.TryGetBuffer(out ArraySegment<byte> seg))
                    {
                        rleData = seg.Array;
                        rleOffset = seg.Offset + (int)ms.Position;
                        rleEnd = seg.Offset + seg.Count;
                    }
                    else
                    {
                        using (MemoryStream copy = new MemoryStream())
                        {
                            stream.CopyTo(copy);
                            rleData = copy.GetBuffer();
                            rleOffset = 0;
                            rleEnd = (int)copy.Length;
                        }
                    }

                    int row = 0;
                    int col = 0;
                    int palLen = palette != null ? palette.Length : 0;

                    fixed (byte* pData = rleData)
                    {
                        byte* src = pData + rleOffset;
                        byte* end = pData + rleEnd;

                        while (row < height && src < end)
                        {
                            int packet = *src++;
                            if (packet < 128)
                            {
                                int count = packet + 1;
                                int availBytes = (int)(end - src);
                                int avail = availBytes / bytesPerPixel;
                                if (count > avail) count = avail;
                                if (count <= 0) break;

                                int remaining = count;
                                while (remaining > 0 && row < height)
                                {
                                    int space = width - col;
                                    int take = remaining < space ? remaining : space;
                                    int y = startY + row * stepY;
                                    int x = startX + col * stepX;
                                    uint* dst = (uint*)(basePtr + (long)y * stride) + x;

                                    switch (bitsPerPixel)
                                    {
                                        case 8:
                                            if (imageType == 9 && palette != null)
                                            {
                                                for (int k = 0; k < take; k++)
                                                {
                                                    int idx = *src++;
                                                    uint pVal = (uint)idx < (uint)palLen ? palette[idx] : 0u;
                                                    *dst = 0xFF000000u | ((pVal & 0xFFu) << 16) | (((pVal >> 8) & 0xFFu) << 8) | ((pVal >> 16) & 0xFFu);
                                                    dst += stepX;
                                                }
                                            }
                                            else if (imageType == 11)
                                            {
                                                for (int k = 0; k < take; k++)
                                                {
                                                    uint v = *src++;
                                                    *dst = 0xFF000000u | (v << 16) | (v << 8) | v;
                                                    dst += stepX;
                                                }
                                            }
                                            else
                                            {
                                                src += take;
                                            }
                                            break;

                                        case 15:
                                        case 16:
                                            for (int k = 0; k < take; k++)
                                            {
                                                int hi = src[0];
                                                int lo = src[1];
                                                src += 2;
                                                uint b = (uint)((hi & 0x1F) << 3);
                                                uint g = (uint)((((lo & 0x3) << 3) + ((hi & 0xE0) >> 5)) << 3);
                                                uint r = (uint)(((lo & 0x7F) >> 2) << 3);
                                                *dst = 0xFF000000u | (r << 16) | (g << 8) | b;
                                                dst += stepX;
                                            }
                                            break;

                                        case 24:
                                            if (!flipX)
                                            {
                                                for (int k = 0; k < take; k++)
                                                {
                                                    dst[k] = 0xFF000000u | ((uint)src[2] << 16) | ((uint)src[1] << 8) | src[0];
                                                    src += 3;
                                                }
                                            }
                                            else
                                            {
                                                for (int k = 0; k < take; k++)
                                                {
                                                    *dst = 0xFF000000u | ((uint)src[2] << 16) | ((uint)src[1] << 8) | src[0];
                                                    src += 3;
                                                    dst--;
                                                }
                                            }
                                            break;

                                        case 32:
                                            if (!flipX)
                                            {
                                                uint* s32 = (uint*)src;
                                                for (int k = 0; k < take; k++) dst[k] = s32[k] | 0xFF000000u;
                                                src += take * 4;
                                            }
                                            else
                                            {
                                                uint* s32 = (uint*)src;
                                                for (int k = 0; k < take; k++) { *dst = s32[k] | 0xFF000000u; dst--; }
                                                src += take * 4;
                                            }
                                            break;
                                    }

                                    col += take;
                                    remaining -= take;
                                    if (col >= width) { col = 0; row++; }
                                }
                            }
                            else
                            {
                                if (end - src < bytesPerPixel) break;
                                int count = (packet & 0x7F) + 1;
                                uint argb = 0xFF000000u;
                                switch (bitsPerPixel)
                                {
                                    case 8:
                                        int p = *src++;
                                        if (imageType == 9 && palette != null)
                                        {
                                            uint pVal = (uint)p < (uint)palLen ? palette[p] : 0u;
                                            argb = 0xFF000000u | ((pVal & 0xFFu) << 16) | (((pVal >> 8) & 0xFFu) << 8) | ((pVal >> 16) & 0xFFu);
                                        }
                                        else if (imageType == 11)
                                        {
                                            uint v = (uint)p;
                                            argb = 0xFF000000u | (v << 16) | (v << 8) | v;
                                        }
                                        break;

                                    case 15:
                                    case 16:
                                        int hi = src[0];
                                        int lo = src[1];
                                        src += 2;
                                        argb = 0xFF000000u
                                            | ((uint)(((lo & 0x7F) >> 2) << 3) << 16)
                                            | ((uint)((((lo & 0x3) << 3) + ((hi & 0xE0) >> 5)) << 3) << 8)
                                            | (uint)((hi & 0x1F) << 3);
                                        break;

                                    case 24:
                                        argb = 0xFF000000u | ((uint)src[2] << 16) | ((uint)src[1] << 8) | src[0];
                                        src += 3;
                                        break;

                                    case 32:
                                        argb = (*(uint*)src) | 0xFF000000u;
                                        src += 4;
                                        break;
                                }

                                int remaining = count;
                                while (remaining > 0 && row < height)
                                {
                                    int space = width - col;
                                    int take = remaining < space ? remaining : space;
                                    int y = startY + row * stepY;
                                    int x = startX + col * stepX;
                                    uint* dst = (uint*)(basePtr + (long)y * stride) + x;
                                    if (!flipX)
                                    {
                                        for (int k = 0; k < take; k++) dst[k] = argb;
                                    }
                                    else
                                    {
                                        for (int k = 0; k < take; k++) { *dst = argb; dst--; }
                                    }
                                    col += take;
                                    remaining -= take;
                                    if (col >= width) { col = 0; row++; }
                                }
                            }
                        }
                    }
                }

                theBitmap.UnlockBits(bmpBits);
                unlocked = true;
                return theBitmap;
            }
            catch
            {
                if (bmpBits != null && !unlocked)
                {
                    try { theBitmap.UnlockBits(bmpBits); } catch { }
                }
                theBitmap.Dispose();
                throw;
            }
        }

        private static int ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0) break;
                total += read;
            }
            return total;
        }

        private static ushort ReadUInt16LE(byte[] buf, int offset)
            => (ushort)(buf[offset] | (buf[offset + 1] << 8));
    }
}
