namespace PhotoLiker.Shared
{
    /// <summary>
    /// The triangle filter that resizes pictures: it widens when the picture is made smaller, so a large photo does not alias (the same kind of filter as the bilinear resize of PIL); made
    /// larger it is a plain bilinear blend. The libraries that resize pictures (bytes, floats) each walk the pixels their own way; the weights they use are these.
    /// </summary>
    public static class TriangleFilter
    {
        /// <summary>For every output position: the first input position it reads and the weights of the ones from there on (they add up to 1).</summary>
        public static (int Start, float[] Weights)[] Coefficients(int inputSize, int outputSize)
        {
            var scale = inputSize / (double)outputSize;
            var filterScale = Math.Max(scale, 1.0);
            var result = new (int, float[])[outputSize];

            for (var i = 0; i < outputSize; i++)
            {
                var center = (i + 0.5) * scale;
                var start = Math.Clamp((int)(center - filterScale + 0.5), 0, inputSize - 1);
                var end = Math.Clamp((int)(center + filterScale + 0.5), start + 1, inputSize);

                var weights = new float[end - start];
                double sum = 0;
                for (var k = 0; k < weights.Length; k++)
                {
                    var distance = (start + k + 0.5 - center) / filterScale;
                    var weight = Math.Max(0, 1 - Math.Abs(distance));
                    weights[k] = (float)weight;
                    sum += weight;
                }

                if (sum <= 0)
                {
                    weights[0] = 1;
                }
                else
                {
                    for (var k = 0; k < weights.Length; k++)
                        weights[k] = (float)(weights[k] / sum);
                }
                result[i] = (start, weights);
            }
            return result;
        }
    }
}
