using PhotoLiker.Shared;

namespace PhotoLiker.Imaging
{
    /// <summary>Resizes pictures with a triangle filter that widens when shrinking, so large photos don't alias.</summary>
    public static class Resampler
    {
        /// <summary>Resizes interleaved BGR bytes (the same kind of filter as PIL's bilinear resize).</summary>
        public static byte[] ResizeBgr(byte[] source, int width, int height, int newWidth, int newHeight)
        {
            if (width == newWidth && height == newHeight)
                return (byte[])source.Clone();

            var across = TriangleFilter.Coefficients(width, newWidth);
            var down = TriangleFilter.Coefficients(height, newHeight);

            // Horizontal pass keeps all the source rows, the vertical pass then reduces them
            var rowBytes = newWidth * 3;
            var wide = new float[height * rowBytes];
            for (var y = 0; y < height; y++)
            {
                var from = y * width * 3;
                var to = y * rowBytes;
                for (var x = 0; x < newWidth; x++)
                {
                    var (start, weights) = across[x];
                    float b = 0, g = 0, r = 0;
                    for (var k = 0; k < weights.Length; k++)
                    {
                        var p = from + (start + k) * 3;
                        var w = weights[k];
                        b += source[p] * w;
                        g += source[p + 1] * w;
                        r += source[p + 2] * w;
                    }
                    var o = to + x * 3;
                    wide[o] = b;
                    wide[o + 1] = g;
                    wide[o + 2] = r;
                }
            }

            var result = new byte[newHeight * rowBytes];
            var row = new float[rowBytes];
            for (var y = 0; y < newHeight; y++)
            {
                var (start, weights) = down[y];
                Array.Clear(row);
                for (var k = 0; k < weights.Length; k++)
                {
                    var w = weights[k];
                    var from = (start + k) * rowBytes;
                    for (var i = 0; i < rowBytes; i++)
                        row[i] += wide[from + i] * w;
                }
                for (var i = 0; i < rowBytes; i++)
                    result[y * rowBytes + i] = (byte)Math.Clamp((int)(row[i] + 0.5f), 0, 255);
            }
            return result;
        }
    }
}
