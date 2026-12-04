using System.Runtime.CompilerServices;

namespace PhotoLikerUI
{
    /// <summary>The texts of the Computer voice dialog and its toolbar button. A name ending in Format is a format string; a name that begins with Hint is the tip of the control it is named after.</summary>
    internal static class VoiceOverStrings
    {
        private static string T([CallerMemberName] string key = "") => Loc.Get(nameof(VoiceOverStrings), key);

        // The button and the window
        public static string ButtonText => T();
        public static string ButtonTooltip => T();
        public static string DialogTitle => T();
        public static string StatusOpening => T();
        public static string StatusError => T();
        public static string StatusDoneFormat => T();

        // The video and the folder
        public static string LabelVideo => T();
        public static string Browse => T();
        public static string HintBrowse => T();
        public static string PickTitle => T();
        public static string FilterVideos => T();
        public static string FilterAllFiles => T();
        public static string NoVideo => T();
        public static string InfoFormat => T();
        public static string InfoUnknown => T();
        public static string LabelFolder => T();
        public static string HintFolder => T();
        public static string HintBrowseFolder => T();
        public static string PickFolderTitle => T();
        public static string OpenFolder => T();
        public static string LabelAudio => T();
        public static string HintAudio => T();
        public static string AudioOfTheVideo => T();
        public static string AudioClear => T();
        public static string HintAudioClear => T();
        public static string PickAudioTitle => T();
        public static string FilterSounds => T();
        public static string StatusAudioPickedFormat => T();
        public static string StatusAudioCleared => T();
        public static string HintOpenFolder => T();

        // 1. Hear the video
        public static string GroupHear => T();
        public static string LabelLanguage => T();
        public static string LanguageAuto => T();
        public static string HintLanguage => T();
        public static string LabelSpeakers => T();
        public static string HintSpeakers => T();
        public static string LabelHearWith => T();
        public static string HearLocal => T();
        public static string HearOpenAi => T();
        public static string HearGemini => T();
        public static string HintHearWith => T();
        public static string CheckNormalize => T();
        public static string HintNormalize => T();
        public static string Listen => T();
        public static string HintListen => T();

        // Names and terms
        public static string GroupNames => T();
        public static string HintNames => T();
        public static string ColumnNameTerm => T();
        public static string ColumnAliases => T();
        public static string HintRemoveName => T();
        public static string AddPeople => T();
        public static string HintAddPeople => T();
        public static string StatusPeopleAddedFormat => T();
        public static string StatusNoPeople => T();

        // The script
        public static string GroupScript => T();
        public static string ColumnSpeaker => T();
        public static string ColumnText => T();
        public static string ColumnSpoken => T();
        public static string ScriptEmpty => T();
        public static string HintScript => T();
        public static string ColumnStart => T();
        public static string ColumnEnd => T();
        public static string HintTimes => T();
        public static string ScriptEmptyNoSound => T();
        public static string AddLine => T();
        public static string HintAddLine => T();
        public static string SplitLine => T();
        public static string HintSplitLine => T();
        public static string MergeLines => T();
        public static string HintMergeLines => T();
        public static string DeleteLine => T();
        public static string HintDeleteLine => T();
        public static string ImportSubtitles => T();
        public static string HintImportSubtitles => T();
        public static string UndoLines => T();
        public static string HintUndoLines => T();
        public static string PickSubtitlesTitle => T();
        public static string FilterSubtitlesImport => T();
        public static string StatusImportedFormat => T();
        public static string StatusImportNone => T();
        public static string ConfirmImportFormat => T();
        public static string ConfirmHearAgainFormat => T();
        public static string StatusNoSoundWrite => T();
        public static string StatusNotATimeFormat => T();
        public static string StatusEndBeforeStart => T();
        public static string HintOverlap => T();

        // The speakers and the corrections
        public static string GroupSpeakers => T();
        public static string SpeakerLabelFormat => T();
        public static string HintSpeakerName => T();
        public static string VoiceAuto => T();
        public static string HintSpeakerVoice => T();
        public static string HintSpeakerSample => T();
        public static string NoVoices => T();
        public static string NoSpeakersYet => T();
        public static string GroupCorrections => T();
        public static string CorrectionFormat => T();
        public static string ReasonAlias => T();
        public static string ReasonSpelling => T();
        public static string ReasonSimilar => T();
        public static string ApplyCorrections => T();
        public static string HintApplyCorrections => T();
        public static string NoCorrections => T();
        public static string StatusCorrectionsMadeFormat => T();

        // 2. Voice
        public static string GroupVoice => T();
        public static string LabelVoiceLanguage => T();
        public static string SameLanguage => T();
        public static string HintVoiceLanguage => T();
        public static string LabelEngine => T();
        public static string EnginePiper => T();
        public static string EngineWindows => T();
        public static string EngineOpenAi => T();
        public static string EngineGemini => T();
        public static string HintEngine => T();
        public static string AiServices => T();
        public static string HintAiServices => T();
        public static string LabelSpeed => T();
        public static string HintSpeed => T();
        public static string CheckJoinLines => T();
        public static string HintJoinLines => T();
        public static string Translate => T();
        public static string HintTranslate => T();
        public static string TranslateAll => T();
        public static string HintTranslateAll => T();
        public static string HintOpenReplicas => T();
        public static string Voice => T();
        public static string HintVoice => T();
        public static string DownloadVoicesTitle => T();
        public static string DownloadVoicesFormat => T();
        public static string StatusDownloadingFormat => T();

        // 3. The video
        public static string GroupVideo => T();
        public static string LabelOriginal => T();
        public static string OriginalKeep => T();
        public static string OriginalLower => T();
        public static string OriginalMute => T();
        public static string LabelOriginalDb => T();
        public static string HintOriginal => T();
        public static string LabelLoudness => T();
        public static string HintLoudness => T();
        public static string LabelVideoCodec => T();
        public static string HintVideoCodec => T();
        public static string LabelAudioFormat => T();
        public static string HintAudioFormat => T();
        public static string CheckBurn => T();
        public static string HintBurn => T();
        public static string CheckOriginalTrack => T();
        public static string HintOriginalTrack => T();
        public static string ExportSubtitles => T();
        public static string HintExportSubtitles => T();
        public static string ExportSubtitlesTitle => T();
        public static string FilterSubtitles => T();
        public static string StatusNoSubtitles => T();
        public static string StatusSubtitlesExportedFormat => T();
        public static string FilmCraftFoundFormat => T();
        public static string FilmCraftFound => T();
        public static string FilmCraftLink => T();
        public static string HintFilmCraftLink => T();
        public static string FilmCraftMissing => T();
        public static string FilmCraftFind => T();
        public static string HintFilmCraftFind => T();
        public static string PickFilmCraftTitle => T();
        public static string FilterPrograms => T();
        public static string MakeVideo => T();
        public static string HintMakeVideo => T();
        public static string OpenProject => T();
        public static string HintOpenProject => T();
        public static string SaveAudio => T();
        public static string HintSaveAudio => T();
        public static string SaveAudioTitle => T();
        public static string StatusNoVideoYet => T();
        public static string StatusSavingAudio => T();
        public static string StatusAudioSavedFormat => T();
        public static string StatusNoProject => T();
        public static string StatusNoFilmCraftAppFormat => T();
        public static string StatusProjectOpeningFormat => T();
        public static string SaveProject => T();
        public static string HintSaveProject => T();

        // The work
        public static string DoAll => T();
        public static string HintDoAll => T();
        public static string Stop => T();
        public static string Close => T();
        public static string StatusPickVideo => T();
        public static string StatusReading => T();
        public static string StatusVideoFailedFormat => T();
        public static string StatusModelDeclined => T();
        public static string StatusSound => T();
        public static string StatusHearingFormat => T();
        public static string StatusHearingCloudFormat => T();
        public static string StatusSpeakersFormat => T();
        public static string StatusScript => T();
        public static string StatusHeardFormat => T();
        public static string StatusNoScript => T();
        public static string StatusNoService => T();
        public static string StatusSameLanguage => T();
        public static string StatusTranslatingFormat => T();
        public static string StatusTranslatedFormat => T();
        public static string StatusTranslatedDeclinedFormat => T();
        public static string StatusTranslatePickLine => T();
        public static string StatusTranslateNoText => T();
        public static string StatusTranslatedLineFormat => T();
        public static string StatusTranslateLineDeclinedFormat => T();
        public static string StatusSpokenBackFormat => T();
        public static string StatusSpokenNoneFormat => T();
        public static string StatusNoVoicesFormat => T();
        public static string StatusNoKeyFormat => T();
        public static string StatusVoicingFormat => T();
        public static string StatusServiceBusyFormat => T();
        public static string StatusSamplingFormat => T();
        public static string StatusSamplePlayingFormat => T();
        public static string StatusTrack => T();
        public static string StatusVoicedFormat => T();
        public static string StatusVoicedOtherNameFormat => T();
        public static string StatusNoVoiceTrack => T();
        public static string StatusFilmCraftMissing => T();
        public static string StatusMakingVideoFormat => T();
        public static string StatusRecodingFormat => T();
        public static string StatusSavingProject => T();
        public static string StatusProjectSavedFormat => T();
        public static string StatusConverting => T();
        public static string StatusStopped => T();

        // Why a step failed
        public static string FailNoFfmpeg => T();
        public static string FailNoSound => T();
        public static string FailSoundFormat => T();
        public static string FailModelFormat => T();
        public static string FailAnalysisFormat => T();
        public static string FailTranslationFormat => T();
        public static string FailVoiceFormat => T();
        public static string FailFilmCraftMissingFormat => T();
        public static string FailFilmCraftFormat => T();
        public static string FailOtherFormat => T();

        // Hearing a line
        public static string HintPlayLine => T();
        public static string StatusPlayingVoiceFormat => T();
        public static string StatusPlayingOriginalFormat => T();
        public static string StatusPlayNoSound => T();

        // The AI that corrects the lines
        public static string LabelAi => T();
        public static string HintAi => T();
        public static string AiLocal => T();
        public static string AiLine => T();
        public static string HintAiLine => T();
        public static string AiAll => T();
        public static string HintAiAll => T();
        public static string LabelAiNotes => T();
        public static string HintAiNotes => T();
        public static string PlaceholderAiNotes => T();
        public static string StatusFixPickLine => T();
        public static string StatusFixNoText => T();
        public static string StatusFixAskingFormat => T();
        public static string StatusFixPreparing => T();
        public static string StatusFixDeclined => T();
        public static string StatusFixingFormat => T();
        public static string StatusFixNothing => T();
        public static string StatusFixedFormat => T();
        public static string StatusFixedTranslated => T();
        public static string StatusFixFailedFormat => T();
        public static string StatusFixDeclinedPartsFormat => T();
        public static string StatusUndone => T();

        // The preview of the video
        public static string GroupPreview => T();
        public static string PreviewHint => T();
        public static string PreviewNoPlayer => T();
    }
}
