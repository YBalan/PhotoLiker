namespace PhotoLikerUI
{
    /// <summary>
    /// A small player that shows a video at a place the window asks for (the Computer voice window jumps it to the line that is picked). The real one is the <see cref="VideoPlayerPanel"/> (VLC's engine); a
    /// test gives a stand-in, because the engine is not on every computer and would start a player on the desktop.
    /// </summary>
    internal interface IVideoPreview
    {
        /// <summary>The control to put in a window.</summary>
        Control View { get; }

        /// <summary>The video that is shown; null when none.</summary>
        string? CurrentFile { get; }

        bool IsPlaying { get; }

        /// <summary>How loud the video's own sound is (0 to 100). A player that is given a volume keeps it for itself.</summary>
        int Volume { get; set; }

        /// <summary>Where the video is now (milliseconds): the place a time is taken from when a line is marked while the video plays.</summary>
        long TimeMs { get; }

        /// <summary>How long the video is (milliseconds); 0 until the player knows.</summary>
        long LengthMs { get; }

        /// <summary>The video is at this place (milliseconds); raised a few times a second while it plays or is paused.</summary>
        event Action<long>? TimeChanged;

        /// <summary>The video cannot be played. The second value is true when the player itself could not start.</summary>
        event Action<string, bool>? Failed;

        /// <summary>The words that are said around a place in the video (milliseconds), to show with its time over the slider; none when nothing is known.</summary>
        Func<long, string?>? SaidAt { get; set; }

        /// <summary>
        /// Shows the video at a place (milliseconds): a video that is shown goes there and goes on as it was (playing or paused); a video that is not shown is opened paused, on the picture at that place.
        /// </summary>
        Task ShowAtAsync(string path, long startMs);

        /// <summary>Pauses the video when it plays (nothing when it does not).</summary>
        void Pause();

        /// <summary>
        /// Plays the video from a place (milliseconds): a video that is shown (playing or paused) goes there and plays on; a video that is not shown is opened there and plays. Returns when the player has been told to;
        /// <see cref="IsPlaying"/> says when the picture is moving.
        /// </summary>
        Task PlayFromAsync(string path, long startMs);

        /// <summary>The video played to its end by itself (not stopped by anyone); raised once for each time it ends.</summary>
        event Action? Ended;

        /// <summary>
        /// While true the play button, the slider and a click on the picture do nothing: the video is run by someone else (the voice recording starts, pauses and stops it, and a video moved by hand would no longer be
        /// the one the voice is being recorded for).
        /// </summary>
        bool Locked { get; set; }

        /// <summary>Stops the video and lets go of the file.</summary>
        Task StopAsync();

        /// <summary>Marks places on the slider (the starts of the lines).</summary>
        void SetMarks(IReadOnlyList<long>? places, IReadOnlyList<long>? spoken = null);

        /// <summary>What is said in the video just now, in a line under the picture; none hides the line (empties it, when <see cref="KeepCaptionRoom"/> is set).</summary>
        void SetCaption(string? text);

        /// <summary>The line under the picture keeps its room when it is empty, so that the picture does not change its size each time a line begins or ends.</summary>
        bool KeepCaptionRoom { get; set; }
    }
}
