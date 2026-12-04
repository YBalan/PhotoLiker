# Changelog

What changed in each release of PhotoLiker: one sentence per feature or fix, newest release first.

The same sentences are used in two places. The GitHub release of a version shows its own section as its notes, and the About box lists the sections
of every version newer than yours when you press **Check for updates**, so you can see what you get before you install it.

Writing it (`installer\publish-release.ps1` and the tests check this):

- While you work, add sentences under `## Unreleased`. `installer\publish-release.ps1 -Version 2.1.0` renames that heading to `## 2.1.0 - <today>` for you, commits and pushes it, and then tags the release (by hand: rename it and commit). A release whose version has no section here is refused.
- One sentence per line, a line that starts with `- `, beginning with a verb (Added, Fixed, Changed), ending with a full stop, at most 160 characters. Plain text only: the About box shows the line as it is, so no `**bold**`, backticks or links.
- A release that changes nothing you can see (only tests or build scripts) still gets one line saying so.

Releases before 4.0.1, and the ones since that changed only tests, are not listed; [the releases page](https://github.com/YBalan/PhotoLiker/releases) has them all.

## Unreleased

- Added lines you write yourself in Computer voice (add, split, join, delete, set times, import .srt or .vtt), so a video with no sound can be voiced.
- Changed Hear it to ask before it makes a script anew over the one you have.
- Added Paste text to Computer voice: it cuts a text into sentences, paragraphs or lines and spreads them over a time you give.
- Added picking many lines together in Computer voice, to delete, join, give to a speaker, or move, stretch and spread in time.
- Added a Speaker list to every line in Computer voice, and Add speaker, so a script you write can have more than one voice.
- Added Fit to voice, and orange or red ends of lines whose voice is too long for their time, in Computer voice.
- Added Add here, Start here and End here in Computer voice, to take a time from where the video player is.
- Added From the video in Computer voice, to take the lines from subtitles inside a video file, and names or dashes in subtitles as speakers.
- Added a strip of the lines in the time of the video in Computer voice: click, drag, stretch and zoom them.
- Fixed the × of a speaker in Computer voice: it is off while the speaker still says lines and on again when the lines are given to another.
- Fixed the list of how to share the time in the Paste text and Times windows of Computer voice, which cut its words short.
- Changed the Computer voice chapter of the manuals into sections with a short way, a table of the line buttons and new pictures in the dark theme.
- Added Kokoro to the Voice from box in Computer voice: English, French, Spanish and Italian voices that run on this computer (about 260 MB, downloaded once).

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
