using System;
using System.Buffers.Binary;

namespace AuroraAssetEditorLinux.Classes;

internal static class XenosTextureCodec
{
    private const int HeaderSize = 52;

    private const uint DataFormat8888 = 6;
    private const uint DataFormatDxt1 = 18;
    private const uint DataFormatDxt3 = 19;
    private const uint DataFormatDxt5 = 20;

    private const uint EndianNone = 0;
    private const uint Endian8In16 = 1;
    private const uint Endian8In32 = 2;
    private const uint Endian16In32 = 3;

    public static bool Decode(byte[] header, byte[] video, out byte[] argb, out int width, out int height)
    {
        argb = Array.Empty<byte>();
        width = 0;
        height = 0;
        if (header.Length != HeaderSize || video.Length == 0)
            return false;

        var dimensions = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(36, 4));
        width = (int)(dimensions & 0x1fff) + 1;
        height = (int)((dimensions >> 13) & 0x1fff) + 1;
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            return false;

        var fetch1 = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(32, 4));
        var format = fetch1 & 0x3f;
        var endian = (fetch1 >> 6) & 0x3;

        // Uncompressed A8R8G8B8 textures are stored row-major with a 64-pixel
        // pitch and 32-line height alignment (or tightly packed).
        if (format == DataFormat8888 && TryDecodeArgb(video, width, height, out argb))
            return true;

        // Compressed textures are stored as linear 4x4 blocks, each row padded
        // to a 32-block stride, with 16-bit words byte-swapped on disk.
        if (format is DataFormatDxt1 or DataFormatDxt3 or DataFormatDxt5)
        {
            var bytesPerBlock = format == DataFormatDxt1 ? 8 : 16;
            if (TryDecodeCompressed(video, width, height, format, bytesPerBlock, endian, out argb))
                return true;
        }

        // Headers written by older builds may have omitted the format bits;
        // fall back to size-based detection.
        if (TryDecodeArgb(video, width, height, out argb))
            return true;

        foreach (var candidate in stackalloc[] { (DataFormatDxt5, 16), (DataFormatDxt3, 16), (DataFormatDxt1, 8) })
        {
            if (TryDecodeCompressed(video, width, height, candidate.Item1, candidate.Item2, Endian8In16, out argb))
                return true;
        }

        return false;
    }

    private static bool TryDecodeArgb(byte[] video, int width, int height, out byte[] argb)
    {
        var pitch = AlignUp(width, 64);
        var storageHeight = AlignUp(height, 32);
        var paddedSize = checked(pitch * storageHeight * 4);
        if (video.Length == paddedSize)
        {
            argb = new byte[checked(width * height * 4)];
            var rowBytes = checked(width * 4);
            for (var y = 0; y < height; y++)
                Buffer.BlockCopy(video, y * pitch * 4, argb, y * rowBytes, rowBytes);

            return true;
        }

        if (video.Length == checked(width * height * 4))
        {
            argb = (byte[])video.Clone();
            return true;
        }

        argb = Array.Empty<byte>();
        return false;
    }

    private static bool TryDecodeCompressed(byte[] video, int width, int height, uint format,
        int bytesPerBlock, uint endian, out byte[] argb)
    {
        argb = Array.Empty<byte>();
        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;

        var blockPitch = AlignUp(blocksWide, 32);
        var blockHeight = AlignUp(blocksHigh, 32);
        var required = (long)blockPitch * blockHeight * bytesPerBlock;
        if (video.Length < required)
        {
            // Tolerate compact or custom strides produced by other tools.
            blockHeight = blocksHigh;
            var stride = video.Length / (blockHeight * bytesPerBlock);
            if (stride < blocksWide)
                return false;
            blockPitch = stride;
            required = (long)blockPitch * blockHeight * bytesPerBlock;
            if (video.Length < required)
                return false;
        }

        argb = new byte[checked(width * height * 4)];
        Span<byte> block = stackalloc byte[16];
        Span<byte> pixels = stackalloc byte[64];
        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                var offset = ((long)by * blockPitch + bx) * bytesPerBlock;
                if (offset + bytesPerBlock > video.Length)
                    continue;

                block.Clear();
                video.AsSpan((int)offset, bytesPerBlock).CopyTo(block);
                Unswap(block[..bytesPerBlock], endian);

                switch (format)
                {
                    case DataFormatDxt1:
                        DecodeColorBlock(block[..8], pixels, forceFourColor: false);
                        break;
                    case DataFormatDxt3:
                        DecodeColorBlock(block[8..16], pixels, forceFourColor: true);
                        DecodeDxt3Alpha(block[..8], pixels);
                        break;
                    default:
                        DecodeColorBlock(block[8..16], pixels, forceFourColor: true);
                        DecodeDxt5Alpha(block[..8], pixels);
                        break;
                }

                var row = by * 4;
                for (var j = 0; j < 16; j++)
                {
                    var x = bx * 4 + (j & 3);
                    var y = row + (j >> 2);
                    if (x >= width || y >= height)
                        continue;

                    var target = (y * width + x) * 4;
                    argb[target] = pixels[j * 4];
                    argb[target + 1] = pixels[j * 4 + 1];
                    argb[target + 2] = pixels[j * 4 + 2];
                    argb[target + 3] = pixels[j * 4 + 3];
                }
            }
        }

        return true;
    }

    private static void DecodeColorBlock(ReadOnlySpan<byte> block, Span<byte> pixels, bool forceFourColor)
    {
        var c0 = BinaryPrimitives.ReadUInt16LittleEndian(block);
        var c1 = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
        var bits = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);

        Expand565(c0, out var r0, out var g0, out var b0);
        Expand565(c1, out var r1, out var g1, out var b1);

        Span<byte> colors = stackalloc byte[16];
        colors[0] = r0; colors[1] = g0; colors[2] = b0;
        colors[4] = r1; colors[5] = g1; colors[6] = b1;

        var fourColor = forceFourColor || c0 > c1;
        if (fourColor)
        {
            colors[8] = (byte)((2 * r0 + r1) / 3);
            colors[9] = (byte)((2 * g0 + g1) / 3);
            colors[10] = (byte)((2 * b0 + b1) / 3);
            colors[12] = (byte)((r0 + 2 * r1) / 3);
            colors[13] = (byte)((g0 + 2 * g1) / 3);
            colors[14] = (byte)((b0 + 2 * b1) / 3);
        }
        else
        {
            colors[8] = (byte)((r0 + r1) / 2);
            colors[9] = (byte)((g0 + g1) / 2);
            colors[10] = (byte)((b0 + b1) / 2);
            colors[12] = 0;
            colors[13] = 0;
            colors[14] = 0;
        }

        for (var j = 0; j < 16; j++)
        {
            var index = (int)((bits >> (2 * j)) & 0x3);
            var color = index * 4;
            pixels[j * 4] = (byte)(!fourColor && index == 3 ? 0 : 255);
            pixels[j * 4 + 1] = colors[color];
            pixels[j * 4 + 2] = colors[color + 1];
            pixels[j * 4 + 3] = colors[color + 2];
        }
    }

    private static void DecodeDxt3Alpha(ReadOnlySpan<byte> block, Span<byte> pixels)
    {
        for (var j = 0; j < 16; j++)
        {
            var packed = block[j >> 1];
            var value = (j & 1) == 0 ? packed & 0x0f : packed >> 4;
            pixels[j * 4] = (byte)(value * 17);
        }
    }

    private static void DecodeDxt5Alpha(ReadOnlySpan<byte> block, Span<byte> pixels)
    {
        int a0 = block[0], a1 = block[1];
        Span<byte> table = stackalloc byte[8];
        table[0] = (byte)a0;
        table[1] = (byte)a1;
        if (a0 > a1)
        {
            table[2] = (byte)((6 * a0 + a1) / 7);
            table[3] = (byte)((5 * a0 + 2 * a1) / 7);
            table[4] = (byte)((4 * a0 + 3 * a1) / 7);
            table[5] = (byte)((3 * a0 + 4 * a1) / 7);
            table[6] = (byte)((2 * a0 + 5 * a1) / 7);
            table[7] = (byte)((a0 + 6 * a1) / 7);
        }
        else
        {
            table[2] = (byte)((4 * a0 + a1) / 5);
            table[3] = (byte)((3 * a0 + 2 * a1) / 5);
            table[4] = (byte)((2 * a0 + 3 * a1) / 5);
            table[5] = (byte)((a0 + 4 * a1) / 5);
            table[6] = 0;
            table[7] = 255;
        }

        ulong bits = 0;
        for (var i = 0; i < 6; i++)
            bits |= (ulong)block[2 + i] << (8 * i);

        for (var j = 0; j < 16; j++)
            pixels[j * 4] = table[(int)((bits >> (3 * j)) & 0x7)];
    }

    public static bool Encode(byte[] argb, int width, int height, bool useCompression,
        out byte[] header, out byte[] video)
    {
        header = Array.Empty<byte>();
        video = Array.Empty<byte>();
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192 ||
            argb.Length != checked(width * height * 4))
            return false;

        header = new byte[HeaderSize];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), 3);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20, 4), 0xffff0000);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(24, 4), 0xffff0000);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(36, 4),
            (uint)(width - 1) | ((uint)(height - 1) << 13));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(48, 4), 0x0a00);

        if (useCompression)
        {
            var blocksWide = (width + 3) / 4;
            var blocksHigh = (height + 3) / 4;
            var blockPitch = AlignUp(blocksWide, 32);
            var blockHeight = AlignUp(blocksHigh, 32);
            video = new byte[checked(blockPitch * blockHeight * 16)];

            Span<byte> block = stackalloc byte[16];
            for (var by = 0; by < blocksHigh; by++)
            {
                for (var bx = 0; bx < blocksWide; bx++)
                {
                    EncodeDxt5Block(argb, width, height, bx * 4, by * 4, block);
                    Unswap(block, Endian8In16);
                    block.CopyTo(video.AsSpan((by * blockPitch + bx) * 16, 16));
                }
            }

            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(28, 4),
                2u | ((uint)(blockPitch / 8) << 22));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(32, 4),
                DataFormatDxt5 | (Endian8In16 << 6));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(40, 4), 0x0d10);
            return true;
        }

        var pitch = AlignUp(width, 64);
        var storageHeight = AlignUp(height, 32);
        var padded = new byte[checked(pitch * storageHeight * 4)];
        var rowBytes = checked(width * 4);
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(argb, y * rowBytes, padded, y * pitch * 4, rowBytes);

        video = padded;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(28, 4),
            2u | ((uint)(pitch / 32) << 22));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(32, 4),
            DataFormat8888 | (Endian8In32 << 6));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(40, 4), 0x0c14);
        return true;
    }

    private static void EncodeDxt5Block(byte[] argb, int width, int height, int x0, int y0, Span<byte> block)
    {
        Span<byte> alphas = stackalloc byte[16];
        Span<byte> reds = stackalloc byte[16];
        Span<byte> greens = stackalloc byte[16];
        Span<byte> blues = stackalloc byte[16];

        for (var j = 0; j < 16; j++)
        {
            var x = Math.Min(x0 + (j & 3), width - 1);
            var y = Math.Min(y0 + (j >> 2), height - 1);
            var source = (y * width + x) * 4;
            alphas[j] = argb[source];
            reds[j] = argb[source + 1];
            greens[j] = argb[source + 2];
            blues[j] = argb[source + 3];
        }

        // Alpha endpoints are the exact minimum and maximum so fully opaque or
        // fully transparent blocks stay lossless.
        int minAlpha = 255, maxAlpha = 0;
        for (var j = 0; j < 16; j++)
        {
            minAlpha = Math.Min(minAlpha, alphas[j]);
            maxAlpha = Math.Max(maxAlpha, alphas[j]);
        }

        block[0] = (byte)maxAlpha;
        block[1] = (byte)minAlpha;
        Span<byte> alphaTable = stackalloc byte[8];
        var alphaCount = BuildAlphaTable(maxAlpha, minAlpha, alphaTable);
        ulong alphaBits = 0;
        for (var j = 0; j < 16; j++)
        {
            var best = 0;
            var bestDelta = int.MaxValue;
            for (var i = 0; i < alphaCount; i++)
            {
                var delta = Math.Abs(alphas[j] - alphaTable[i]);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = i;
                }
            }

            alphaBits |= (ulong)best << (3 * j);
        }

        for (var i = 0; i < 6; i++)
            block[2 + i] = (byte)(alphaBits >> (8 * i));

        // Colour endpoints use the farthest-apart pair of texels. This gives a
        // better fit than a bounding box for blocks with two dominant colours.
        int first = 0, second = 0, farthest = -1;
        for (var a = 0; a < 16; a++)
        {
            for (var b = a + 1; b < 16; b++)
            {
                var dr = reds[a] - reds[b];
                var dg = greens[a] - greens[b];
                var db = blues[a] - blues[b];
                var distance = dr * dr + dg * dg + db * db;
                if (distance > farthest)
                {
                    farthest = distance;
                    first = a;
                    second = b;
                }
            }
        }

        var c0 = Quantize565(reds[first], greens[first], blues[first]);
        var c1 = Quantize565(reds[second], greens[second], blues[second]);
        if (c0 < c1)
            (c0, c1) = (c1, c0);

        BinaryPrimitives.WriteUInt16LittleEndian(block[8..], c0);
        BinaryPrimitives.WriteUInt16LittleEndian(block[10..], c1);

        // Build the palette from the expanded endpoints so the index search
        // scores exactly the colours the decoder will reproduce.
        Expand565(c0, out var r0, out var g0, out var b0);
        Expand565(c1, out var r1, out var g1, out var b1);

        Span<byte> colors = stackalloc byte[12];
        colors[0] = (byte)r0; colors[1] = (byte)g0; colors[2] = (byte)b0;
        colors[3] = (byte)r1; colors[4] = (byte)g1; colors[5] = (byte)b1;
        colors[6] = (byte)((2 * r0 + r1) / 3);
        colors[7] = (byte)((2 * g0 + g1) / 3);
        colors[8] = (byte)((2 * b0 + b1) / 3);
        colors[9] = (byte)((r0 + 2 * r1) / 3);
        colors[10] = (byte)((g0 + 2 * g1) / 3);
        colors[11] = (byte)((b0 + 2 * b1) / 3);

        uint colorBits = 0;
        for (var j = 0; j < 16; j++)
        {
            var best = 0;
            var bestDistance = int.MaxValue;
            for (var i = 0; i < 4; i++)
            {
                var dr = reds[j] - colors[i * 3];
                var dg = greens[j] - colors[i * 3 + 1];
                var db = blues[j] - colors[i * 3 + 2];
                var distance = dr * dr + dg * dg + db * db;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            colorBits |= (uint)best << (2 * j);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(block[12..], colorBits);
    }

    private static int BuildAlphaTable(int a0, int a1, Span<byte> table)
    {
        table[0] = (byte)a0;
        table[1] = (byte)a1;
        if (a0 > a1)
        {
            table[2] = (byte)((6 * a0 + a1) / 7);
            table[3] = (byte)((5 * a0 + 2 * a1) / 7);
            table[4] = (byte)((4 * a0 + 3 * a1) / 7);
            table[5] = (byte)((3 * a0 + 4 * a1) / 7);
            table[6] = (byte)((2 * a0 + 5 * a1) / 7);
            table[7] = (byte)((a0 + 6 * a1) / 7);
            return 8;
        }

        table[2] = (byte)((4 * a0 + a1) / 5);
        table[3] = (byte)((3 * a0 + 2 * a1) / 5);
        table[4] = (byte)((2 * a0 + 3 * a1) / 5);
        table[5] = (byte)((a0 + 4 * a1) / 5);
        table[6] = 0;
        table[7] = 255;
        return 8;
    }

    private static void Expand565(ushort color, out byte r, out byte g, out byte b)
    {
        var r5 = (color >> 11) & 0x1f;
        var g6 = (color >> 5) & 0x3f;
        var b5 = color & 0x1f;
        r = (byte)((r5 << 3) | (r5 >> 2));
        g = (byte)((g6 << 2) | (g6 >> 4));
        b = (byte)((b5 << 3) | (b5 >> 2));
    }

    private static ushort Quantize565(int r, int g, int b)
    {
        var r5 = (r * 31 + 127) / 255;
        var g6 = (g * 63 + 127) / 255;
        var b5 = (b * 31 + 127) / 255;
        return (ushort)((r5 << 11) | (g6 << 5) | b5);
    }

    private static void Unswap(Span<byte> block, uint endian)
    {
        switch (endian)
        {
            case Endian8In16:
                for (var i = 0; i + 1 < block.Length; i += 2)
                    (block[i], block[i + 1]) = (block[i + 1], block[i]);
                break;
            case Endian8In32:
                for (var i = 0; i + 3 < block.Length; i += 4)
                    (block[i], block[i + 3]) = (block[i + 3], block[i]);
                break;
            case Endian16In32:
                for (var i = 0; i + 3 < block.Length; i += 4)
                {
                    (block[i], block[i + 2]) = (block[i + 2], block[i]);
                    (block[i + 1], block[i + 3]) = (block[i + 3], block[i + 1]);
                }
                break;
        }
    }

    private static int AlignUp(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}
