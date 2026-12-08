# Changelog

What changed in each release of PhotoLiker: one sentence per feature or fix, newest release first.

The same sentences are used in two places. The GitHub release of a version shows its own section as its notes, and the About box lists the sections
of every version newer than yours when you press **Check for updates**, so you can see what you get before you install it.

Writing it (`installer\publish-release.ps1` and the tests check this):

- While you work, add sentences under `## Unreleased`. `installer\publish-release.ps1 -Version 2.1.0` renames that heading to `## 2.1.0 - <today>` for you, commits and pushes it, and then tags the release (by hand: rename it and commit). A release whose version has no section here is refused.
- One sentence per line, a line that starts with `- `, beginning with a verb (Added, Fixed, Changed), ending with a full stop, at most 160 characters. Plain text only: the About box shows the line as it is, so no `**bold**`, backticks or links.
- A release that changes nothing you can see (only tests or build scripts) still gets one line saying so.
- Before a release, compact `## Unreleased`: the lines of one feature are merged so that each feature has at most 2 sentences (2 lines), telling what the user can now do, not the steps of the work.

Releases before 4.0.1, and the ones since that changed only tests, are not listed; [the releases page](https://github.com/YBalan/PhotoLiker/releases) has them all.

## 4.8.29 - 2026-12-08

- Fixed the OpenAI and Gemini voices of Computer voice, whose old models are being shut down: they now use gpt-realtime-2.1-mini and gemini-3.8-flash-tts.
- Added Model boxes to Computer voice to pick or type the OpenAI or Gemini model that speaks or hears, so a retired model needs no new version.
- Fixed Stop sometimes leaving half-made sound files behind in the work folder of Computer voice.

## 4.8.27 - 2026-12-06

- Added Backspace and the Back button of a remote in a slideshow to go back through the photos and videos that were shown, also in random mode.

## 4.8.26 - 2026-12-06

- Changed the Mute button of a remote in a slideshow with videos to mute only the videos, not the computer; without videos it still mutes the computer.

## 4.8.25 - 2026-12-06

- Added Ctrl+M and the Mute button of a remote to turn the sound of slideshow videos off and on without pausing, with a "Muted" mark over a muted video.

## 4.8.24 - 2026-12-06

- Changed the slideshow so the FWD, SKIP, REW and REPLAY buttons of a remote no longer pause it or skip photos, and still skip and rewind music in other programs.

## 4.8.23 - 2026-12-06

- Changed the slideshow so the FWD, SKIP, REW and REPLAY buttons of a remote show the next or previous photo instead of pausing the show.

## 4.8.22 - 2026-12-06

- Changed Computer voice to say when a video has no sound or only a silent track (a microphone that was off), gray Hear Audio then, and added Play the video.
- Added Remove all, Open recordings folder and Play the finished video buttons to Computer voice, and a tick button in Names and terms for exact alias fixes.
- Fixed the Computer voice window jumping when a step shows its progress bar.

## 4.8.21 - 2026-12-05

- Changed recording in Computer voice: each piece is an MP3 named by its video times, with Play recordings, Hear recordings (Recorded column) and a FilmCraft box.
- Added Hear Audio (was Hear it), boxes that turn Said and Recorded off for translating, which uses Recorded when Said is empty, and a loading cover.

## 4.8.20 - 2026-12-05

- Added recording your own voice in Computer voice: set the video volume, record while you watch, listen back with a level bar; the MP3 becomes the Audio.

## 4.8.19 - 2026-12-04

- Added a picture of how the voice fits in Computer voice: a bar under each line, the video end marked, and words saying if the voice is longer or shorter.

## 4.8.18 - 2026-12-04

- Added lines you write yourself in Computer voice, with pasted text, subtitles, speakers, Fit to voice and a time strip, so a video with no sound can be voiced.
- Added Kokoro voices to Computer voice, changed its line buttons to pictures with tips, and fixed its window not opening the video on a 768-line screen.

## 4.8.17 - 2026-12-03

- Added Computer voice: hears a video (here or by OpenAI or Gemini), AI-corrects, translates and voices each line, then makes the video, subtitles or a project.
- Fixed the video player jumping when the line of words under it appears, and an .mp4 that holds only sound now says it has no picture.

## 4.7.17 - 2026-11-27

- Fixed the STL files button registering dotnet.exe instead of PhotoLikerUI.exe when started from an editor, so .stl files did not open.

## 4.7.15 - 2026-11-27

- Added 3D models: STL files are listed with the photos and shown as a model that you turn with the mouse, with its size, volume and triangles in the grid.
- Added an STL files button that puts Photo Liker in the Windows list of programs for .stl files; a file opened with it shows its folder at that file.
- Added the number of photos to each line of the group list in the corner of the photo, for example "A - Group Family (12)".
- Fixed the Update index button and the label beside it keeping the video counts of the previous folder after another folder was opened.

## 4.6.15 - 2026-11-27

- Added an Effect box to Generate Video with every slideshow effect, a random one or none, kept for each folder or group; it replaces Depth parallax.

## 4.6.14 - 2026-11-26

- Added bulleted and numbered lists to the text editor of Scan manuscripts and Make a book; the PDF, the EPUB and the Word document show them.
- Added a Show all characters button (¶) to the text editor: it draws the spaces, the tabs and the ends of lines over the text.
- Added Rescan all pages to Scan manuscripts: after you change the kind of writing or the language, every page can be read again, also those that have text.
- Added saving as a Word document (DOCX) to Scan manuscripts and Make a book, with the text, the pictures and the photos of the pages.
- Added Page as photo to Scan manuscripts: a page can go into the PDF or EPUB as its whole photo, as it is, with no text, even in a book of text.
- Added Lines on the photo to Scan manuscripts: the lines are marked on the photo before an AI service reads it, so its pages get boxes that go with the text.

## 4.6.13 - 2026-11-25

- Added recent folders: right-click Open for the ten folders opened last; the taskbar icon lists them too, and Windows lets you pin one there.
- Improved Scan manuscripts: ChatGPT, Gemini or Claude can fix and read pages, pages can come from liked photos or a group, and the text has Undo and Redo.

## 4.6.12 - 2026-11-24

- Added Scan manuscripts: handwritten and printed pages are read into text with their pictures, corrected with AI, and saved as a PDF or an EPUB.

## 4.5.12 - 2026-11-23

- Added a Draw window (Ctrl+Shift+D, the last toolbar button, or Draw in Make a book): pen, highlighter, line, text, crop, undo, Save and Save as.
- Added Scan text to the Draw window: it reads Ukrainian, Russian and English text in a picture with two small models that are downloaded once.
- Added Rotate left and Rotate right to the Draw window; a JPEG that is only turned is saved by its Exif alone, so its Exif, date taken and file dates stay.
- Changed Make a book to start on the loaded photos (Current) instead of the Liked folder, as long as some photos are loaded.

## 4.4.12 - 2026-11-23

- Added Telegram sticker: a model on this computer cuts the subject out of the photo and saves a 512 pixel WebP or PNG sticker with an outline.

## 4.3.12 - 2026-11-21

- Added Trace bitmap: the photo that is shown becomes a vector drawing, an SVG or a DXF file of a size in millimetres, with the scans and options of Inkscape.
- Added Video to GIF: a part of a video, picked by its first and last frame, becomes an animated GIF that plays in the window and can be pasted in a README.

## 4.2.12 - 2026-11-21

- Added Make a book: the current, liked or grouped photos become a PDF or EPUB book, with your text above and below each photo and thumbnails you drag into order.
- Added Save As that converts a photo to JPEG, PNG, BMP, GIF or TIFF, by the file type you pick.

## 4.1.12 - 2026-11-20

- Added slideshow borders next to Polaroid: a gilt Frame, a Film strip, a perforated Stamp, a neon Glow and a Shadow; the B key goes through them.

## 4.1.11 - 2026-11-19

- Added the EffectRun slideshow setting: how many photos a random effect stays for, from 1 to 100, or Random.

## 4.1.10 - 2026-11-19

- Added the slideshow effects Tilt, DollyZoom, PushUp, PushDown, CrossZoom, Wipe, Iris, Pixelate, Ripple, Cube, BlurDissolve, DipToBlack and DipToWhite.
- Added the slideshow looks Vignette, Grain, OldPhoto and Season.
- Added a Random value for the Look, Border and Collage settings of the slideshow, and the R key for it.
- Added the Gpu setting: the graphics chip draws the heavy slideshow effects instead of the processor.

## 4.0.10 - 2026-11-15

- Added File modified as a source in the date dialog, for copied archives whose modified date is the right one.

## 4.0.9 - 2026-11-15

- Fixed a video with no recorded date showing no date in the slideshow: it now shows the date of its file.

## 4.0.7 - 2026-11-15

- Fixed the slideshow not showing the date of a video it had not read yet: the video is read when its turn comes.

## 4.0.3 - 2026-11-14

- Added slideshow looks, colour grades that include your own .cube files, switched with the L key.
- Added the Portrait effect and the Refocus window, which blurs the background of a photo and saves a copy.
- Added a Ken Burns slideshow effect that follows the faces in the photo.
- Added the Polaroid border (B key) and Collage pages, which put several photos of one event on the screen.

## 4.0.2 - 2026-11-13

- Added the date a photo was taken in its bottom-right corner while the Properties panel is folded.
- Added a progress bar to Export and Import of the search index.
- Changed the Recorded date of a video to be shown the way the date of a photo is.

## 4.0.1 - 2026-11-12

- Added the Properties panel, which docks left, right or at the bottom, floats or folds away, and a toolbar rail down the side.
- Changed unnamed faces to show without a question mark.
