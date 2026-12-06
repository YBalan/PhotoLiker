namespace PhotoLikerUI
{
    /// <summary>What a media key (of a keyboard, or of a remote control such as the one of Windows Media Center) asks for, as far as a slideshow cares.</summary>
    internal enum MediaCommand
    {
        /// <summary>Not a media key: it is an ordinary key.</summary>
        None,

        /// <summary>Volume up or volume down. It belongs to the system (it changes the sound of the computer), not to the slideshow, so the show takes no notice of it.</summary>
        Volume,

        /// <summary>
        /// Mute (of a keyboard or a remote). A show that has videos takes it and mutes the sound of its videos, or turns it back on, like Ctrl+M, and the computer is not muted; a show without videos has
        /// nothing to mute and leaves the button to the system, which mutes the computer as it does without a slideshow.
        /// </summary>
        Mute,

        /// <summary>Play: goes on if the show is paused, and does nothing if it runs.</summary>
        Play,

        /// <summary>Pause: stops the show, and does nothing if it is paused.</summary>
        Pause,

        /// <summary>One button for both: stops a show that runs and goes on with one that is paused.</summary>
        PlayPause,

        /// <summary>Fast forward or skip (of a remote), next track (of a keyboard). It belongs to the player of music or video that runs in another program, not to the slideshow, which takes no notice of it and does not pause.</summary>
        Next,

        /// <summary>Rewind or replay (of a remote), previous track (of a keyboard). It belongs to the player of music or video that runs in another program, not to the slideshow, which takes no notice of it and does not pause.</summary>
        Previous,

        /// <summary>The Back button (of a remote, or the browser back key of a keyboard). The slideshow takes it: like Backspace it shows what was on the screen before, and pauses.</summary>
        Back,
    }

    /// <summary>
    /// Which media command a key, or a WM_APPCOMMAND message, stands for. A remote control reaches a program in one of two ways, and which one depends on its driver and on the key: as
    /// a key press (<c>WM_KEYDOWN</c> with the code of a media key, or the key combination that Windows Media Center gave the button: Play = Ctrl+Shift+P), or as an application command
    /// (<c>WM_APPCOMMAND</c>). Both are understood here. The codes are those of <c>winuser.h</c>; the modifier bits are those of <c>System.Windows.Forms.Keys</c>. The file has no
    /// WinForms in it so that it can be tested.
    /// </summary>
    internal static class MediaKeys
    {
        private const int KeyCodeMask = 0xFFFF;
        private const int ModifierMask = unchecked((int)0xFFFF0000);
        private const int Shift = 0x10000;
        private const int Control = 0x20000;

        private const int VkBrowserBack = 0xA6;
        private const int VkVolumeMute = 0xAD;
        private const int VkVolumeDown = 0xAE;
        private const int VkVolumeUp = 0xAF;
        private const int VkMediaNextTrack = 0xB0;
        private const int VkMediaPrevTrack = 0xB1;
        private const int VkMediaPlayPause = 0xB3;
        private const int VkPlay = 0xFA;
        private const int VkP = 0x50;
        private const int VkF = 0x46;
        private const int VkB = 0x42;

        private const int AppCommandBrowserBackward = 1;
        private const int AppCommandVolumeMute = 8;
        private const int AppCommandVolumeDown = 9;
        private const int AppCommandVolumeUp = 10;
        private const int AppCommandMediaNextTrack = 11;
        private const int AppCommandMediaPreviousTrack = 12;
        private const int AppCommandMediaPlayPause = 14;
        private const int AppCommandMediaPlay = 46;
        private const int AppCommandMediaPause = 47;
        private const int AppCommandMediaFastForward = 49;
        private const int AppCommandMediaRewind = 50;

        /// <summary>The Windows message that carries an application command.</summary>
        public const int WmAppCommand = 0x0319;

        /// <param name="keyData">The key as <c>System.Windows.Forms.Keys</c> gives it: the key code, with the bits of Shift, Control and Alt on top.</param>
        public static MediaCommand FromKey(int keyData)
        {
            var code = keyData & KeyCodeMask;
            var modifiers = keyData & ModifierMask;

            switch (code)
            {
                case VkBrowserBack when modifiers == 0:
                    return MediaCommand.Back;
                case VkVolumeMute:
                    return MediaCommand.Mute;   // with Shift or Ctrl as well: the sound is the system's whatever is held with it
                case VkVolumeDown:
                case VkVolumeUp:
                    return MediaCommand.Volume; // likewise
                case VkMediaPlayPause when modifiers == 0:
                    return MediaCommand.PlayPause;
                case VkPlay when modifiers == 0:
                    return MediaCommand.Play;
                case VkP when modifiers == (Control | Shift): // the Play button of Windows Media Center remotes, which they send as this key combination
                    return MediaCommand.Play;
                case VkMediaNextTrack when modifiers == 0:
                case VkF when modifiers == Control:           // Skip of Windows Media Center remotes
                case VkF when modifiers == (Control | Shift): // FWD (fast forward) of them
                    return MediaCommand.Next;
                case VkMediaPrevTrack when modifiers == 0:
                case VkB when modifiers == Control:           // Replay of Windows Media Center remotes
                case VkB when modifiers == (Control | Shift): // REW (rewind) of them
                    return MediaCommand.Previous;
                default:
                    return MediaCommand.None;
            }
        }

        public static MediaCommand FromAppCommand(int appCommand) => appCommand switch
        {
            AppCommandBrowserBackward => MediaCommand.Back,
            AppCommandVolumeMute => MediaCommand.Mute,
            AppCommandVolumeDown or AppCommandVolumeUp => MediaCommand.Volume,
            AppCommandMediaPlay => MediaCommand.Play,
            AppCommandMediaPause => MediaCommand.Pause,
            AppCommandMediaPlayPause => MediaCommand.PlayPause,
            AppCommandMediaNextTrack or AppCommandMediaFastForward => MediaCommand.Next,
            AppCommandMediaPreviousTrack or AppCommandMediaRewind => MediaCommand.Previous,
            _ => MediaCommand.None,
        };

        /// <summary>The application command in the LParam of a WM_APPCOMMAND message (GET_APPCOMMAND_LPARAM: the high word, without the four bits that say which device it came from).</summary>
        public static int AppCommandOf(long lParam) => (int)((lParam >> 16) & 0x0FFF);
    }
}
