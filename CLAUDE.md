# PhotoLiker: instructions for Claude Code

These are rules of this repository. They are read at the start of every session. The checklist below is **mandatory**: it is not a suggestion, and nothing in it may be skipped because a change "looks small".

## All tests are ready for GitHub CI/CD, always (MANDATORY)

Every test must be ready to pass in GitHub CI/CD at all times, not only when a release is prepared. A test that passes only on this PC is not finished. Whenever you add or change a test, or code that tests cover:

1. Write it for the CI machine: what that machine has, and what a test must not assume, is listed in step 2 of the release checklist below. Do not rely on a real video engine, a sound device, a wait of a set length or a time window of a few hundred milliseconds: give the code a seam, so that the test holds a fake worker on a gate or sets the window itself.
2. Before saying the work is done, build the touched test projects in Release with `--no-incremental` (zero warnings) and run them. Show that a new test can fail, and say what was not run and why.

## Before preparing a release (MANDATORY)

Do all of this, in this order, **before** `installer\publish-release.ps1` is run or a `v*` tag is pushed, and **before** telling the user that a release is ready. A release run on GitHub takes 12 to 25 minutes and is public: a version number is never used twice, so a red release run costs a tag and a version.

You never run `publish-release.ps1` (without `-DryRun`), tag, or push by yourself: that is the user's decision, asked for in their own words.

### 1. Retake the screenshots of every window whose look changed since the last release tag

The pictures are in `docs\images` and are used by `README.md` and by both manuals (`docs\manual.en.html`, `docs\manual.ua.html`). A picture that shows an old toolbar, a missing button or an old label is a bug of the documentation.

1. Find what changed: `git diff --stat <last v* tag>..HEAD -- PhotoLikerUI` and the lines of `## Unreleased` in `CHANGELOG.md`. Every window that appears there needs its pictures retaken.
2. Pictures made by the tour (01-47: the main window, the tool dialogs, search, video, people, layout, effects): build `tools\SmokeTour` in **Release** into the scratchpad (`dotnet build tools/SmokeTour -c Release -o <scratch>/smoketour`; Debug puts "[DEBUG]" in every title, and the user's running app locks `bin`) and run `SmokeTour.exe <mode> --demo-folder D:\PhotoLikerDemo\Holiday --screenshots <scratch folder>`. Modes: none (full), `--only-dialogs`, `--only-search`, `--only-video`, `--only-people`, `--only-layout`, `--only-effects`. **One mode per command** (a mode started right after another comes out with a grey, inactive title bar). The tour drives the real mouse and keyboard for 15 to 70 seconds: tell the user first, and do not run anything else that opens windows at the same time.
3. Pictures 56-66 of the Computer voice window are made by `PhotoLikerUI.Tests\VoiceOverDocShots.cs` (dark theme, made-up content, real video player). It does nothing unless `PHOTOLIKER_DOC_SHOTS` names a folder: `PHOTOLIKER_DOC_SHOTS=<folder> dotnet test <scratch>/uitests/PhotoLikerUI.Tests.dll --filter "FullyQualifiedName~VoiceOverDocShots.TheTalk"` and the same for `ByHand`, `TheVoiceAndTheTime`, `TheSmallWindows` (one test per command; `TheTalk` makes 56, 57, 58, 66; `ByHand` 59, 61, 63; `TheVoiceAndTheTime` 65; `TheSmallWindows` 60, 62, 64). It takes the whole screen for about two minutes per test.
4. **Look at every picture** (a file size far from the old one is a hint: a stray window or a grey title bar). Check the title bar by pixel (700,10): blue 0,120,212 is active, 243,243,243 is grey. Reject pictures with overlays, tooltips, the user's own paths or names, or a debug title.
5. Copy only the pictures that a page names into `docs\images`, then check that every `<img width height>` of both manuals matches the real size of its PNG, that no picture is missing or orphaned, and that the alt text and the text around the picture still describe what it shows (new buttons, new labels). The README and the CHANGELOG are CRLF, the manuals are LF in the working tree: do not break the line endings.

### 2. Make the tests pass the way GitHub CI runs them

`.github\workflows\build.yml` (job `test`, on every push and pull request) and `.github\workflows\release.yml` (on a `v*` tag) run **every** test project, one after the other, on `windows-latest`, in the **Release** configuration, on a clean checkout. What that machine is, and so what a test must not assume:

- **A screen of 1024 x 768.** A window never opens bigger than the screen. Layout, splitter and scroll-bar tests must make the window the size they need (`Roomy(...)` in `VoiceOverDialogTests`), not assume this PC's 1920 x 1080. A test that `return`s on a small screen does not run on CI: make the window instead.
- **UTC time zone** (this PC is UTC+3): derive every date from the same API the code uses, never write a date that is only right in one zone.
- **No AI models, no user settings, no files outside the checkout** (no `D:\` drive, no folder of the user, nothing in `%APPDATA%` that a test did not make). Windows tests use the stand-ins (`StandInRecognizer`, `StandInPreview`, ...). ffmpeg is the one in the repo (`PhotoLikerUI\ffmpeg`).
- **The VLC engine, but no sound device.** Tests of the real player do run there, and the player cannot tell whether it is muted: do not assert on its sound without first checking that it can tell. A test that only needs a video to be on the screen gives the screen an engine that never arrives (`SlideshowScreen.VideoEngine`).
- **A slow, busy machine.** No assertion on a flag that is true for a few hundred milliseconds: hold a fake worker on a gate (`TaskCompletionSource`) so the state lasts as long as the test needs. A file that exists may still be open: wait for the "saved" signal, not for the file.
- Real windows flash on its desktop, so a test must answer its own prompts (a modal box would wait for ever) and close what it opens.
- No real paths in tests, samples or docs: bare file names, never the user's drives or family folders.

What to run (all of it; say in the report to the user what was run and what could not be):

1. Every test project of `.github\workflows\build.yml`, in Release: `dotnet test <project> --configuration Release`. When the user's running app locks `bin`, build into the scratchpad instead (`dotnet build <test project> -c Release -o <scratch>/<name>`; the Windows tests need an empty `PhotoLiker.sln` in the scratchpad root and a junction `<scratch>\PhotoLikerUI\ffmpeg` to the repo's `PhotoLikerUI\ffmpeg`, because the tests look for both above the output folder) and run `dotnet test <scratch>/<name>/<dll>`. The Core tests (`PhotoLiker.Tests`: changelog, localization, manuals) fail with `-o` because the `Languages` folder is not beside the output: run those in place.
2. The Windows tests (`PhotoLikerUI.Tests`) **twice**: as they are, and on the simulated CI screen: `PHOTOLIKER_UI_TESTS_CI_SCREEN=1 dotnet test <scratch>/uitests/PhotoLikerUI.Tests.dll --filter "FullyQualifiedName~VoiceOver|FullyQualifiedName~LineToolIcon"` (`VoiceOverDialogTests.Create` then makes every window from a 1024 x 728 working area, as the runner does; `PHOTOLIKER_UI_TESTS_CI_SCREEN_HEIGHT` changes the height). The Computer voice suite takes 11 to 25 minutes: run it in the background, and run nothing else that opens windows meanwhile. The release workflow leaves `VoiceOverDialogTests` out (25 minutes), but `build.yml` runs them on every push, so they must pass.
3. Fix what fails, and fix **the test or the code, not the symptom**: no `Skip`, no widening of a timeout to hide a race, no silent `return`. Run the fixed tests again, and a test that was changed for CI again on the CI screen. A new test is shown to be able to fail (break the code on purpose, see it fail, restore it).
4. Zero compiler warnings in every test project: `dotnet build <test project> -c Release --no-incremental` (an incremental build hides the warnings of code that was not recompiled; `dotnet test` has no `--no-incremental`, so build first and then `dotnet test --no-build`).

### 3. Compact the `## Unreleased` section of `CHANGELOG.md`

Sentences are added while working, one per change, so a feature that was built over several sessions leaves a pile of lines (and a fix of something that was added in the same release is a line too). The sentences become the notes of the release and what the About box lists, so before the release they are compacted:

1. Group the lines by **feature** (one thing the user sees: a window, a tool, a setting, a kind of file) and merge each group, so that **every feature has at most 2 sentences**. The format allows one sentence per line (`- `, a verb first, at most 160 characters, plain text, no second sentence in a line: `PhotoLiker.Tests` fails on it), so a feature is at most 2 lines.
2. Say what the user can now do or what is different for them, not the steps of the work. A fix of something that was added in the same release is not a line of its own: it is part of the feature. A fix of a problem that earlier releases had stays a line of its own.
3. Nothing is lost that the user would want to know: if a merged line gets over 160 characters, drop the least important detail, not the feature.
4. Run the Changelog tests (`dotnet test PhotoLiker.Tests --filter "FullyQualifiedName~ChangelogFileTests"`) and show the user the compacted section before the release.

### 4. The rest

- `CHANGELOG.md`: every user-visible change has a sentence under `## Unreleased` (a verb first, at most 160 characters, plain text; compacted as in step 3). `PhotoLiker.Tests` checks the format.
- `README.md` and both manuals describe every new or changed feature, in English and in Ukrainian; `languages\photo-liker-en.txt` and `photo-liker-ua.txt` have every key (the tests check that).
- `git status` is clean after the user commits; the release is built from the commit, not from the files. Run `installer\publish-release.ps1 -Version x.y.z -DryRun` first and show the user its output.
