using Microsoft.ML.OnnxRuntime;

namespace PhotoLiker.Onnx
{
    /// <summary>The way the models of the program are opened.</summary>
    public static class OnnxSessions
    {
        /// <summary>
        /// Opens a model for running on the processor, with every graph optimization, only errors logged, and the threads that wait for work put to sleep instead of spinning (the program has
        /// other things to do with the processor, and several models are often at work at once).
        /// <para>
        /// No memory arena, unless <paramref name="keepMemoryArena"/> says so: with the arena (the default of ONNX Runtime) a session keeps for good what its busiest moment used, and nothing gives
        /// it back, so a model that is kept open (the colours, the depth, the subject of a photo) sat on gigabytes (measured: 2.1 GB after the first run of a small colouring model and 4.6 GB
        /// after the second) and a window that asked for a scan gave the memory to nobody until the program ended. Without it the runs take their memory from Windows and give it back as they
        /// end, a little slower (2.4 s a run instead of 1.8 s). The memory pattern is off with it: it needs the arena.
        /// </para>
        /// </summary>
        /// <param name="threads">How many threads a run may use; 0 lets ONNX Runtime choose.</param>
        /// <param name="keepMemoryArena">
        /// Keep the arena, as ONNX Runtime does by itself. The models of the search have always run this way; the others had it turned off after their memory was measured. Whether the search
        /// would also do without it, and at what cost in speed, has not been measured.
        /// </param>
        public static InferenceSession Open(string modelPath, int threads, bool keepMemoryArena = false)
        {
            using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            if (threads > 0)
                options.IntraOpNumThreads = threads;
            options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");

            if (!keepMemoryArena)
            {
                options.EnableCpuMemArena = false;
                options.EnableMemoryPattern = false;
            }

            return new InferenceSession(modelPath, options);
        }
    }
}
