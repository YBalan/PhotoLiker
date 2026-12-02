namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The features a speaker model is given: the log energies of 80 mel bands of every 25 ms of the sound, one row every 10 ms, made the way Kaldi's <c>fbank</c> makes them (what WeSpeaker was trained with):
    /// the sound is taken as whole numbers of a 16 bit file, each piece has its mean taken off and a pre-emphasis of 0.97, a Hamming window, a 512 point FFT and a triangle filter bank from 20 Hz to
    /// 8 kHz; the mean of each band over the whole sound is taken off at the end.
    /// </summary>
    internal sealed class Fbank
    {
        public const int SampleRate = 16000;
        public const int FrameLength = 400;
        public const int FrameShift = 160;
        public const int Bands = 80;
        private const int FftSize = 512;
        private const double LowFrequency = 20;
        private const double HighFrequency = SampleRate / 2.0;
        private const double Preemphasis = 0.97;
        private const double FloorEnergy = 1.1920929e-07; // the smallest step of a float, what Kaldi floors the energies at

        private readonly double[] _window = new double[FrameLength];
        private readonly (int First, float[] Weights)[] _banks = new (int, float[])[Bands];
        private readonly double[] _cos = new double[FftSize / 2];
        private readonly double[] _sin = new double[FftSize / 2];
        private readonly int[] _reverse = new int[FftSize];

        public Fbank()
        {
            for (var n = 0; n < FrameLength; n++)
                _window[n] = 0.54 - 0.46 * Math.Cos(2 * Math.PI * n / (FrameLength - 1));

            for (var i = 0; i < FftSize / 2; i++)
            {
                _cos[i] = Math.Cos(2 * Math.PI * i / FftSize);
                _sin[i] = -Math.Sin(2 * Math.PI * i / FftSize);
            }

            var bits = (int)Math.Log2(FftSize);
            for (var i = 0; i < FftSize; i++)
            {
                var reversed = 0;
                for (var b = 0; b < bits; b++)
                    reversed |= ((i >> b) & 1) << (bits - 1 - b);
                _reverse[i] = reversed;
            }

            // The triangles are even on the mel scale; a bin counts for the band when its mel is between the band's two feet
            var lowMel = Mel(LowFrequency);
            var delta = (Mel(HighFrequency) - lowMel) / (Bands + 1);
            var bins = FftSize / 2;
            var binWidth = (double)SampleRate / FftSize;
            for (var band = 0; band < Bands; band++)
            {
                var left = lowMel + band * delta;
                var center = lowMel + (band + 1) * delta;
                var right = lowMel + (band + 2) * delta;
                var first = -1;
                var weights = new List<float>();
                for (var bin = 0; bin < bins; bin++)
                {
                    var mel = Mel(binWidth * bin);
                    if (mel <= left || mel >= right)
                    {
                        if (first >= 0)
                            break;
                        continue;
                    }

                    if (first < 0)
                        first = bin;
                    weights.Add((float)(mel <= center ? (mel - left) / (center - left) : (right - mel) / (right - center)));
                }

                _banks[band] = (Math.Max(first, 0), [.. weights]);
            }
        }

        private static double Mel(double hertz) => 1127.0 * Math.Log(1.0 + hertz / 700.0);

        /// <summary>How many rows <see cref="Compute"/> makes of this many samples (none for a sound shorter than one piece).</summary>
        public static int Rows(int samples) => samples < FrameLength ? 0 : 1 + (samples - FrameLength) / FrameShift;

        /// <summary>The features of a sound (numbers between -1 and 1 at 16 kHz): rows of 80 values. Empty for a sound shorter than 25 ms.</summary>
        public float[][] Compute(ReadOnlySpan<float> samples)
        {
            var rows = Rows(samples.Length);
            var result = new float[rows][];
            var frame = new double[FrameLength];
            var re = new double[FftSize];
            var im = new double[FftSize];
            for (var row = 0; row < rows; row++)
            {
                var from = row * FrameShift;
                double mean = 0;
                for (var i = 0; i < FrameLength; i++)
                {
                    frame[i] = samples[from + i] * 32768.0;
                    mean += frame[i];
                }

                mean /= FrameLength;
                for (var i = 0; i < FrameLength; i++)
                    frame[i] -= mean;

                for (var i = FrameLength - 1; i > 0; i--)
                    frame[i] -= Preemphasis * frame[i - 1];
                frame[0] -= Preemphasis * frame[0];

                Array.Clear(re);
                Array.Clear(im);
                for (var i = 0; i < FrameLength; i++)
                    re[_reverse[i]] = frame[i] * _window[i];

                Transform(re, im);

                var energies = new float[Bands];
                for (var band = 0; band < Bands; band++)
                {
                    var (first, weights) = _banks[band];
                    double sum = 0;
                    for (var k = 0; k < weights.Length; k++)
                    {
                        var bin = first + k;
                        sum += weights[k] * (re[bin] * re[bin] + im[bin] * im[bin]);
                    }

                    energies[band] = (float)Math.Log(Math.Max(sum, FloorEnergy));
                }

                result[row] = energies;
            }

            // The mean of every band over the whole sound comes off: what one microphone or one room adds to all of it is not the voice
            if (rows > 0)
            {
                for (var band = 0; band < Bands; band++)
                {
                    double mean = 0;
                    for (var row = 0; row < rows; row++)
                        mean += result[row][band];
                    mean /= rows;
                    for (var row = 0; row < rows; row++)
                        result[row][band] -= (float)mean;
                }
            }

            return result;
        }

        // The FFT in place, the input already in the order of the bit reversal (done by the caller)
        private void Transform(double[] re, double[] im)
        {
            for (var size = 2; size <= FftSize; size <<= 1)
            {
                var half = size / 2;
                var step = FftSize / size;
                for (var start = 0; start < FftSize; start += size)
                {
                    for (var k = 0; k < half; k++)
                    {
                        var c = _cos[k * step];
                        var s = _sin[k * step];
                        var a = start + k;
                        var b = a + half;
                        var tr = re[b] * c - im[b] * s;
                        var ti = re[b] * s + im[b] * c;
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                    }
                }
            }
        }
    }
}
