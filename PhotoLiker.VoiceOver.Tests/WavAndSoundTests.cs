using System.Text;

namespace PhotoLiker.VoiceOver.Tests;

public class WavFileTests
{
    [Fact]
    public void A_file_written_is_read_back_with_the_same_samples()
    {
        using var folder = new TempFolder();
        var samples = Enumerable.Range(0, 1000).Select(i => (float)Math.Sin(i / 20.0) * 0.8f).ToArray();

        WavFile.Write(folder.File("a.wav"), samples, 22050);
        var read = WavFile.Read(folder.File("a.wav"));

        Assert.Equal(22050, read.SampleRate);
        Assert.Equal(1000, read.Samples.Length);
        Assert.All(samples.Zip(read.Samples), pair => Assert.InRange(Math.Abs(pair.First - pair.Second), 0, 0.0001)); // 16 bits: a step of 0.00003
        Assert.Equal(1000 / 22050.0, read.Seconds, 6);
    }

    [Fact]
    public void A_stretch_of_a_file_is_read_without_the_rest_and_is_the_same_samples_as_in_the_whole()
    {
        using var folder = new TempFolder();
        var samples = Enumerable.Range(0, 16000 * 4).Select(i => (float)Math.Sin(i / 50.0) * 0.7f).ToArray(); // 4 seconds at 16 kHz
        WavFile.Write(folder.File("a.wav"), samples, 16000);
        var whole = WavFile.Read(folder.File("a.wav"));

        var part = WavFile.ReadRange(folder.File("a.wav"), 1.5, 2.25);

        Assert.Equal(16000, part.SampleRate);
        Assert.Equal(12000, part.Samples.Length); // 0.75 s
        Assert.Equal(whole.Samples[24000..36000], part.Samples);
    }

    [Theory]
    [InlineData(-1.0, 0.5, 0, 8000)]      // before the start: from the start
    [InlineData(3.5, 9.0, 56000, 64000)]  // after the end: to the end
    [InlineData(5.0, 6.0, 64000, 64000)]  // all of it outside: nothing
    [InlineData(2.0, 1.0, 32000, 32000)]  // the end before the start: nothing
    public void A_stretch_that_is_partly_or_wholly_outside_the_file_is_cut_to_it(double start, double end, int firstSample, int lastSample)
    {
        using var folder = new TempFolder();
        var samples = Enumerable.Range(0, 64000).Select(i => (float)(i % 1000) / 2000f).ToArray();
        WavFile.Write(folder.File("a.wav"), samples, 16000);
        var whole = WavFile.Read(folder.File("a.wav"));

        var part = WavFile.ReadRange(folder.File("a.wav"), start, end);

        Assert.Equal(whole.Samples[firstSample..lastSample], part.Samples);
    }

    [Fact]
    public void A_stretch_of_a_file_of_two_channels_has_them_mixed_as_the_whole_does()
    {
        using var folder = new TempFolder();
        using var data = new MemoryStream();
        using (var w = new BinaryWriter(data))
        {
            for (var i = 0; i < 1000; i++)
            {
                w.Write((short)(i * 10));
                w.Write((short)(-i * 10 + 500));
            }
        }

        File.WriteAllBytes(folder.File("stereo.wav"), Wav(1, 2, 8000, 16, data.ToArray()));
        var whole = WavFile.Read(folder.File("stereo.wav"));

        var part = WavFile.ReadRange(folder.File("stereo.wav"), 0.025, 0.05); // 200 to 400

        Assert.Equal(whole.Samples[200..400], part.Samples);
    }

    [Fact]
    public void A_stretch_of_something_that_is_not_a_wav_file_is_an_invalid_data_failure()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("no.wav"), "this is not sound at all, no chunks here");

        Assert.Throws<InvalidDataException>(() => WavFile.ReadRange(folder.File("no.wav"), 0, 1));
    }

    [Fact]
    public void A_value_outside_one_is_cut_not_wrapped()
    {
        using var folder = new TempFolder();

        WavFile.Write(folder.File("a.wav"), [2f, -2f, 0f], 16000);
        var read = WavFile.Read(folder.File("a.wav"));

        Assert.True(read.Samples[0] > 0.99f);
        Assert.True(read.Samples[1] < -0.99f);
    }

    // A WAV file made by hand: the format, the channels, the bits and the bytes of the data
    private static byte[] Wav(int format, int channels, int rate, int bits, byte[] data, bool streaming = false)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.ASCII);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + data.Length);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)format);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * bits / 8);
        w.Write((short)(channels * bits / 8));
        w.Write((short)bits);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(streaming ? -1 : data.Length);
        w.Write(data);
        return stream.ToArray();
    }

    [Fact]
    public void Two_channels_are_mixed_into_one()
    {
        var data = new byte[8];
        BitConverter.GetBytes((short)16384).CopyTo(data, 0); // left of the first frame: 0.5
        BitConverter.GetBytes((short)-16384).CopyTo(data, 2); // right: -0.5
        BitConverter.GetBytes((short)16384).CopyTo(data, 4);
        BitConverter.GetBytes((short)16384).CopyTo(data, 6);

        var read = WavFile.Read(new MemoryStream(Wav(1, 2, 8000, 16, data)));

        Assert.Equal(2, read.Samples.Length);
        Assert.Equal(0f, read.Samples[0], 3);
        Assert.Equal(0.5f, read.Samples[1], 3);
    }

    [Fact]
    public void Eight_bit_twenty_four_bit_and_float_files_are_read()
    {
        Assert.Equal([0f, 0.5f, -1f], WavFile.Read(new MemoryStream(Wav(1, 1, 8000, 8, [128, 192, 0]))).Samples);

        var data24 = new byte[] { 0, 0, 0x40, 0, 0, 0xC0 }; // 0x400000 = 0.5, 0xC00000 = -0.5
        var read24 = WavFile.Read(new MemoryStream(Wav(1, 1, 8000, 24, data24)));
        Assert.Equal([0.5f, -0.5f], read24.Samples);

        var floats = new byte[8];
        BitConverter.GetBytes(0.25f).CopyTo(floats, 0);
        BitConverter.GetBytes(-0.75f).CopyTo(floats, 4);
        Assert.Equal([0.25f, -0.75f], WavFile.Read(new MemoryStream(Wav(3, 1, 8000, 32, floats))).Samples);
    }

    [Fact]
    public void A_file_that_does_not_say_how_long_its_data_is_is_read_to_its_end()
    {
        var data = new byte[200];
        var read = WavFile.Read(new MemoryStream(Wav(1, 1, 8000, 16, data, streaming: true)));

        Assert.Equal(100, read.Samples.Length);
    }

    [Fact]
    public void Something_that_is_not_a_wav_file_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => WavFile.Read(new MemoryStream(Encoding.ASCII.GetBytes("this is not a sound file at all"))));
        Assert.Throws<InvalidDataException>(() => WavFile.Read(new MemoryStream(Wav(2, 1, 8000, 4, new byte[8])))); // ADPCM
    }

    [Fact]
    public void Resampling_changes_the_length_by_the_ratio_and_keeps_the_shape()
    {
        var samples = Enumerable.Range(0, 1000).Select(i => (float)Math.Sin(2 * Math.PI * 5 * i / 1000.0)).ToArray();

        var up = WavFile.Resample(samples, 1000, 2000);
        var same = WavFile.Resample(samples, 1000, 1000);

        Assert.Equal(2000, up.Length);
        Assert.Same(samples, same);
        Assert.Equal(samples[250], up[500], 2);
        Assert.Empty(WavFile.Resample([], 8000, 16000));
    }
}

public class SoundExtractorTests
{
    [Fact]
    public async Task The_sound_of_a_video_is_made_16_kHz_mono()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var tone = folder.File("tone.wav");
        WavFile.Write(tone, [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 440 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 3, tone)!;

        await new SoundExtractor(RealFfmpeg.Path).ExtractAsync(video, folder.File("audio.wav"), normalize: false, CancellationToken.None);

        var pcm = WavFile.Read(folder.File("audio.wav"));
        Assert.Equal(16000, pcm.SampleRate);
        Assert.InRange(pcm.Seconds, 2.9, 3.1);
        Assert.True(pcm.Samples.Max() > 0.2f);
        Assert.False(File.Exists(folder.File("audio.wav.part")));
    }

    [Fact]
    public async Task A_quiet_sound_is_made_louder_when_asked()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var quiet = folder.File("quiet.wav");
        // Noise-like but steady: a tone at 3 % of full scale (about -30 dB)
        WavFile.Write(quiet, [.. Enumerable.Range(0, 44100 * 5).Select(i => (float)(0.03 * Math.Sin(2 * Math.PI * 300 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 5, quiet)!;
        var extractor = new SoundExtractor(RealFfmpeg.Path);

        await extractor.ExtractAsync(video, folder.File("plain.wav"), normalize: false, CancellationToken.None);
        await extractor.ExtractAsync(video, folder.File("loud.wav"), normalize: true, CancellationToken.None);

        Assert.True(WavFile.Read(folder.File("loud.wav")).Samples.Max() > 3 * WavFile.Read(folder.File("plain.wav")).Samples.Max());
    }

    [Fact]
    public async Task A_video_with_no_sound_is_said_to_have_none()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 2)!;

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new SoundExtractor(RealFfmpeg.Path).ExtractAsync(video, folder.File("audio.wav"), true, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NoSound, failure.Reason);
        Assert.False(File.Exists(folder.File("audio.wav")));
    }

    [Fact]
    public async Task A_video_that_is_not_there_or_is_not_a_video_is_a_failure_of_the_sound()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        File.WriteAllText(folder.File("junk.mp4"), "not a video");
        var extractor = new SoundExtractor(RealFfmpeg.Path);

        var missing = await Assert.ThrowsAsync<VoiceOverException>(() => extractor.ExtractAsync(folder.File("nothing.mp4"), folder.File("a.wav"), true, CancellationToken.None));
        var junk = await Assert.ThrowsAsync<VoiceOverException>(() => extractor.ExtractAsync(folder.File("junk.mp4"), folder.File("a.wav"), true, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, missing.Reason);
        Assert.Equal(VoiceOverFailure.SoundFailed, junk.Reason);
    }

    [Fact]
    public async Task No_ffmpeg_is_a_failure_that_says_so()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("v.mp4"), "x");

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new SoundExtractor(folder.File("no-such-ffmpeg.exe")).ExtractAsync(folder.File("v.mp4"), folder.File("a.wav"), true, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NoFfmpeg, failure.Reason);
    }

    [Fact]
    public async Task A_stop_ends_the_run_and_leaves_nothing_behind()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 2)!;
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SoundExtractor(RealFfmpeg.Path).ExtractAsync(video, folder.File("a.wav"), true, stop.Token));

        Assert.False(File.Exists(folder.File("a.wav")));
        Assert.False(File.Exists(folder.File("a.wav.part")));
    }
}

public class WordAssemblyTests
{
    private static List<Word> Words(params (string Text, double Start, double End)[] pieces) => WhisperWordRecognizer.WordsOf(pieces);

    [Fact]
    public void A_piece_that_begins_with_a_space_begins_a_word_and_the_others_continue_it()
    {
        var words = Words((" Hello", 0.0, 0.4), (",", 0.4, 0.45), (" wor", 0.6, 0.8), ("ld", 0.8, 1.0), (".", 1.0, 1.05));

        Assert.Equal(["Hello,", "world."], words.Select(w => w.Text));
        Assert.Equal(0.0, words[0].Start);
        Assert.Equal(0.45, words[0].End, 3);
        Assert.Equal(0.6, words[1].Start);
        Assert.Equal(1.05, words[1].End, 3);
    }

    [Fact]
    public void A_piece_with_several_words_shares_its_time_by_their_length()
    {
        var words = Words((" one three", 0.0, 4.0));

        Assert.Equal(["one", "three"], words.Select(w => w.Text));
        Assert.Equal(0.0, words[0].Start);
        Assert.Equal(1.5, words[0].End, 3); // 3 of 8 letters of 4 s
        Assert.Equal(1.5, words[1].Start, 3);
        Assert.Equal(4.0, words[1].End, 3);
    }

    [Fact]
    public void Music_notes_brackets_and_credits_are_no_words()
    {
        var words = Words((" [music]", 0, 1), (" ♪", 1, 2), (" Субтитры сделал DimaTorzok", 2, 3), (" hello", 3, 4));

        Assert.Equal(["hello"], words.Select(w => w.Text));
    }

    [Fact]
    public void A_continuation_with_nothing_before_it_is_a_word_of_its_own()
    {
        var words = Words(("tail", 0, 1));

        Assert.Equal(["tail"], words.Select(w => w.Text));
    }

    [Fact]
    public void The_times_never_run_backwards()
    {
        var words = Words((" a", 0.0, 0.5), (" b", 0.5, 1.0), (" c", 1.0, 1.0));

        Assert.All(words, w => Assert.True(w.End >= w.Start));
    }
}

public class TranscriptTests
{
    [Fact]
    public void A_transcript_is_kept_in_a_file_and_read_back()
    {
        using var folder = new TempFolder();
        var transcript = new Transcript { Language = "uk", Duration = 12.3456, Words = [new Word("Привіт,", 0.12345, 0.5), new Word("світе.", 0.6, 1.05)] };

        transcript.Save(folder.File("t.json"));
        var read = Transcript.Load(folder.File("t.json"))!;

        Assert.Equal("uk", read.Language);
        Assert.Equal(12.346, read.Duration);
        Assert.Equal(["Привіт,", "світе."], read.Words.Select(w => w.Text));
        Assert.Equal(0.123, read.Words[0].Start);
        Assert.Contains("\"start\"", File.ReadAllText(folder.File("t.json")));
        Assert.Equal("Привіт, світе.", read.Text);
    }

    [Fact]
    public void A_file_that_is_missing_or_broken_is_no_transcript()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("bad.json"), "{ not json");

        Assert.Null(Transcript.Load(folder.File("nothing.json")));
        Assert.Null(Transcript.Load(folder.File("bad.json")));
    }

    [Theory]
    [InlineData(0, "0:00.000")]
    [InlineData(65.25, "1:05.250")]
    [InlineData(3725.5, "1:02:05.500")]
    [InlineData(-3, "0:00.000")]
    public void A_time_is_written_as_a_person_reads_it(double seconds, string expected) => Assert.Equal(expected, Transcript.Format(seconds));
}

public class WordTimesTests
{
    /// <summary>Tone where <paramref name="on"/> says so (seconds), a little noise elsewhere, at 16 kHz.</summary>
    private static Pcm Sound(double seconds, params (double From, double To)[] on)
    {
        var random = new Random(3);
        var samples = new float[(int)(seconds * 16000)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / 16000.0;
            samples[i] = (float)((random.NextDouble() - 0.5) * 0.002);
            if (on.Any(o => t >= o.From && t < o.To))
                samples[i] += 0.3f * (float)Math.Sin(2 * Math.PI * 220 * t);
        }

        return new Pcm(16000, samples);
    }

    private static Transcript Say(params Word[] words) => new() { Words = [.. words] };

    [Fact]
    public void Words_that_follow_each_other_over_a_pause_get_the_pause_back()
    {
        // The model's way: each word ends where the next begins, so "one" is 1.0 to 2.5 and "two" 2.5 to 4.0, although there is no sound from 1.0 to 2.5... wait, 2.5 to 3.0
        var sound = Sound(4.5, (0.5, 1.0), (3.0, 4.0));
        var transcript = Say(new Word("one", 0.4, 3.0), new Word("two", 3.0, 4.5));

        WordTimes.Tighten(transcript, sound);

        Assert.Equal(0.5, transcript.Words[0].Start, 1);
        Assert.InRange(transcript.Words[0].End, 1.0, 1.15);
        Assert.Equal(3.0, transcript.Words[1].Start, 1);
        Assert.InRange(transcript.Words[1].End, 4.0, 4.15);
    }

    [Fact]
    public void A_short_gap_inside_a_word_does_not_cut_it()
    {
        var sound = Sound(3, (0.5, 1.0), (1.05, 2.0));
        var transcript = Say(new Word("whole", 0.3, 2.5));

        WordTimes.Tighten(transcript, sound);

        Assert.Equal(0.5, transcript.Words[0].Start, 1);
        Assert.InRange(transcript.Words[0].End, 2.0, 2.15);
    }

    [Fact]
    public void A_word_in_the_quiet_and_a_recording_with_no_speech_are_left_as_they_are()
    {
        var sound = Sound(4, (0.5, 1.0));
        var transcript = Say(new Word("ghost", 2.0, 3.0));
        WordTimes.Tighten(transcript, sound);
        Assert.Equal(new Word("ghost", 2.0, 3.0), transcript.Words[0]);

        var silent = Say(new Word("a", 0.5, 1.0));
        WordTimes.Tighten(silent, new Pcm(16000, new float[16000 * 3]));
        Assert.Equal(new Word("a", 0.5, 1.0), silent.Words[0]);

        var even = Say(new Word("b", 0.5, 1.0));
        WordTimes.Tighten(even, Sound(3, (0, 3))); // loud all the way: no difference to go by
        Assert.Equal(new Word("b", 0.5, 1.0), even.Words[0]);
    }

    [Fact]
    public void A_click_is_not_speech()
    {
        var sound = Sound(3, (0.5, 0.52), (1.5, 2.5));
        var transcript = Say(new Word("click", 0.4, 1.4), new Word("word", 1.4, 2.6));

        WordTimes.Tighten(transcript, sound);

        Assert.Equal(new Word("click", 0.4, 1.4), transcript.Words[0]); // no sound in it: left alone
        Assert.Equal(1.5, transcript.Words[1].Start, 1);
    }

    [Fact]
    public void A_sound_that_is_too_short_to_hold_the_word_leaves_it_alone_and_the_edges_of_the_sound_are_safe()
    {
        var sound = Sound(2, (0.0, 2.0)) with { };
        var transcript = Say(new Word("x", -0.1, 2.5)); // outside the sound at both ends

        WordTimes.Tighten(transcript, sound);

        Assert.True(transcript.Words[0].Start >= -0.1);
        Assert.True(transcript.Words[0].End <= 2.5);
    }
}

public class WordTimesInTheQuietTests
{
    private static Pcm Sound(double seconds, params (double From, double To)[] on)
    {
        var samples = new float[(int)(seconds * 16000)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / 16000.0;
            if (on.Any(o => t >= o.From && t < o.To))
                samples[i] = 0.3f * (float)Math.Sin(2 * Math.PI * 220 * t);
        }

        return new Pcm(16000, samples);
    }

    [Fact]
    public void Words_the_model_put_in_the_quiet_before_the_sound_are_moved_to_it_and_keep_their_order()
    {
        // The model begins "Thank you for" at 7.0, 7.4 and 7.5 (one second before the speech does), "having" is right
        var sound = Sound(10, (0.5, 5.0), (8.0, 9.5));
        var transcript = new Transcript { Words = [new Word("end", 4.0, 5.2), new Word("Thank", 7.0, 7.4), new Word("you", 7.4, 7.5), new Word("for", 7.5, 7.6), new Word("having", 8.5, 9.0)] };

        WordTimes.Tighten(transcript, sound);

        var w = transcript.Words;
        Assert.InRange(w[0].End, 5.0, 5.1); // the end of the sentence is where the sound ends
        Assert.Equal(8.0, w[1].Start, 2); // the first of the words in the quiet begins with the sound
        Assert.Equal(w[1].End, w[2].Start, 2); // they follow each other
        Assert.Equal(w[2].End, w[3].Start, 2);
        Assert.Equal(8.5, w[3].End, 2); // and end where the word that was in its sound begins
        Assert.Equal(8.5, w[4].Start, 2); // which is where it was
        Assert.True(w[1].End - w[1].Start > w[2].End - w[2].Start); // "Thank" is longer than "you"
    }

    [Fact]
    public void A_word_far_from_any_sound_is_left_alone()
    {
        var sound = Sound(10, (0.5, 1.0), (9.0, 9.5));
        var transcript = new Transcript { Words = [new Word("lost", 4.0, 4.5)] };

        WordTimes.Tighten(transcript, sound);

        Assert.Equal(new Word("lost", 4.0, 4.5), transcript.Words[0]);
    }

    [Fact]
    public void A_word_in_the_quiet_is_not_taken_to_the_sound_that_belongs_to_the_word_after_it()
    {
        // "ghost" is in the quiet, and the sound that is near belongs to "real", which the model put right
        var sound = Sound(6, (3.0, 4.0));
        var transcript = new Transcript { Words = [new Word("ghost", 1.5, 2.0), new Word("real", 3.0, 4.0)] };

        WordTimes.Tighten(transcript, sound);

        Assert.Equal(new Word("ghost", 1.5, 2.0), transcript.Words[0]);
    }
}

public class LineTimesTests
{
    private static Pcm Sound(double seconds, params (double From, double To)[] on)
    {
        var samples = new float[(int)(seconds * 16000)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / 16000.0;
            if (on.Any(o => t >= o.From && t < o.To))
                samples[i] = 0.3f * (float)Math.Sin(2 * Math.PI * 220 * t);
        }

        return new Pcm(16000, samples);
    }

    [Fact]
    public void A_line_begins_where_its_sound_begins_and_ends_where_its_sound_ends()
    {
        var script = new Script { Lines = [new ScriptLine { Start = 7.0, End = 14.0, Text = "a" }, new ScriptLine { Start = 14.0, End = 20.0, Text = "b" }] };

        // Speech from 7.7 to 13.5 and from 14.9 to 19.8, with a pause inside the second (sentences)
        WordTimes.TightenLines(script, Sound(22, (7.7, 13.5), (14.9, 17.0), (17.4, 19.8)));

        Assert.Equal(7.7, script.Lines[0].Start, 2);
        Assert.InRange(script.Lines[0].End, 13.5, 13.6);
        Assert.Equal(14.9, script.Lines[1].Start, 2);
        Assert.InRange(script.Lines[1].End, 19.8, 19.9);
    }

    [Fact]
    public void A_line_with_no_sound_or_a_recording_with_no_contrast_is_left_alone()
    {
        var script = new Script { Lines = [new ScriptLine { Start = 3, End = 4 }] };

        WordTimes.TightenLines(script, Sound(10, (6, 7)));
        Assert.Equal((3.0, 4.0), (script.Lines[0].Start, script.Lines[0].End));

        WordTimes.TightenLines(script, new Pcm(16000, new float[16000 * 10]));
        Assert.Equal((3.0, 4.0), (script.Lines[0].Start, script.Lines[0].End));
    }
}
