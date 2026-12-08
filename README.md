# PhotoLiker

PhotoLiker is a Windows desktop tool for finding your photos again and sorting out the good ones. When the folder is a NAS
full of old photos you can no longer scroll through, let PhotoLiker index it once in the background and then **search it like
the web**: type "birthday cake" or "children on a stage", name a person once and find every photo they are in, or combine them
("Mom playing guitar 2005"). It all runs on your own computer, no photo is ever uploaded. See [Photo search](#photo-search).

And for going through photos quickly: open a folder, flip through it with the arrow keys, press <kbd>Space</kbd> to like a
photo or a letter/number key to sort it into a group. Likes are plain copies of the files, so nothing is hidden in a database.

## Contents

- [Install](#install)
  - [Updating](#updating)
- [Photo search](#photo-search)
- [Happy path walkthrough](#happy-path-walkthrough)
  - [Keyboard and mouse](#keyboard-and-mouse)
  - [Toolbar](#toolbar)
    - [Generate Video](#generate-video)
    - [Make a book](#make-a-book)
    - [Trace bitmap](#trace-bitmap)
    - [Video to GIF](#video-to-gif)
    - [Telegram sticker](#telegram-sticker)
    - [Draw](#draw)
    - [Scan manuscripts](#scan-manuscripts)
    - [Computer voice](#computer-voice)
  - [About box](#about-box)
- [Settings](#settings)
  - [Folder picker](#folder-picker)
  - [Changes that reload the folder](#changes-that-reload-the-folder)
  - [Order of the photos](#order-of-the-photos)
- [Groups](#groups)
- [Deleting photos](#deleting-photos)
- [Rotating photos](#rotating-photos)
- [Slideshow](#slideshow)
  - [Depth parallax](#depth-parallax)
- [Videos](#videos)
- [3D models (STL)](#3d-models-stl)
- [Big folders open at once](#big-folders-open-at-once)
- [EXIF and GPS](#exif-and-gps)
- [Aligning file dates](#aligning-file-dates)
- [Removing empty folders](#removing-empty-folders)
- [Finding duplicates](#finding-duplicates)
- [Colorizing black and white photos](#colorizing-black-and-white-photos)
- [Refocusing photos](#refocusing-photos)
- [Progress on the taskbar](#progress-on-the-taskbar)
- [Dark and light theme](#dark-and-light-theme)
- [Language](#language)
- [Settings file](#settings-file)
- [User manual](#user-manual)
- [Project layout](#project-layout)
- [Development](#development)
  - [Releasing](#releasing)
  - [The changelog](#the-changelog)
  - [Smoke tour](#smoke-tour)
- [License](#license)

![PhotoLiker with a folder of photos open, dark theme](docs/images/01-home.png)

- **AI photo search** of a big old library, by what is in the photos ("snow", "autumn leaves") and by who is in them:
  a background indexer with a progress bar, face detection and naming, "more like this". See [Photo search](#photo-search).
- **Fast browsing** with a thumbnail strip, preloading of the neighbouring photos, and a folder scan that also works
  on network shares. The photos are listed oldest first (or newest first, or as the disk gives them) by the date their
  files were created. A big folder opens at once on every visit after the first, from a list saved on this computer
  (see [Big folders open at once](#big-folders-open-at-once)).
- **Likes and groups**: copy the current photo to a `Liked` folder, or into `1 - Group` ... `Z - Group` folders under it.
- **Delete** moves the photo to a `Deleted` folder inside the photo folder; nothing is erased, and the scan leaves that
  folder out.
- **Rotate** turns the shown photo a quarter clockwise (or counterclockwise, with the button before it; <kbd>Ctrl</kbd>+<kbd>+</kbd> and <kbd>Ctrl</kbd>+<kbd>-</kbd>) from the buttons in the right corner of the status bar and saves
  it in its file, without losing anything (see [Rotating photos](#rotating-photos)).
- **Slideshow** on the whole screen, or on every monitor with a different photo on each (<kbd>Alt</kbd>+<kbd>Enter</kbd>): random or one by one,
  with a time for each photo, an effect between the photos (fade, slide, push, wipe, iris, cube, ripple and a dozen more, Ken Burns, tilt, depth parallax, dolly zoom or a random one) and the year or the date and time the photo was taken in the
  bottom right corner. <kbd>Right</kbd> / <kbd>Left</kbd> go to the photos next to the shown one, also in
  the random mode, and holding a key scrolls at the speed of the key repeat (see [Slideshow](#slideshow)).
- **Depth parallax**, an effect of the slideshow and of the Effect box of Generate Video (which offers every effect of the slideshow, or a random one, for the photos of a video), makes every photo look like a little scene in depth: an AI model works out how near each
  part of it is, and while the photo is shown the camera goes sideways, so the near parts move against the far ones. See [Depth parallax](#depth-parallax).
- **Colorize** gives colours to black and white photos with an AI model that runs on this computer: a bar floats over a black and white photo that is shown, the colours are seen in the
  viewer and change as its sliders are moved, and **Save a copy** writes them next to the photo, with its date taken (or many photos at once, from a window): the photos are never changed.
  See [Colorizing black and white photos](#colorizing-black-and-white-photos).
- **Refocus** takes a photo again in portrait mode after it was taken, with the depth model of the parallax: a bar floats over the photo that is shown, a click puts the focus where you want it, the
  sliders change the blur, the sharp zone and the haze, and **Save a copy** writes the result next to the photo, which is never changed. See [Refocusing photos](#refocusing-photos).
- **Videos** next to the photos, when **SupportVideo** is on: a poster picture with a play mark in the viewer and the strip, and an
  embedded player (any format: AVI of a camera, MP4 and MOV of a phone ...) with a slider, a box to type a time to jump to, and keys to step 5 or 30 seconds.
  They are liked, grouped, copied and deleted like photos. See [Videos](#videos).
- **3D models** next to the photos, when **SupportModels** is on: an STL file (what a CAD program writes and a slicer reads) is listed with the photos, shown as a model that is turned with the
  mouse, zoomed with the wheel and looked at from the front, the top and the other sides, with its size, volume and number of triangles in the grid. Photo Liker can be put in Windows' list of
  programs for `.stl` files, so that a double click on one opens its folder at it. See [3D models (STL)](#3d-models-stl).
- **Settings grid** next to the photo, with a folder picker for the liked folder. Changing which photos are listed,
  or in what order, reloads the folder at once.
- **EXIF and GPS** of the shown photo, GPS decoded to coordinates and a link to the map.
- **Dark and light theme**, remembered per folder.
- **Portable settings**: each photo folder keeps its own settings file, so the folder opens the same from any machine.

## Install

PhotoLiker needs Windows 10/11 (x64) and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

- **Installer** (the way to go): take `PhotoLiker-Setup-<version>.exe` from the
  [latest release](https://github.com/YBalan/PhotoLiker/releases/latest). It installs per user, needs no administrator rights and
  checks for the runtime. Once it is installed, the program [updates itself](#updating) from the same page when you ask it to.
- **Zip**: `PhotoLiker-<version>-win-x64.zip` of the same release: unpack it anywhere and run `PhotoLikerUI.exe`.
- **Windows SmartScreen**: the program is not code-signed (yet), so the first time you run the setup Windows may say *Windows
  protected your PC*. Choose *More info*, then *Run anyway*.
- **A build of a branch**: every push and pull request to `master` builds both `PhotoLikerUI` (the zip) and `PhotoLiker-Setup`
  (the installer) as artifacts of a GitHub Actions run. To get them for another branch, open *Actions > Build and Package
  PhotoLikerUI > Run workflow* and pick the branch. The artifacts are on the page of the run (and expire). Or build the installer
  yourself with `installer\build-installer.ps1` (see [Development](#development)). These builds are not releases: they know no
  version number, and the update button does not offer them a setup.
- **From source**: `dotnet run --project PhotoLikerUI -c Release -- "C:\Photos\Holiday"`. The folder argument is optional;
  without it the last folder you used is opened.

The **Register Context Menu** button of the toolbar adds *Open in Photo Liker* to the right-click menu of folders (current
user only, no administrator rights). The same button removes it again.

The folders you opened last are also in the *Recent folders* list of the taskbar button: right-click the PhotoLiker icon on the taskbar (it is there when the icon
is pinned and the program is not running too) and click a folder to start PhotoLiker on it in a new window. Windows lets you pin a folder there to keep it on the list;
*Remove from this list* takes it off the list of the program as well.

The installer and the zip also carry the [user manual](#user-manual), in English and Ukrainian: it opens from the **About** box.

`ffmpeg.exe` (Generate Video) is not part of PhotoLiker: it is GPL v3 software by the [FFmpeg](https://ffmpeg.org/) project (the
[gyan.dev](https://www.gyan.dev/ffmpeg/builds/) build), run as a separate program. Its licence and the place to get its source are in
`ffmpeg\COPYING.GPLv3.txt` and `ffmpeg\FFMPEG-NOTICE.txt` beside the program, in the installer and in the zip.
The player of videos is the engine of [VLC](https://www.videolan.org/) (libvlc, LGPL 2.1 or later). The installer and the zip of a release do not carry it, which keeps the installer at 32 MB
instead of 55 MB: it is [downloaded once](#videos) when videos are turned on. A build from the source has it in `libvlc\win-x64`. Its licence and the place to get its source are in
`libvlc\COPYING.LGPLv2.1.txt` and `libvlc\VLC-NOTICE.txt` beside the program.

### Updating

Open the [About box](#about-box) (the question mark of the toolbar, or <kbd>F1</kbd>) and press **Check for updates**. PhotoLiker asks
GitHub for the latest release of the project, and says if it is newer than the version you have. Only that button asks: nothing is checked
in the background, nothing runs at startup.

- If there is a newer version, **Install x.y.z and restart** does all of it from the box, with no further question: it downloads the
  setup (a progress bar and the megabytes so far), checks it against the size and the SHA-256 that GitHub gives for the file (a download that
  does not match is thrown away), closes PhotoLiker (after it saved what it keeps), runs the setup silently over the installed copy (nothing to
  click: only the setup's small progress window shows) and starts PhotoLiker again. Your settings, likes and search indexes stay: they are in
  `%LocalAppData%\PhotoLiker` and in your photo folders, which the setup does not touch.
- **What's new** appears under the answer: one sentence for each feature or fix of every version after yours (a version you skipped is in it too), read from the
  `CHANGELOG.md` that the release carries (see [Releasing](#releasing)). The sentences are in English. A release that carries no changelog (the first ones), or whose
  changelog does not come within 8 seconds, is offered without the list.
- **Release page** opens the page of that release (what changed, the files).
- A copy that the setup did not put there (unpacked from the zip, or a build run from the source) cannot be replaced by a setup: the setup
  installs PhotoLiker for your user as a second copy, and starts that one. So this is the one case in which **Install** asks first, and says so;
  this copy stays where it is, and shares its settings, likes and indexes with the installed one. A build from the source, which has no version number
  to compare, is offered the latest release the same way.
- If an index is being built, closing for the update asks the same question as closing the window does; answer No and nothing is installed (the
  box says so; press Install again to retry).

## Photo search

Searching is what PhotoLiker is mostly for. For a library of thousands of old photos on a NAS, PhotoLiker can look at every photo once (**Index photos**, in the strip
above the viewer) and then answer questions about them. Nothing is uploaded: the analysis runs on this computer.

![The search strip above the viewer, dark theme: the index menu, Index photos, the search box, More like this, the faces icon, the people icon, the Photos and Videos buttons and the precision slider](docs/images/17-search-bar.png)

1. **Index photos** analyzes the folder and its subfolders in the background, with a progress bar and an estimate of the
   time left. You can keep browsing, stop it (the button turns into **Stop indexing**) and continue later: only new or
   changed photos are done again. The search box works as soon as the first photos are in the index.
   The first time, the AI models are downloaded (about 900 MB for the standard search model, you are asked first).
2. **Search** by describing what you look for: `children on a stage`, `snow`, `a dog`, `autumn leaves`. Type it into the
   search box and press <kbd>Enter</kbd> or click the magnifier icon. The results replace
   the folder in the viewer, and the keyboard focus moves to the photo, so the keys work at once: browse, like and group
   them like any photos (<kbd>Alt</kbd>+a group key groups all of them, see [Groups](#groups)). If nothing is found the focus stays in the
   search box, to change the words. <kbd>Esc</kbd> or **Close results** goes
   back. **More like this** finds photos that look like the one shown. Descriptions work in English; the **Model** box (see 6) can be
   set to a model that understands other languages.
   There is no limit to the number of photos a search shows (a text search shows the photos that match well, however many that is).
   Each photo is shown once: a photo that is in the library several times (a card copied into two folders, its copy in a group
   folder) is one result. Copies are photos of the same size, saved at the same second and showing the same picture, the way the
   name of a copy in a group folder is made (see [Groups](#groups)); of them the one that is not itself a saved copy stays, then
   the first by path. A copy whose file time was changed on the way is not recognised here, **Find duplicates** deals with those.
   The results are in the order of **SortOrder**: `OldestFirst` and `NewestFirst` by the date the photos were taken (the EXIF
   date, see below; the folder itself goes by the date the file was created because that costs nothing there), `ByName` by the
   name of the file, `Random` shuffled, `None` as the search ranks them, best match first.
3. **Dates**: put a date into the search box to look at when the photos were taken, alone or together with the rest of the
   search: `September 1` (that day in every year), `September 2009`, `1 Sep 2009`, `2009-09-01`, `2009`, `2009-2011`,
   `beach September 2009`, `Mom 2005`, `Mom playing guitar 2005`. A date alone lists the photos oldest first (or as **SortOrder** says), like every search without a limit. Month names are English;
   a short name (`sep`, `dec`) needs a day or a year with it, and a text in double quotes is searched as words only.
   The window title says how the date was understood.
4. **Faces**: switch the face icon (the smiling face in scanner brackets, last button of the strip) on to see the faces
   found in the shown photo. Click a face to say who it is (**New person...**
   or one you named before), to find all photos of that person, or to delete a wrong face (dolls, posters). Typing the name
   of a person into the search box finds their photos, best match first. A name can be combined with words, a date or other
   names, anywhere in the text: `Yurii playing guitar` finds the photos of Yurii that fit the words (ranked like any description,
   so the precision slider and the model apply to the words), `Mom and Dad on the beach 2009` the photos in which both have a
   face of their own, taken in 2009, that fit the words. Who is in a photo comes from the faces, so it works the same with every
   model; the words are matched by the chosen model, so they only look at the photos it has been through (the status bar says how
   many of the person's photos were left out). A name counts as a whole word in any case (`Yurii's` too), the longest name wins
   (`Grandma Olga` is not `Olga`), and "with", "and", "on" at the ends of the rest are dropped. A text in double quotes is only words:
   `"Yurii playing guitar"` does not look for Yurii. A dashed yellow box with a name and a question
   mark is a guess ("looks like Mom"); click it to confirm. A face the program missed (small, turned away, dark): hold
   <kbd>Shift</kbd> and drag a box around it.

   **Groups of people.** With many people named, sort them into groups (Family, Friends, Work...). The **People** button (two heads,
   next to the faces icon) opens **People and groups**: the people you named, with the number of faces named and the groups each
   one is in. Select one person or many (<kbd>Ctrl</kbd>+<kbd>A</kbd> selects everybody, Shift + click or Ctrl + click picks several) and tick the
   groups they belong to on the right: a box that is only half filled means some of the selected people are in that group, and a
   click puts all of them in. A person can be in several groups. **New group...** makes a group and puts the people who are selected
   into it, **Show** limits the list to one group or to the people who are in none, **Rename group...** and **Delete group** work on the group that
   is shown (deleting a group does not delete its people), and a click on a column title sorts the list (by **Faces**, the names with
   the fewest named faces come first). Every change is saved at once.

   **Rename person...** (also <kbd>F2</kbd> in the list, and **Rename ...** in the menu of a face) gives the selected person another name
   everywhere: the faces named so in this folder, the same person in the other folders (each folder follows when you open it,
   see below), and the groups the person is in. A name that another person has already makes the two **one person** (you are asked
   first): all their faces are the faces of the one who was there, with that spelling, and in the groups they are there once. That is
   also how to fix a name that was typed two ways. A name that differs only in case is another spelling of the same name.

   **Delete person...** (also the <kbd>Delete</kbd> key in the list) deletes the selected people, one or many, after asking (the default
   answer is No). Every face named so loses its name, in this folder and in the other folders (each folder follows when you open it, see
   below), and the people leave all the groups; the groups themselves stay. Only the names go: the photos and the faces found in them are
   not touched, and a person comes back by naming the faces again (an **Import...** of an older `.plpeople` file brings them back too).

   **Export...** and **Import...** (at the bottom of the window) take the people and the groups to another computer, or into a backup,
   through one `.plpeople` file. **Export...** writes every person with the faces you named (this folder's and, from the shared file,
   the other folders') and every group. **Import...** first tells what the file holds, and after you agree it **adds** it: a face that
   is named here already keeps its name, a group you have gets the people it did not have, a group that is not here is made, and
   nothing is removed, so importing the same file twice changes nothing and a computer that went its own way can be taken in without
   losing what was done here. The part of the file that comes from this very folder (the same path) becomes the names of this folder,
   kept in its `photo-liker-people.json`; the parts of other folders go into the shared `people.json` as examples of how those people
   look (a folder you open later that has a people file of its own puts its own people in place of its part, as it always does). A group
   with the name of a person here, or a person with the name of a group here, is left out, and the message says so. A file made with
   other face models than this version uses brings only its groups.

   ![People and groups: two people selected, one group ticked, one half filled](docs/images/28-people-groups.png)

   Groups are used in three places. The menu of a face shows each group by name with its people in a sub-menu, then the people who
   are in no group, and the person the face looks like at the top. **New person...** asks for a group too (it starts with the one
   you used last; a name that is new makes a new group). And the name of a group typed into the search box finds the photos of
   anybody in it: `Family`, `Family on the beach 2009`, `Family and Yurii` (Yurii together with somebody of the family). A group
   can not have the name of a person. The groups are the same in every folder, and a folder that has people named in it keeps a copy of them next to the photos.

   ![The menu of a face: the likely person on top, the groups with their people in sub-menus, then a person who is in no group](docs/images/29-face-menu-groups.png)
5. **Precision**: the slider at the right end of the strip (**Wide** to **Precise**) sets how strict the searches are. To the
   left they let more photos through (looser matches), to the right fewer (closer matches); the middle is the standard. It moves
   the cutoffs of all the searches together: how well a photo must fit the words and how far below the best one it may be,
   how alike a photo must be for **More like this**, and how close a face must be for the photos of a person. Moving it repeats
   the last search at once, so you can widen a search that found too little or narrow one that found too much. Hold the mouse
   over the slider to see the cutoffs it stands for. The position is kept for each folder in its `photo-liker-config.json` (`SearchPrecision`,
   0 to 100, 50 is the standard). Faces named in the photo (the yellow "looks like Mom?" boxes) are not affected.

   ![The strip with results open and the slider at Wide: more photos, looser matches](docs/images/18-search-wide.png)

   ![The same search with the slider at Precise: fewer photos, closer matches](docs/images/19-search-precise.png)
6. **Model**: the box at the right end of the strip chooses the model that matches words with photos; each line of the list gives the name, the vendor in brackets and the languages the model understands. The choice is kept for each folder
   in its `photo-liker-config.json` (`SearchModel`: `clip-vit-b32`, `siglip2-b16` or `xlmr-vit-b32`; a name the app does not know reads
   as `clip-vit-b32`). The numbers below are from a test with 300 photos and their 1,500 descriptions (Flickr30k): how often the right
   photo was the first result, and one of the first ten.

   ![The model box with its list open](docs/images/20-search-model.png)

   | Model | First | In the first 10 | Speed of the model | Download | Understands |
   |---|---|---|---|---|---|
   | **CLIP B/32** (OpenAI) | 74 % | 97 % | 21 photos/s | 610 MB | English |
   | **SigLIP 2 B/16** (Google) | 88 % | 99.5 % | 5 photos/s | 1.5 GB | English and Russian well, Ukrainian less well |
   | **XLM-R B/32** (LAION) | 78 % | 97.5 % | 16 photos/s | 1.5 GB | about a hundred languages, Ukrainian and Russian included |

   (The speed is the photo model alone, 6 threads, small photos; a real run is also limited by how fast the photos are read and
   decoded.) CLIP B/32 is the standard: the fastest and the smallest download. SigLIP 2 finds the right photo most often, at about
   four times the indexing time. XLM-R is as fast as CLIP, a little better in English, and the one for descriptions in Ukrainian
   or Russian: in the [Immich project's benchmark](https://docs.immich.app/features/search) of the same models it finds 76 % for
   Ukrainian against 65 % for SigLIP 2 B/16 (Russian: 76 % against 81 %, English: 77 % against 85 %, CLIP B/32 70 %).
   The results of different models can not be compared, so each model has to go through the photos once: **Update index** does it,
   and only that: the faces, the names of the people and the dates are kept, and so are the results of the models you used before,
   so going back to one of them costs nothing (a model's results take 2 to 3 KB per photo in the index). The strip says how far it is
   ("3,000 of 12,345 photos for SigLIP 2 B/16"); until it is done a description or **More like this** only looks at the photos that
   are done (the status bar says how many were left out), while dates and people work on all of them. Stopping and continuing works as always, and the box is locked
   while photos are being analyzed. The first time a model is used it is downloaded, after asking.
   The scores of every model are put on the scale the cutoffs and the **Precision** slider were made for (from the same test), so the
   middle of the slider finds about as many photos with each; on your own library you may still want to move it.

| Input | What it does |
|---|---|
| Click / right click on a face | The menu of the face: name it, find the person, delete it. |
| <kbd>Shift</kbd>+drag over the photo | Mark a face that was not found (with the face icon on). |
| <kbd>Enter</kbd> in the search box | Search. |
| <kbd>Esc</kbd> | Close the results. |

The models need the current Microsoft Visual C++ runtime (it comes with Windows updates, or as the *Visual C++
Redistributable* x64). PhotoLiker loads the one of Windows first thing when it starts: some programs (the shell extension of
TortoiseGit, for one) put an old private copy of it into every program that opens a file or folder dialog, and ONNX Runtime
does not just fail with that, it takes the whole program down (`0xC0000005` while loading the models). If an old copy is
there all the same, loading the models stops with a message that says so, and so it does when the runtime is not on the
computer at all (the message gives the address to get it from). The setup looks for it too (version 14.40 or newer), and
offers the download page the way it does for the .NET Desktop Runtime; answering *No* installs anyway.

How long indexing takes depends mostly on the processor and on how fast the photos can be read: on a 6-core desktop
processor it is about three photos per second (20,000 photos: roughly two hours), a network drive can be slower. It does
not need a graphics card.

Where the date of a photo comes from: the EXIF date of the camera. If that is missing or cannot be believed, the date the file
was created is used instead (for photos copied off a camera or a card that is about the day they were copied), and the status
bar says how many of the results are dated that way. A camera date is not believed when it is before 1900 or in the future (a scanned film of 1987 is fine; the date of a file before 1995 is
not believed, it is the clock of a card that was reset), or
when it is on January 1 before noon (an old camera that lost its clock starts again there, and writes `2001-01-01` into every
photo) and the file was not created at about that time (two days, for a time zone); a real photo of New Year's night is
kept. An index made before dates were kept gets them when you press **Update index**: that reads only the start of each file,
needs no models and takes about a minute per 2,000 photos on a network drive.

What is kept where:

- **The index** (what was found in each photo, and when it was taken, with one vector for each search model that has been through it) is a cache in `%LocalAppData%\PhotoLiker\index`, one file per photo folder.
  It can always be rebuilt, so deleting it only costs the time of indexing again. Your photos are only read, never changed
  (except by [Align dates](#aligning-file-dates), which you press yourself).
  To use it on another computer (or to index on the faster one), choose **I/E > Export index...** (the first button of the
  strip: import / export), bring the `.plindex` file over, open the same photos there (whatever the drive letter) and choose
  **I/E > Import index...**. When videos have been analyzed the same file carries them (their moments, faces and the speech that was read): the question of the import says so, and the videos analyzed
  for that folder are replaced by them; a file made without videos leaves the folder's videos as they are. The index of a big library is hundreds of megabytes, so a bar appears next to the **I/E** button
  while the file is written, read or put in place, with the percent in the status bar; the button of the program on the taskbar fills with it.
  **Update index** then brings it up to date: photos whose size and date are the same are not analyzed again. The models
  are downloaded there on first use, or copy the `models` folder (below) along. A search by description needs the search
  model's files, so **Update index** asks to download them also when every photo is in the imported index already (only the
  search model then, the face models wait until a photo needs them).
- **The names you give** are kept in `photo-liker-people.json` in the photo folder, next to the photos: the face examples of each
  person. It is plain JSON, and a rebuilt index finds the same people again. (The only other file PhotoLiker adds to a folder is the
  copy of the groups, `photo-liker-groups.json`, see below.)
  The people of all your folders are also collected in `%LocalAppData%\PhotoLiker\people.json`, so a folder you open and index
  for the first time already knows the people you named in the others: their names are in the list of the face menu and
  the search box, typing one finds the photos of that person in this folder, and a face that looks like one of them is
  offered as "Looks like ...". Names are matched without caring about case, so *Mom* in two folders is one person.
  A face named in another folder is only an example here, it is not marked as named: the faces you confirm in this folder
  go into this folder's file. The file of a folder stays the truth about that folder (delete it and the folder's people are
  gone from the shared file the next time the folder is opened), the shared one is a copy that can be deleted any time.
  It also remembers the last 100 renames of people (**Rename person...**): a folder you open later that still has a person under the
  old name gets the new one in its own file, unless the person was named in it after the folder last agreed with the shared file
  (a new person who has the old name is somebody else and is left alone). Deleted people (**Delete person...**) are remembered the same
  way and by the same rule, in order with the renames (the last 2,000 names); a folder that the shared file has never heard of keeps its people.
  Folders you named people in before this existed join it when you open them once (no indexing needed).
  The **groups** of people are one set for all folders, kept in `%LocalAppData%\PhotoLiker\people-groups.json` and also in
  `photo-liker-groups.json` in every photo folder that has people named in it, so that the groups travel with the photos (to
  another computer, into a backup) the way the names do. Both are plain JSON and say when they were saved, and the one saved
  later is the set: when you open a folder whose copy is newer than the groups on this computer (a new computer, or a change made on another
  one) the copy replaces them, and an older or missing copy is written again. A change is written to both at once, so a group you
  deleted stays deleted in every folder you open afterwards. Two computers that both changed the groups since they last met are
  not merged: the later change wins as a whole. A folder that can not be written (read-only, a drive that is off) only misses its
  copy, the status bar says so and the groups on this computer are saved all the same. Delete a copy and it is written again
  the next time the folder is opened. To move the people of *all* folders and the groups in one go, use **Export...** / **Import...**
  in the People window (see Groups of people above): a `.plpeople` file is plain JSON too, with the vectors as base64.
- **The models** are in `%LocalAppData%\PhotoLiker\models`, a folder for each, downloaded when they are first needed: to match
  words with photos CLIP ViT-B/32 (OpenAI, MIT licence, the standard), SigLIP 2 Base/16 (Google, Apache 2.0) and XLM-RoBERTa with ViT-B/32 (LAION,
  MIT licence) (see **Model** above; the last two are ONNX exports of the Immich project, fixed to one revision), and
  InsightFace's SCRFD and ArcFace (`buffalo_l`) to find and recognize faces. The InsightFace models are free for
  non-commercial use only, which fits a private photo library. Delete the folder of a model you do not use to get its space back.

## Happy path walkthrough

1. Launch the app with a photo folder loaded.
2. Browse to the next image using the **Right Arrow** key.
3. Toggle like/unlike for the current image using the **Space** key.
4. Move back using the **Left Arrow** key.

| | |
|---|---|
| ![Next photo](docs/images/02-next-photo.png) | ![Liked photo](docs/images/03-liked.png) |
| **Right Arrow**: next photo. | **Space**: the photo is copied to the Liked folder. It gets a green check, in the viewer and on its thumbnail. |

![Previous photo](docs/images/04-previous-photo.png)

### Keyboard and mouse

| Input | What it does |
|---|---|
| <kbd>Right</kbd> / <kbd>Left</kbd> | Next / previous photo. Clicking a thumbnail jumps to it. |
| <kbd>Home</kbd> / <kbd>End</kbd> | The first / the last photo of the list (of the search results, while they are shown). |
| <kbd>PageDown</kbd> / <kbd>PageUp</kbd> | The first photo of the next / the previous month of the list. The list is cut into runs of photos of the same month, in the order it has (see **SortOrder**), so in a folder that is not in date order every change of month counts. A photo's month is the one of its date: the EXIF date if the folder is [indexed](#photo-search), otherwise the date its file was created. The status bar names the month. |
| <kbd>Space</kbd> | Like the photo (copy it to the Liked folder), or remove the copy again. |
| <kbd>Delete</kbd> | Move the photo to the `Deleted` folder and show the next one (see [Deleting photos](#deleting-photos)). |
| <kbd>1</kbd>-<kbd>9</kbd>, <kbd>A</kbd>-<kbd>Z</kbd> | Save the photo in a group, or take it out again (see [Groups](#groups)). |
| <kbd>Alt</kbd>+<kbd>1</kbd>-<kbd>9</kbd> (also on the numpad), <kbd>Alt</kbd>+<kbd>A</kbd>-<kbd>Z</kbd> | While search results are shown: save *all* of them in the group, after telling how many photos and MB that is and asking. A group without a folder gets one named after the search (see [Groups](#groups)). |
| <kbd>0</kbd> | Fit the image to the viewer (after zooming in). |
| <kbd>Alt</kbd>+<kbd>Enter</kbd> | Show the photos of the list as a [slideshow](#slideshow) on the whole screen, beginning with the shown photo. In it <kbd>Right</kbd> / <kbd>Left</kbd> show the photo next to the shown one and pause the show (so does any other key but <kbd>Esc</kbd>; <kbd>Space</kbd> continues it), <kbd>Backspace</kbd> shows what was on the screen before, while the keys that change how it looks do not pause it: <kbd>F</kbd> / <kbd>N</kbd> turn the faces / the names of the people on and off, <kbd>Down</kbd> / <kbd>Up</kbd> choose the next / previous effect, <kbd>L</kbd> the look, <kbd>B</kbd> the card, <kbd>1</kbd> <kbd>2</kbd> <kbd>3</kbd> <kbd>4</kbd> <kbd>M</kbd> the collage; and <kbd>Esc</kbd> (or <kbd>Alt</kbd>+<kbd>Enter</kbd> again) goes back. Like F1-F3 it also works while you type into a text box. |
| <kbd>F1</kbd> | Open the [About box](#about-box). |
| <kbd>F2</kbd> / <kbd>F3</kbd> | Open the [user manual](#user-manual) in Ukrainian / in English, in the browser. F1-F3 also work while you type into a text box. |
| <kbd>F5</kbd> | List the folder again from scratch instead of from the saved list (see [Big folders open at once](#big-folders-open-at-once)). |
| <kbd>Ctrl</kbd>+<kbd>C</kbd> | Copy the photo to the clipboard, as a file and as a picture: paste it into Explorer or a messenger. |
| <kbd>Ctrl</kbd>+<kbd>+</kbd> / <kbd>Ctrl</kbd>+<kbd>-</kbd> | Rotate the photo a quarter clockwise / counterclockwise and save it (see [Rotating photos](#rotating-photos)). The plus of the main keyboard (with or without <kbd>Shift</kbd>) and the numpad keys both work. |
| <kbd>Ctrl</kbd>+<kbd>D</kbd> | Change the date of the shown file in a small dialog: the **Date Taken (Original)** of a JPEG photo (the dates of its file follow it) or **Recorded** of a video (written into the video, and the dates of its file follow). It is the same dialog and the same saving as the **...** of that row in the metadata grid. A file of another kind has no date to change and the status bar says so. Not in the [slideshow](#slideshow). |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd> | Open the [Draw](#draw) window for the shown photo: draw on it, write text on it, crop it, scan the text in it. A video cannot be drawn on. Not in the [slideshow](#slideshow). |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>M</kbd> | Open the [Scan manuscripts](#scan-manuscripts) window, starting with the shown photo as its first page: read handwritten or printed pages into text beside the photo, correct it, turn the photos, save the text as a PDF, an EPUB or a Word document. Not in the [slideshow](#slideshow). |
| <kbd>Ctrl</kbd>+mouse wheel | Over the photo: zoom, then drag to pan. Over the thumbnail strip: change the size of the thumbnails. |
| <kbd>Enter</kbd> | On a video: play it, or pause / resume it ([Videos](#videos)). A click on the poster plays it, a click on the playing picture pauses it. |
| <kbd>Shift</kbd>+<kbd>Right</kbd> / <kbd>Left</kbd>, <kbd>Ctrl</kbd>+<kbd>Right</kbd> / <kbd>Left</kbd> | While a video plays: 5 seconds / 30 seconds ahead or back. |
| <kbd>Ctrl</kbd>+<kbd>Up</kbd> / <kbd>Down</kbd> | While a video plays: the volume up / down. |
| <kbd>Esc</kbd> | While a video plays: back to its poster picture (the next <kbd>Esc</kbd> closes search results). |
| <kbd>.</kbd> / <kbd>,</kbd> | On a video: go to the next / the previous place a search found in it (without a search, the next / previous moment), and play from there. |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | On a video: save the picture it shows as a photo in the Liked folder, with the date it was recorded there. |
| Mouse over a 3D model | Left button: turn it. Right or middle button: move it. Wheel: zoom (no <kbd>Ctrl</kbd> needed). Double click: start over. The buttons in the top right corner look at it from the front, the back, the left, the right, the top or the bottom, and **Wireframe** shows the edges of its triangles (see [3D models (STL)](#3d-models-stl)). |

Keys are ignored while you type into a text box: the value you are editing in a grid, the search box. A click on the
photo (or on a thumbnail, or on the empty space around the photo) takes the keyboard focus out of the text box, so the keys
work on the photo again.

### Toolbar

The toolbar is a column of icons at the left edge of the window, from the top of it to the bottom (like the side bar of Home Assistant). The **three bars** at its top
show the names of the buttons next to their icons, and hide them again; the choice is kept for the next start. In a window that is too low for all the buttons the last
ones are behind the arrow at the bottom of the column.

![The toolbar with the names of its buttons shown, and the Properties panel next to it](docs/images/41-toolbar-names.png)

| Button | What it does |
|---|---|
| **three bars** (top) | Show or hide the names of the buttons. |
| **Properties** (a small window with a title bar) | Fold the panel with the two grids into a thin tab at the edge, and bring it back; it is lit while the panel is shown. See [The Properties panel](#the-properties-panel). |
| **Open** | Open a photo folder. A right-click on it lists the ten folders opened last (the open one is ticked): click one to open it, or **Clear the list**. |
| **Save** (a floppy disk) | **Save As**: asks where, and saves a copy of the shown photo or video under the name and in the place you choose (it keeps the dates of the file; a file that is there is written over only after you said yes). **A photo can be given another format as it is saved**: pick the type in the *Save as type* list (the photo's own format is the first, then JPEG, PNG, BMP, GIF and TIFF) or type the extension, and the photo is converted, whole, at its full size and upright, with the dates of the file; a JPEG and a TIFF take its Exif dates, the camera, the description, the artist and the copyright along (a PNG the date taken and the camera, BMP and GIF nothing: they have no room for them), and transparent parts become white where the format has none (JPEG, BMP). The same format (also as `.jpeg` for `.jpg`) is a copy of the bytes, as before; a name that says no format gets the extension of the photo (`x.xyz` becomes `x.xyz.jpg`, and a file of that name that is there is not touched). A WebP or HEIC photo can be converted to any of the five where Windows can read it (it needs its WebP / HEIF image extension), but is never saved as such (Windows has no encoder for them); a picture with several frames (a moving GIF, a TIFF of pages) is converted by its first frame. A video is copied as it is. With the **Colorize** bar showing colours, or the **Refocus** bar working, it saves the picture as it looks on the screen now, as a JPEG with the Exif of the photo and its dates unless you pick another type (the same five), and the name it suggests is the one the bar's own **Save a copy** would give. The photo that is shown is never changed. |
| **Copy** | Copy the shown photo to the clipboard (the same as <kbd>Ctrl</kbd>+<kbd>C</kbd>). |
| **Dark** / **Light** (a moon / a sun) | Switch the theme, see [Dark and light theme](#dark-and-light-theme). |
| **Open Source Folder**, **Open Liked Folder** | Show the photo folder, or the Liked folder, in File Explorer. |
| **Load Liked Folder** | Load the Liked folder as a photo folder of its own. |
| **Generate Video** | Turn photos into a video with ffmpeg, see [Generate Video](#generate-video). |
| **Align dates** (the calendar with the green equals sign) | Make the dates of the photo files the date the photo was taken, see [Aligning file dates](#aligning-file-dates). |
| **Remove empty folders** (a folder with a red cross) | List the folders that hold no photos and remove them, see [Removing empty folders](#removing-empty-folders). |
| **Find duplicates** (two overlapping photos) | Find photos that are the same file in different folders and move the copies in the worse folders away, see [Finding duplicates](#finding-duplicates). |
| **Video speech** (a video frame with a speech bubble; there while **SupportVideo** is on) | A table of the videos of the folder with what is said in each of them and their moments, hearing videos again in another language, and an export of the whole table to Excel, see [Videos](#videos). |
| **Colorize** (a photo that is grey in its lower left and in colour in its upper right) | Give colours to the black and white photo that is shown (the bar over it: the colours change as you move its sliders, and **Save a copy** writes them), or to many photos at once, as copies next to them, see [Colorizing black and white photos](#colorizing-black-and-white-photos). |
| **Refocus** (a photo with a sharp ring and soft lights) | Take the shown photo in portrait mode with a floating bar: click where the focus should be, and the sliders change the blur, the sharp zone and the haze, see [Refocusing photos](#refocusing-photos). The button opens the bar and closes it again. |
| **Register Context Menu** | Add *Open in Photo Liker* to the right-click menu of folders (the same button removes it). |
| **STL files** (a blue cube with a green check mark) | Put Photo Liker in Windows' list of programs for `.stl` files and open Windows' **Default apps**, where you choose it; when it is in the list already, a click asks whether to open **Default apps** again or to take it out of the list. It is lit when Windows' choice is Photo Liker. See [3D models (STL)](#3d-models-stl). |
| **Help** (the question mark) | The *About* box: the version, the keys and the user manual, see [About box](#about-box). |
| **Make a book** (a teal book with a photo on its cover; after Help and a separator) | Make a PDF, an EPUB or a Word (DOCX) book of the photos, with a text above and below each photo and the photos in the order you choose, see [Make a book](#make-a-book). |
| **Trace bitmap** (an orange tile with a curve and two nodes; after Make a book) | Turn the photo that is shown into a vector drawing, an SVG or a DXF file of a size in millimetres, with the scans and the options of the Trace Bitmap of Inkscape, see [Trace bitmap](#trace-bitmap). |
| **Video to GIF** (a violet tile with a play triangle and a round arrow; after Trace bitmap) | Make an animated GIF of a part of a video, to paste in a README, a chat or a page, see [Video to GIF](#video-to-gif). |
| **Telegram sticker** (a blue face on a white die-cut sticker with a peeling corner; after Video to GIF) | Cut the subject out of the photo that is shown and save it as a sticker for Telegram, a WebP or PNG of 512 pixels with a see-through background, see [Telegram sticker](#telegram-sticker). |
| **Draw** (a pencil that has just drawn a red curve; after Telegram sticker) | Draw on the photo that is shown, write text on it, crop it and scan the text in it, see [Draw](#draw). <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd> does the same. |
| **Scan manuscripts** (a sheet of paper with lines of blue handwriting and a green check mark; after Draw) | Read handwritten or printed pages into text you can correct beside the photo, and save it as a PDF, an EPUB or a Word document, see [Scan manuscripts](#scan-manuscripts). <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>M</kbd> does the same. |
| **Computer voice** (a teal tile with the bars of a sound wave; the very last button) | Hear what is said in a video, tell who speaks, and make a video with a new voice, in another language if you like, for YouTube, see [Computer voice](#computer-voice). |

#### The Properties panel

The two grids, the settings (above) and the properties of the photo (below), are in one panel with a title bar, and the panel can be put where it suits you:

- the **⋮** menu of its title bar docks it to the **left** (where it starts), the **right** or the **bottom** edge of the window (at the bottom the two grids stand side by side);
  drag the thin bar between the panel and the photo to give it the width or height you want;
- **Float in a window of its own** takes it out of the window: a tool window you can put anywhere, also on another screen. The close button of that window, or a double click on
  the bar under its title, docks the panel back to the edge it came from (a double click on the title of a docked panel floats it);
- the **‹** button of the title bar, or **Collapse to the edge** in the menu, folds the panel into a thin tab with its name at that edge, and the photo gets the room. A click on the
  tab, or on the **Properties** button of the toolbar, opens it again. While the panel is folded away there is no grid to read the date in, so the date the photo was taken
  (for a video the date it was recorded, below its length) is written in the bottom right corner of the viewer, white on a dark band as in the [slideshow](#slideshow), by the same rules as the slideshow's
  date. It goes when the panel is back. It is not written over a video while it plays.

![The panel docked at the bottom: the two grids side by side](docs/images/42-panel-bottom.png)

![The panel floating in a window of its own over the main window](docs/images/43-panel-float.png)

Where the panel is, how big it is and whether it is folded is kept for the next start (in `global-config.json`, with the names of the buttons).

The window that a button opens carries the icon of that button: in its title bar, and in Alt+Tab. Generate Video, Align dates (also the window that gives
photos a date), Remove empty folders, Find duplicates, Colorize, Video speech and the About box (the question mark) have theirs; the People window, the windows that
rename a person or a group and the one that copies results into a group have the icon of the People button of the search strip, and the one that
names a face has the faces icon. They are drawn from the same pictures as the buttons, again at each size a title bar can ask for (16 to 64 px), so
they stay sharp at any scaling of the screen. (A window with the dialog frame has no icon in its title bar in Windows, so those windows have a thin
fixed frame instead.)

#### Generate Video

Turns photos into a video with ffmpeg. A copy of `ffmpeg.exe` ships with the app; otherwise the one on your `PATH` is used. The dialog opens
at once and follows the dark theme of the window. A step by step walkthrough with screenshots is in
[How to make a video of your photos](docs/how-to-generate-video.md).

- **Photos from** picks the photos:
  - **Current**: the loaded ones, the folder or the search results;
  - **Liked**: the copies in the Liked folder;
  - one of the **group folders** that are in the Liked folder (`A - Group`, `3 - Group Family`, ...), each listed under its own name once
    the dialog has looked them up.

  It starts on **Liked**, and every entry shows its number of photos, "Liked (123)" (the folders are counted in the background, one after
  the other, so a count shows `...` until it is known).
- **Output folder** follows the pick: the folder of the photos, or the Liked or group folder. One that you typed or browsed to is left alone.
- **The settings are kept with the photos.** When you press *Generate*, every value of the dialog is written to `photo-liker-video.json` in the
  folder of the picked source (the Liked or group folder, or the folder of the loaded photos), and the next time you open the dialog or pick that
  folder in *Photos from* they are put back. The log says where they were saved.
  - What is kept: the sort order, the output folder and file name, the audio and its Repeat/Once, the cover with its ticks and times, the
    resolution, *Start*, *End* and *Use random*, the codec, the quality, the cut on the beat with its ÷2/×2, and the effect.
  - Paths below the folder or beside it are stored relative to it (`"AudioPath": "..\\music\\song.mp3"`), so a folder that is moved or opened from
    another machine keeps working. A file name the dialog made itself (`timelapse_<date>_<time>.mp4`) is not put back, a new one is made each time.
    The random times are not kept: they are drawn again.
  - The file is plain, indented JSON that you may edit. A value that is missing, or one that makes no sense, leaves the dialog as it is; a
    file that cannot be read is ignored. *Photos from* itself is not in it: it is the folder the file is in.
- **Sort order** is the order of the photos in the video. It starts as the *SortOrder* setting.
  - Oldest first, newest first: by file date, as the *SortOrder* setting does. A copy in Liked or a group goes by the date of its photo, not by
    when it was liked.
  - By name: as Explorer lists them, `IMG_2` before `IMG_10`.
  - Random: a new order for each video.
  - As listed.
- **Resolution**, **Video codec** (H.264 / H.265: a folder that has no saved settings starts with **H.265**, which makes a smaller file that not every player reads; after that the codec of the last video of the folder is put back) and **Quality (CRF)**: lower is better and bigger, and the same look needs a higher number for H.265, so the window starts at **28** for H.265 and **23** for H.264 and moves the number when the codec is changed, as long as it is still the usual one of the codec it was on; a number you set yourself stays.
- **Frame time range** gives the time of the first photo (*Start*) and of the last (*End*), the others in steps between them.
  **Use random** instead gives each photo a time of its own, picked at random between the two (it does not matter which of them is the larger).
  The times are drawn in the dialog, when you tick the box and whenever you pick another folder in *Photos from* (tick it off and on to
  draw again), so that *Video length* is the sum of the times that were drawn and the video gets exactly those times. Changing *Start* or *End*
  moves the same draw along, and making another video from the same dialog gives the same times.
- **Cover (optional)** is a picture of your choice for the start and/or the end of the video.
  - **Browse...** picks it, and a preview shows it (small, and upright, as it will look).
  - **Show at the start** (ticked to begin with) shows it before the photos, for the number of seconds in the box beside it (3 to begin with).
    The *Frame time range* is spread over the photos only, the cover is not part of it.
  - **Show at the end** (not ticked to begin with) shows it after the last photo, for the seconds in the box beside it (3 to begin with).
    With the photos set to **Repeat** and a longer audio, the cover takes the last seconds of the audio (the photo that is showing then is cut
    short), so the video still ends together with the audio.
  - The two ticks and their times are on only when there is a cover, a time only while its tick is on. With both ticks off the cover is left out
    (the log says so).
  - **Clear** takes it away again (the ticks stay for the next cover).
  - The cover is the first picture of the video whatever the sort order is, and the last one if it is shown at the end. A photo that is the
    cover as well is shown once, as the cover.
- **Audio (optional)** puts a sound under the video.
  - **Browse...** picks the file (mp3, m4a, wav, flac, ogg... anything ffmpeg can read). Only the sound of the file is used, not the cover
    picture of a music file.
  - **Play audio** and **Stop** let you listen to it first (ffmpeg makes a WAV of the first 10 minutes of it in a temporary folder, which is
    removed when the dialog closes). **Clear** takes it away again.
  - The length of the audio is shown beside it (`Length: 3:25`; ffmpeg reads it, `unknown` if the file has none).
  - A longer audio is cut where the video ends (unless the photos repeat for it, see below), and a shorter one is played over and over
    until the video ends (or once, see below).
- **Rhythm (experimental)**, **Cut photos on the beat**: finds the beats of the audio (it needs an audio file, and starts when you tick the box;
  a few seconds for a song) and changes the photo on a beat.
  - Each photo is shown for a whole number of beats, as near its time (*Start* to *End*) as that can be, and at least one beat. The cover at
    the start is moved to the nearest beat, so that the first photo starts on one. The photos play once, and the video is as long as they are
    (the audio is cut, or played over and over, as it always is).
  - The dialog grows by a strip of **bars**: how hard the sound hits (blue), the beats found (orange) and where the photos change (green).
    It shows 20 seconds of the audio at a time; the scroll bar, the mouse wheel (click the strip first) or dragging moves along it.
  - The tempo found and the number of beats are shown beside the box. The beat is sometimes taken for half or double of what you would tap:
    **÷2** keeps every second beat, **×2** puts a beat between each two (the photos follow at once).
  - **Use random** and **Photos: Repeat** do not go with it: they are put off and greyed while the box is ticked, and are what they were
    when you untick it. With no clear beat in the audio (speech, ambient music...) or a file ffmpeg cannot read, the times are used as set.
  - How it works: ffmpeg decodes the audio, the rise of the spectrum (in 40 bands, as the ear hears pitch) gives the hits, the tempo comes from
    how they repeat and the beats from dynamic programming (Ellis, "Beat Tracking by Dynamic Programming", 2007). No library is added.
    Checked on clicks at known times (cuts land within a video frame of them) and on six real songs (the strength at the beats is several
    times that between them); how it *sounds* is for you to judge.
- **Repeat or once** has a box for the photos and one for the audio (both are off without an audio file). Each one matters when the other is the longer.
  - **Photos: Once** plays the photos once, so that a longer audio is cut.
  - **Photos: Repeat** plays them over and over, in the same order and with the same times, until the audio ends, when the audio is longer than
    the cover and the photos once through. The audio is then played once and ends the video, and the cover is shown only at the start and/or at
    the end, once (it is not repeated with the photos).
  - **Audio: Repeat** (the default) plays an audio that is shorter than the photos over and over until they end.
  - **Audio: Once** plays it once and the rest of the video is silent (the video is as long as the photos either way).
  - An audio whose length is not known (`Length: unknown`) is not repeated for.
- **Effect** (`None` to begin with) puts the effects of the slideshow on the photos of the video: how a photo moves while it is shown and how it changes into the next one. The box offers `None` (the
  photos as they are, the quick way), `Random`, and then every effect of the slideshow: `Fade`, `Slide`, `Zoom`, `KenBurns`, `Parallax`, `Portrait`, `Tilt`, `DollyZoom`, `PushUp`, `PushDown`, `CrossZoom`, `Wipe`,
  `Iris`, `Pixelate`, `Ripple`, `Cube`, `BlurDissolve`, `DipToBlack` and `DipToWhite` (see [Slideshow](#slideshow)). `KenBurns`, `Tilt`, `Parallax`, `Portrait` and `DollyZoom` move the photo (and
  dissolve it into the next, as in the slideshow); the others change it into the next one and leave it still. `Random` is a different one of the effects that need no model for every photo, never the same
  twice in a row (as in the slideshow, it never picks `Parallax`, `Portrait` or `DollyZoom`). A change takes the end of the time of the photo that goes (a share of it, at most 0.8 s), so the next photo is whole
  from the moment of its own time and the video is as long as it is without effects. The cover stays still. The drift of `KenBurns` and `Tilt` is at random (the faces the search found are not looked for here).
  **The choice is kept with the photos**: it is written to `photo-liker-video.json` of the picked source with the rest, so each folder and each group has its own, and a folder that has none starts on `None`
  (a file of an earlier version, which had the *Depth parallax* box that was never kept, starts on `None` too). `Parallax`, `Portrait` and `DollyZoom` need the depth model: choosing one asks to download it
  (99 MB, once) if it is not on this computer, and the box goes back to what it was if you say no; the model is looked for again when the video is made (an effect that a folder saved is not asked about when
  the window opens), and a video whose model is gone is made without the effect, and the log says so. With any effect the video is drawn frame by frame here and given to ffmpeg (25 frames for every second of
  the video), instead of being cut from the photos by ffmpeg, so it takes longer. Measured on this PC (12 cores, no graphics chip used) for a video of 18 seconds at full HD, made of six 12 megapixel photos: 5 to 10 seconds with the changes (`Wipe` 5.5, `Fade` 8, `Ripple`, `Cube`
  and `BlurDissolve` 9 to 10), 13.5 with `KenBurns` and 18 with `Tilt` (turning a photo costs the most), and half a second more for every photo with a depth effect. Everything else (the times, the cover, the audio and how it repeats, the cut on the beat, the
  size, the codec) works as it does without it.
- **Video length** is how long the video will be with the settings as they are: the photos of the picked folder with the time of each, plus the
  cover (and its time at the end, if ticked; with the photos set to **Repeat** and a longer audio: the length of the audio). It follows every change at once, and, when an audio is
  chosen, says what becomes of it (cut, played over and over, played once and then silence, about as long as the video, or how many times the
  photos play). It is exact for the photos it counts: photos that have gone from the disk since they were listed are not taken off, and the video
  is a few hundredths of a second longer than the times add up to.
  With an **Effect** the video is exactly that long (checked against real ffmpeg in 19 settings for the depth parallax, and for the changes by a test that counts the frames: covers, random times, the cut on the beat, an audio that is cut, repeated or followed
  by silence, photos that repeat for it). Made the usual way, one case is not: with **Photos: Repeat** and a longer audio, and no cover at the end, the video ends with the last photo that is shown
  whole, up to one photo's time before the audio ends (9.04 s for a 10 s audio and photos of 1 s). That is ffmpeg making a video of stills at the rate they come; a constant 25 frames a second
  makes this case right and every other one up to a second too long, so it is left as it is (a test keeps it from getting worse).

How the photos are prepared:

- With an **Effect** none of the following is done: the photos are read as the slideshow reads them (upright, any kind of picture), drawn into frames the size of the video
  with black bars where the photo does not reach, and given to ffmpeg as raw frames.
- Photos that have gone from the disk since they were listed are left out.
- The photos come out the way the app shows them, turned upright by their EXIF orientation. ffmpeg is told not to turn them itself (ffmpeg 7.1
  also turned the photos that come after a turned one, so landscape photos came out as portrait), so before it starts, each photo that has to be
  turned or mirrored is copied upright, no bigger than the video frame, into a temporary folder that is removed when the video is done; the log says
  how many. Photos that GDI+ cannot read are left as they are.
- ffmpeg also cannot join pictures of different kinds (a PNG followed by JPEG files gives a video of one frame, without an error), so when the
  pictures are not all of one kind, say PNG photos among JPEG ones or a PNG cover, those that are not JPEG are copied as JPEG the same way.
- The video is encoded without B-frames (`-bf 0` for libx264, `bframes=0` for libx265). With them the encoder reorders pictures and the file
  has to delay the decode time of the first ones by a stretch of the first three pictures (3.32 s behind a cover of 3 s); ffmpeg writes that as
  an edit list, and a player that does not honour it shows the video that much late: the cover for twice its time and the end 3 s too late,
  although the file itself says the right length. Without B-frames there is nothing to delay. For a slideshow of stills the size is the same.
  Videos made before this still have the delay.

#### Make a book

The **Make a book** button (a teal book with a photo on its cover, after Help and a separator) makes a **PDF** or an **EPUB** book of photos: a page for each photo, a text
you write **above** it and a text **below** it, and the photos in the order you put them in. Like Generate Video it works on the loaded photos, the Liked folder or a
group, and it follows the dark theme of the window.

![The Make a book window](docs/images/48-make-book.png)

- **Photos from** picks the photos: `Current` (the loaded ones; the window starts on them, and on `Liked` when nothing is loaded), `Liked`, and each group folder, with the number of photos (counted in the background, so the window opens at
  once). The photos of a folder that has no book yet start in the order of **Sort by** (the order of the folder's setting); **Sort** puts all the photos in an order again.
  Videos are left out.
- **The thumbnails are the order of the book.** Drag the picked photos to a place (a line shows where they will go; the view scrolls by itself at its top and bottom edge, and
  <kbd>Esc</kbd> gives the drag up). <kbd>Ctrl</kbd> and <kbd>Shift</kbd> pick several. <kbd>Alt</kbd>+arrows move the picked photos one place (a row with up and down), <kbd>Alt</kbd>+<kbd>Home</kbd> and
  <kbd>Alt</kbd>+<kbd>End</kbd> to the start and the end; the buttons above the list do the same and **To place...** asks for a number. **Leave out** (<kbd>Delete</kbd>) keeps a photo in the list,
  dimmed and crossed, but out of the book, and **Put back** undoes it. The two round arrows **Rotate left** and **Rotate right** (<kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>+</kbd>, as in the main window) turn the picked
  photos a quarter in the book: the thumbnail and the picture at the right show it, and the PDF page follows (a landscape photo turned a quarter is a portrait page). Only the **book** turns them, so it works for any format
  and your photo files, their Exif and their dates are never touched (the Rotate buttons of the main window, by contrast, write a flag into the JPEG itself); a turn is a step of **Undo**. **Reverse**, **Sort**, every move and every leaving out can be undone with **Undo** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>, a hundred
  steps) and done again (<kbd>Ctrl</kbd>+<kbd>Y</kbd>). The slider under the list sets the size of the thumbnails (80 to 320 px). Each thumbnail has its number in the book, the file name, and a blue mark for a text
  above it and one for a text below it. The photos are read only when they come on the screen, a few at a time, and only if they are still there when their turn comes, so a list of
  thousands opens at once and scrolling fast does not queue the photos that went by.
- **Draw.** The **Draw** button next to the two turn buttons (or a **double-click** on a thumbnail) opens the [Draw](#draw) window for the photo that is picked (the one with the focus, when several are), and what **Save** writes over
  the photo file is what the book is made of: its thumbnail and the picture at the right are read again when the window closes.
- **Above the photo** and **Below the photo** are two Rich Text Boxes for the photo that is picked (with several picked there is nothing to write to). They look like paper (black on white)
  in either theme. The buttons give **bold, italic, underline, strike-through**, the **size** (4 to 200 points; 12 is the size of text that has none of its own), the **colour**, and the
  alignment: **left, centre, right and justified** (a Rich Text Box has no justification of its own; the paragraph format of Rich Edit is set directly). A pick that is in more than one look
  (a bold word in the middle) is changed run by run, so each run keeps its other looks. What is written is kept as the RTF of the box; one Enter is one paragraph and Shift+Enter a line break.
  **Lists:** the two buttons after the alignment make the picked paragraphs a **bulleted** or a **numbered** list (1. 2. 3., which Rich Edit numbers itself: the next item gets the next number, and
  a list that is cut by a paragraph that is not in it starts from 1 again). Press the button of the list the paragraph is in once more to take it out; Enter in an item with nothing in it ends the list;
  **T✕** takes the list off too. The bullet or the number is not a part of the text (the text of the box has none) and hangs out to the left of the item, a quarter of an inch, as it does in a
  word processor; the PDF, the EPUB and the Word document draw it before the text of the item with the same hang, and an item with nothing written in it shows nothing. A list in a Word document is
  the bullets and numbers as text with a tab after them, not a list that Word numbers (so if you add an item in Word, number it yourself). One level only: an item is not nested in another.
  **Show all characters** (the **¶** button): draws a dot in each space, an arrow in each tab, a ¶ at the end of a paragraph and a bent arrow at a line break, for as long as the button is down.
  They are only drawn, over the text, in a blue-grey: they are not in the text, in what is saved or in the book, and the button is off each time a window opens. There is one font for the whole
  book (below), not one per text; tables and nested lists are not offered.
- **Make** picks **PDF**, **EPUB** or **DOCX** (a Word document). **Title** and **Author** (both optional) make the first page of the book, and for an EPUB its name in the library. For a **PDF** or a **DOCX**: the **Page**
  (A4, A5, Letter, or a 21 cm square), **Turned** (portrait, landscape, or *as the photo is*: each page as its photo is), the **Margin** in millimetres (0 to 60), the **Font** and
  **Page numbers** (small, grey, at the foot, the title page has none). The fonts offered are the ones of Windows that have Latin and Cyrillic letters and are installed on the computer (Segoe UI, Arial,
  Calibri, Cambria, Candara, Constantia, Corbel, Georgia, Palatino Linotype, Book Antiqua, Times New Roman, Tahoma, Trebuchet MS, Verdana, Courier New, Consolas, Comic Sans MS). An EPUB is
  set to the screen of its reader and in the reader's own font, so these four are greyed out for it. **Pictures** says how many pixels a photo keeps: small files (1600 px on the long side,
  JPEG quality 80), good (2400 px, 87) or best (3600 px, 93, which is A4 at 300 dpi); a smaller photo is never enlarged.
- **Save in** (the folder of the photos until you change it) and **File name** (`photobook_<date>_<time>.pdf`, `.epub` or `.docx`; the extension follows **Make**). **Make the book** asks before it writes
  over a file that is there. A bar and the status line say how far it is (preparing the photos, then writing the file); **Cancel** stops it and leaves no half-written file. **Open** shows the
  book in the program Windows has for it.

**What the book looks like.** A PDF has a page for each photo: the text above, the photo as large as the page leaves room for after the texts (at least 30 % of the height of the page), the text
below, the whole in the middle of the page. A text that is too long for that goes on to more pages (the photo is then at most 60 % of a page). The letters are embedded, so any reader shows
Ukrainian (and every other script the font has) and can search and copy it; the photos are put in as the JPEG files they were made into, not squeezed again. An EPUB (version 3) has a page of XHTML
for each photo, which starts a new page in a reader, a contents list (by the first words written above each photo, or *Photo 3*), the language of the program as the language of the book, and the
first photo as its cover picture. A **DOCX** is a Word document (Word, LibreOffice and other word processors open it) with a section for each photo, so a page has the shape of its photo as in a PDF: the texts are Word text you can go on editing
(bold, italic, underline, strike-through, size, colour, alignment, indents, tab stops, and the pictures that stand in the text), the photo is the JPEG it was made into, and the title page, the page numbers in the foot, the paper, the margins and the font are the ones you picked. Word sets the
lines itself, so how much room a photo gets on a page that also has text is an estimate (a long text moves the photo to the next page, as in a PDF): **look at the pages in Word**. In all three, the photos are turned upright (the Exif orientation is applied, since the formats have none to say how to turn them) and the camera's own notes
(Exif, GPS, thumbnail) are **not** carried into the book.

**What is kept.** The order, which photos are left out, how each is turned, every text, and every value of the window are written to `photo-liker-book.json` in the folder of the photos (the paths relative to the folder,
as `photo-liker-video.json` does) when you switch to another source, when you close the window, when you make the book, and 15 seconds after the last change. The next time the folder is made into a book
it comes back as you left it: photos that are new to the folder go to the end (in the sort order), photos that are gone are dropped with their texts. The window with nothing changed writes nothing.

- The pictures are made in a temporary folder (`%TEMP%\PhotoLikerBook_...`) several at a time and it is gone when the book is made or stopped. A photo that cannot be read is left out of the
  book and named at the end; the rest is made.
- The library is its own project, `PhotoLiker.PhotoBook` (the RTF reader and writer, with pictures, indents and tab stops, the setting of text in lines, the PDF and EPUB writers, the order and the file kept with the folder); the thumbnails,
  the Rich Text Box and the window are in `PhotoLikerUI`, and turning a photo into the JPEG of a book (`BookPictures`) is in `PhotoLiker.Imaging`. The PDF is written with [PDFsharp](https://docs.pdfsharp.net/)
  (MIT); it finds only a few of the fonts of Windows by itself, so the program has its own resolver that reads the fonts of the Windows registry (TrueType and OpenType files; a collection of fonts
  in one file, `.ttc`, is not read).

#### Trace bitmap

The **Trace bitmap** button (an orange tile with a few pixels turning into a smooth white curve with a node at each end; after **Make a book**; **Video to GIF** comes after it) turns the
photo that is shown into a **vector drawing**, shapes made of lines and curves instead of pixels, and saves it as an **SVG** or a **DXF** file of the size in millimetres you give. It is for
logos and pictures that have to be cut, engraved, plotted or drawn over in a CAD or drawing program. The scans and the options are those of the **Trace Bitmap** window of
[Inkscape](https://inkscape.org/), so a setting means what you know from there; the window follows the dark theme of the program. A video cannot be traced; the file of the photo is traced,
not what a Colorize or Refocus bar shows.

![The Trace Bitmap window](docs/images/49-trace-bitmap.png)

- **Numbers and sliders.** Every number of the scans and of the options has a **slider** beside it, and the two always show the same value: drag the slider, or type or step the number. The slider of
  **Suppress speckles** ends at 100 although the number goes on to 1000 (a number beyond the end keeps its value and the slider waits at its end). A slider is greyed with its number when the scan or the
  tick does not use it.
- **Single scan** makes one black shape or line drawing. **Brightness cutoff** traces what is darker than the number (0 is black, 1 is white; 0.450). **Edge detection** traces the edges of the
  picture as lines (a Canny detector: the number is how strong an edge must be to start a line, the lower the more lines; 0.650). **Color quantization** reduces the picture to that many colours (8) and
  draws the lines where the colours meet. **Invert image** traces what is light instead of what is dark.
- **Multiple scans** make a shape of its own colour for each scan. **Brightness steps** cuts the picture at that many evenly spaced brightnesses (gray shapes), **Colors** reduces it to that many
  colours (a shape in each of the colours it found) and **Grays** cuts it into that many shades of gray (8 each; 2 to 64). **Smooth** blurs the picture a little first, so that the noise of a photo
  does not become thousands of tiny shapes. **Stack scans** makes each shape cover everything that is darker as well, so there are no gaps between shapes (good for filling; off, each shape is only its own band,
  good for outlines). **Remove background** leaves out the bottom shape, the lightest, which is the paper.
- **Options.** **Suppress speckles** leaves out shapes of that many pixels or fewer and fills holes of that size (2). **Smooth corners** rounds the corners that are not sharp enough: 0 keeps every corner,
  1.00 is the usual value, over 1.3 rounds every one; switched off, the drawing is straight lines only. **Optimize paths** uses fewer curves as long as they stay within that many pixels of the outline (0.20);
  a bigger number gives fewer nodes and a rougher drawing.
- **Drawing.** **Trace at** is the longest side, in pixels, of the picture that is traced (600 to 4000; a bigger photo is made smaller first, a smaller one is not enlarged): more pixels, more detail and more nodes.
  **Width** and **Height** are the size of the drawing in **millimetres**, 100 mm on the long side at first, in the proportions of the photo. The **chain** button between them keeps the proportions (on at first):
  change one side and the other follows; switch it off and the sides are independent, so the drawing can be stretched. **File format** is **SVG** or **DXF**; for a DXF, **DXF curve accuracy** says how far, in
  millimetres, the straight pieces a curve is cut into may be from it (0.020).
- **The preview** shows the trace on a white sheet; **Photo** switches to the photo, in the same place and at the same size, so that you can see what the trace changed. The mouse wheel zooms where the pointer is,
  a drag moves the picture, a double click fits it into the window again. **Update** traces again with the settings that are in the window (the status line says when they changed since the last trace); with **Live
  preview** on, it traces again a moment after each change. **Save...** asks for a name (the photo's name with `.svg` or `.dxf`, in the folder of the photo); if the settings changed since the last trace it is traced
  again first, so the file is always the trace of what the window says. A name that ends in `.svg` or `.dxf` decides the format, whatever **File format** says.

**What the files are.** An **SVG** has the size in millimetres (`width="160mm" height="100mm"`) and a view box of the same numbers, so Inkscape, a laser or plotter program and a CAD program that reads SVG all get the
size you asked for. Each colour is one `<path>` filled by the even-odd rule (holes are holes), without a stroke, the lightest at the bottom. A **DXF** is the plain R12 form every CAD program reads, in millimetres
(`$INSUNITS` 4): every outline is a closed `POLYLINE`, a hole is just another outline inside it, and each colour has a layer of its own named `TRACE_<number>_<RRGGBB>` (with the nearest AutoCAD colour; R12 has no true
colours). A DXF has no curves, so each curve is cut into short straight pieces; and the drawing is turned over (a picture's y goes down, a drawing's up) so that it looks the way the picture does.

**What is kept.** The scan, the options, **Trace at**, the longest side in millimetres (so the next photo comes out at the size you last used), the format, the accuracy, the chain and **Live preview** are
written to `trace-bitmap.json` in the data folder of the program (`%LocalAppData%\PhotoLiker`) when the window closes.

- The tracer is the program's own, not Potrace (which Inkscape uses, and which is GPL, while this program is MIT): the picture is cut into black and white, the outlines of the black are followed along the edges
  of the pixels, and each outline is fitted with straight lines and cubic Bezier curves (Schneider's algorithm). The settings mean the same as in Inkscape and the shapes look alike, but the nodes are not the same
  ones. **Color quantization** of a single scan draws the lines where the reduced colours meet. A trace takes about half a second at 1200 pixels in any mode on a computer with no graphics chip, and the window
  never waits for it: **Update** stops a trace that is still going and starts the new one.
- The library is its own project, `PhotoLiker.TraceBitmap` (the cutting into scans, the following of the outlines, the fitting of curves, the SVG and DXF writers, the settings file); it has no window and
  depends on no other project but `PhotoLiker.Shared` (the plumbing every library has in common). The photo is read upright and at the size of **Trace at** by `PhotoLiker.Imaging`; the window, the preview and the toolbar button are in `PhotoLikerUI`.

#### Video to GIF

The **Video to GIF** button (a violet tile with a play triangle and an arrow that goes round; after **Trace bitmap**; **Telegram sticker** comes after it) makes an **animated GIF** of a part of a
video. A GIF plays by itself wherever a picture can be shown (a README on GitHub, a chat, a web page) and a video file cannot, so a few seconds of a screen recording, for instance the video made with
[Generate Video](#generate-video), can be pasted as it is. The GIF is made by the ffmpeg that comes with the program; nothing else has to be installed. When the video is shown in the window the button
opens the window for it, otherwise it asks which video first (**Browse...** picks another at any time). The window follows the dark theme of the program.

![The Video to GIF window](docs/images/50-video-to-gif.png)

- **Frames to use.** All of the video unless you change it. **First frame** and **Last frame** each have a slider and a number (frames are counted from 1) with the time of that frame, and the pictures of
  the two frames are shown under them, so you see where the GIF starts and where it ends (a picture is read a moment after the slider stops). The first frame cannot pass the last one, nor the last go
  before the first; **All frames** puts both back.
- **The GIF.** **Take a frame every** (seconds, a decimal number from 0.02 to 60, 0.1 at first: 0.1 is ten frames for every second of the video, 0.04 is every frame of a video of 25 frames a second, 2.5 is a frame every two and a half seconds, for a GIF of slides) and **Each frame plays** (how long each frame of the GIF is shown, the same range: this is the **speed of the GIF**; frames taken every 0.5 seconds and played for 0.1 make a GIF five times as fast as the video, every frame of the video played for 0.1 makes it slower; a GIF counts hundredths of a second and cannot go faster than 0.02). While **As fast as the video** is ticked, as it is at first, the second box is greyed and the same as the first, so the GIF plays at the speed of the video. **Width** in pixels (16 to 4096, 640 at first; the height follows, and a video that is narrower is not made wider)
  or **Original size**, **Colors** (2 to 256), **Dithering** (**Sierra**, the smoothest, at first; **Bayer** is small and steady; **None** is the smallest and shows bands in gradients) and **Repeat**
  (**Forever**, or **Once**: it stays on its last frame). Under the settings the window says what the GIF will be before it is made: its frames, size and how long it plays (the frames times the time each plays), and when that is not the speed of the video, how many times as fast it is.
- **Make GIF...** asks for a name (the name of the video with `.gif`, in the folder of the video) and makes the GIF. The bar has two parts: first the best colours for the frames are found (ffmpeg reads
  the whole part once and says nothing until it has, so the bar only moves), then the frames are drawn with a percentage. **Stop** stops it and leaves nothing behind; a GIF that was there before stays
  until the new one is whole. The GIF is then shown, playing, beside the two frames, and the status line says what was made, read back from the file (`21 frames, 480 x 270 pixels, 602 KB`).
- **What is kept.** The values of the window, but not the frames (they belong to one video), are written to `video-to-gif.json` in the data folder of the program (`%LocalAppData%\PhotoLiker`) when the
  window closes.

**For a README.** GitHub shows a picture about 800 pixels wide at the most, so 480 to 640 pixels, a frame every 0.08 to 0.12 seconds and a few seconds make a GIF of a megabyte or two (a drawn harbour scene of 4
seconds with a frame every 0.08 seconds and 480 pixels came to 1.2 MB). If a GIF is too big, each of these makes it smaller: a shorter part, a longer time between frames, a narrower width, fewer colours, no dithering.

- **How it is made.** ffmpeg runs twice, as its own guide for good GIFs says: the first run finds the best palette for the frames that are used (a GIF has one palette, so one fitted to the frames looks far
  better than the default one), the second draws the frames with it (`diff_mode=rectangle` keeps what did not change from one frame to the next out of the file, which is most of a screen recording). The
  frames are taken the time of **Take a frame every** apart, the first at the start of the part (a part of 5 seconds with a frame every 2 seconds has 3 frames, at 0, 2 and 4 seconds), and scaled with the Lanczos filter; when **Each frame plays** is another time, the frames are given new times (`setpts`, in milliseconds: the GIF muxer writes the distance between two frames as the time the first is shown, and `-fps_mode passthrough` keeps ffmpeg from dropping frames that are closer together than they were taken) and `-final_delay` says how long the last one stays; a video that is shown turned (a phone held upright) is made as it is seen; the sound is left out.
- The library is its own project, `PhotoLiker.VideoToGif` (the settings, the plan of what the GIF will be, the two ffmpeg runs with progress and stopping, and a reader of the blocks of a GIF file that tells what
  was made); it has no window and depends on no other project but `PhotoLiker.Shared` (the plumbing every library has in common, and the ffmpeg process among it). The window, the pictures of the frames (read by `PhotoLiker.Video`) and the toolbar button are in `PhotoLikerUI`.

#### Telegram sticker

The **Telegram sticker** button (a blue face on a white die-cut sticker with a peeling corner; after **Video to GIF**; **Draw** comes after it) turns the photo that is shown into a
**sticker for Telegram**: the subject of the photo is cut out, given the white outline and the soft shadow that stickers have, and saved as a picture with a see-through background that is exactly
512 pixels on its longer side, in the file Telegram takes (**WebP**, which is what Telegram's own stickers are, or **PNG**; 512 KB at most). The subject is found by a model that runs on this
computer, so the photo goes nowhere. A video cannot be made into a sticker. The window follows the dark theme of the program.

![The Telegram Sticker window](docs/images/51-telegram-sticker.png)

(The picture in the window is a drawing made for this manual, not a photo.)

- **The two pictures.** On the left the photo, with what is cut away darkened and the cut line drawn in pink; on the right the sticker, on a checkerboard, a dark chat or a light chat (**Show on**: it is
  only the view, the file has no background). Under them the window says what the file is, read from the file itself (`454 x 512 pixels, 27 KB, WebP: fits what Telegram takes.`), in red when it is over the limit.
- **Subject.** **Find the subject (AI)** lets the model look at the photo; **The whole picture** makes no cutout and gives the photo itself, with rounded corners, and needs no model. **Sensitivity**
  (1 to 99, 50 at first) is how much of what the model is unsure of is kept: higher keeps more of the subject and of the background next to it, lower cuts closer. **Drop small parts** (percent of the
  biggest part, 10 at first) removes the patches the model found in the background; 0 keeps every part, 100 only the biggest. **Follow edges** (0 to 100, 40 at first) pulls the cut line to the nearest
  edge that is in the photo, because the model's own mask is soft; 0 leaves it as the model drew it. **Move the edge** (-10 to 10 pixels of the sticker) takes a fringe of the old background off, or keeps
  what was cut too closely. Small holes in the subject (gaps that are not a fraction of a percent of it) are filled by themselves.
- **Outline and shadow.** The **outline** is the border all round the subject that die-cut stickers have: white and 8 pixels wide at first (0 to 40; the colour is picked in the colour window of Windows).
  It runs round fingers and hair as one smooth line, as a blade that cuts a sticker out would leave it: notches narrower than the outline are filled. The **shadow** is a soft shade under the sticker, so that
  it shows on a light chat as well. The sizes are in pixels of the sticker, so an outline of 8 is the same fraction of every sticker.
- **File.** **WebP** (at first; **Quality** 1 to 100, 85 at first) is a fifth of the size of a PNG and what Telegram's own stickers are. When a WebP comes out over 512 KB it is written again, ten points
  of quality lower each time, until it fits. A **PNG** has no quality and is not made smaller: for a busy photo it can be over 512 KB, and the window says so in red; pick WebP then. The size line is
  worked out from the file that would be saved, and the file that is saved is exactly that one.
- **Save sticker...** asks for a name (the name of the photo with `-sticker`, in its folder). The extension decides the kind of file (`.webp` or `.png`); a name with none takes the kind picked in the list.
  The file is written under another name and moved into place when it is whole, so one that was there stays until the new one is complete. The status line says where it went, and says so when the
  file is over what Telegram allows.
- **Adding it to Telegram.** Send the file to the `@Stickers` bot of Telegram, start a pack with `/newpack`, give it a name, send the sticker (as a file, so that it is not shrunk) and answer with an
  emoji for it; `/publish` finishes the pack. Telegram's own guide (core.telegram.org/stickers) has the rest.
- **The model.** IS-Net "general use" (Apache 2.0, the DIS project of Xuebin Qin and others; ONNX export by the rembg project), `isnet-general-use.onnx`, 179 MB, downloaded the first time a
  sticker is made, after asking (what it is, how big, where it comes from), from a release of the rembg repository on GitHub at a fixed tag and checked against its SHA-256; it is kept in the models
  folder with the others (`%LocalAppData%\PhotoLiker\models`). If you say no, the whole picture is the sticker and the window says why; picking **Find the subject** again asks again. It looks at the photo
  made 1024 by 1024 and takes about two seconds and a gigabyte of memory on a processor of 12 cores, which it gives back at once. U2-Net, which it grew out of, takes a third of the time but leaves the shadow
  of a car on the road in the cutout, so it was not chosen. A photo with no subject (a fountain, a wall) gives an empty cutout, and the window says nothing was found.
- **What is kept.** The values of the window are written to `telegram-sticker.json` in the data folder of the program (`%LocalAppData%\PhotoLiker`) when the window closes.
- **How it is made.** The photo is read upright, at most 1600 pixels on its longer side, so a subject that is a small part of a large photo is enlarged beyond its own pixels (crop the photo first
  if that shows). The model's map is enlarged to the photo, pulled to the photo's edges with a guided filter, cut at the sensitivity, cleaned (parts that are small beside the biggest dropped with
  their fringe, small holes filled), and the sticker is made from the photo cut to the subject and scaled so that its longer side is exactly 512 with room round it for the outline and the shadow. The
  outline is the points that are within its width of the subject, found with an exact distance transform (round in every direction, not square), grown a little more and taken in again by the same
  little so that the notches close; the shadow is the shape moved 3 pixels down and blurred. The WebP is written by the ffmpeg that comes with the program (libwebp, lossy, the alpha kept exactly);
  the PNG is written by the library itself, each row with the filter that makes it smallest.
- The library is its own project, `PhotoLiker.Stickers` (the settings, the model wrapper, the cutout, the renderer, the PNG writer, the WebP run and a reader that tells what a sticker file is and what
  Telegram would say of it); it has no window and depends on no other project but `PhotoLiker.Shared` and `PhotoLiker.Onnx` (how a model is opened). The window, the two panes and the toolbar button are in `PhotoLikerUI`; the model is listed with the other
  models of the effects in `PhotoLiker.Effects`.

#### Draw

The **Draw** button (a pencil that has just drawn a red curve; after **Telegram sticker**, before **Scan manuscripts**) or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd> opens a window to
**draw on the photo that is shown**, write text on it, crop it and **scan the text in it**, the way the editor of the Windows Snipping Tool works. The window opens around the photo (as large as the
screen allows) and shows it as large as the window lets it be, never larger than it is; it follows the dark theme of the program. A video cannot be drawn on. The **Make a book** window opens the same
window for any of its photos: with its **Draw** button (next to the two turn buttons), or with a **double-click** on a thumbnail.

![The Draw window](docs/images/52-drawing.png)

(The picture in the window is a drawing made for this documentation, not a photo.)

- **The tools.** **Pen** (draw freely: press, drag, let go), **Highlighter** (a wider stroke that lets the photo show through; where it crosses itself it is no darker than elsewhere), **Line** (straight, from
  where the button goes down to where it goes up), **Text** and **Crop**. The eight colours on the bar and **More...** (the colour window of Windows) are the colour of the pen, the highlighter, the line and
  the text. **Width** is how thick the line is **as it looks on the screen** (1 to 60 pixels): on a large photo that is shown smaller the stroke is made in the pixels of the photo, so it looks the same.
  With the Text tool the same slider is the **Size** of the letters (8 to 160).
- **Text.** Click where the text goes and type; it may have several lines. <kbd>Ctrl</kbd>+<kbd>Enter</kbd>, a click elsewhere on the photo, or picking another tool puts it on the photo; <kbd>Esc</kbd> throws it
  away. The letters are Segoe UI, drawn with smooth edges.
- **Crop.** The frame is the whole photo at first. Drag a new frame over the part to keep, move the frame by its inside, change it by its edges and corners. **Keep this part** (<kbd>Enter</kbd>) cuts the photo to the
  frame (it is no smaller than 8 pixels); **Cancel** (<kbd>Esc</kbd>) forgets the frame. What is drawn after a crop is in the pixels of the cropped photo.
- **Rotate left** and **Rotate right** (the two round arrows after Redo; <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>+</kbd>, as in the main window) turn the picture a quarter. A turn is a step like any other: it can be taken back, and what is
  drawn after it is on the turned picture. Nothing is written until **Save**. A photo that is stored on its side (no turn in its Exif, as with some cameras and scanners) is put right this way.
- **Undo and Redo** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>, <kbd>Ctrl</kbd>+<kbd>Y</kbd>) take back and bring back the steps, as many as there are. The photo is never changed while you work: what you do is a list of steps that is drawn over it
  again, so taking one back costs the drawing of the steps that stay, not a copy of the picture for each.
- **Scan text** finds the lines of text in the picture (or in the frame of the Crop tool, when there is one) and reads them: Ukrainian, Russian, Belarusian, Bulgarian and English. The lines are marked on the photo in
  blue (a line may be turned a little, as the text of a photograph often is) and the text is shown at the side in reading order, from the top, a row from the left. **Copy** puts the text on the clipboard (the part
  that is picked in it, or all); **Hide** puts the side away. While it reads, the window is busy (a bar runs at the bottom) and <kbd>Esc</kbd> stops it. It takes about two seconds for a picture of a megapixel on a processor
  of 12 cores. It does not read text that is upside down, reads letters that look alike with some mistakes (a Ukrainian *І* can come out as *И*, as in the picture below), and is poor with handwriting: look at what
  it found before you rely on it.

  ![Scan text: the lines that were found are marked, the text is at the side](docs/images/53-drawing-scan-text.png)

- **Save** writes the picture over the photo, in the format of the photo (JPEG at quality 95, PNG, BMP, GIF, TIFF; a photo in WebP or HEIC has no encoder in Windows, so the window says to use Save as). The
  **dates of the file** stay as they were, and so do the notes of the photo that Windows carries over: the date taken, the camera, the title, the author, the copyright (GPS and other notes are not carried). The
  file is written under another name first and moved into place, so a photo is whole or as it was. **A JPEG that was only turned** is not written again: the turn goes into its Exif (the orientation, one value), exactly as the
  Rotate buttons of the main window do it, so the picture is not coded a second time and **everything else stays as it is**: all of the Exif, the date taken, the dates of the file (the faces of the search index are turned with it, nothing is
  analyzed again). A photo that was drawn on or cropped as well, a photo that is not a JPEG, and a copy made with **Save as...** are written as pixels, with the turn in them. **Save as...** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>) asks for a name (the name of the photo with ` (edited)`, in its
  folder); the extension decides the format, and a name with none gets the format of the photo. Closing the window with changes that were not saved asks whether to save them.
- **What follows a Save over the photo.** (A photo that was only turned is the same picture: see above.) Its pixels, and so its size, are other now: the copies of it in the Liked and group folders (they carry the size and the date in their names) are renamed, the list and the
  picture on the screen show the new file, and the search index still knows the old picture, so **Update index** analyzes the photo again (the faces and the words of the search are those of the picture that was drawn on). A
  photo of more than 100 million pixels is not opened.
- **The models of Scan text.** PP-OCR of PaddleOCR (Baidu, Apache 2.0), exported to ONNX and run by ONNX Runtime on the processor; the photo goes nowhere. Two files in the models folder with the others
  (`%LocalAppData%\PhotoLiker\models`): `ppocr-v3-det.onnx` (3 MB, finds the lines) and `ppocr-v5-eslav-rec.onnx` (8 MB, reads a line; the East Slavic model, with its dictionary in the program). The first time
  you press **Scan text** the program asks once for both (what they are, how big, where they come from), downloads them from the Hugging Face repository `monkt/paddleocr-onnx` at a fixed revision and checks them against
  their SHA-256. If you say no, nothing is scanned and the status line says so; pressing the button asks again. The larger PP-OCRv5 model for finding lines (88 MB) was tried and not taken: four times as slow, and it
  cuts a line into its words.
- **How it works.** The finder looks at the picture made at most 1536 pixels on its longer side and gives a map of how likely each point is text; the points that are sure enough are joined into shapes, each shape
  becomes the smallest rectangle round it (turned as it must be) and is made larger by the distance the model leaves off. Each rectangle is straightened, cut out at 48 pixels high and read by the second model, whose
  answer for each slice of the line is turned into letters (CTC); a line it is less than 50 % sure of is dropped.
- **The library.** The drawing is its own project, `PhotoLiker.Drawing` (the strokes drawn with anti-aliasing and round ends, the notes, the crop frame, the steps with Undo and Redo, and the whole of Scan text), with
  no user interface and nothing of Windows; the window is `DrawingDialog` and `DrawingCanvas` in `PhotoLikerUI`.

#### Scan manuscripts

The **Scan manuscripts** button (a sheet of paper with lines of blue handwriting and a green check mark; after **Draw**; **Computer voice** comes after it) or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>M</kbd> opens a window
that **reads handwritten and printed pages into text** you can correct beside the photo, keeps your work with the folder so you can go on another day, and saves the text as a **PDF, an EPUB or a Word document**. It is made for
what a family has in notebooks and letters: digitizing them to read, search, print and keep. The pages are **all the photos that are loaded**, as the [Make a book](#make-a-book) window starts with them (videos and files that are not pictures are left out, and the photo that is shown is the page that is open); **Add pages...** takes more photos from files. The window follows the dark theme.

![The Scan manuscripts window in the dark theme: the pages on the left, the photo of a faded typewritten card with a box round each line and a blue-green outline round the sticker, the text at the right laid out like the page, with the sticker cut out and in it, and the AI button at the end of the buttons of the text](docs/images/54-manuscripts.png)

(The page in the picture was made for this documentation: a **faded typewritten card in English**, with a sticker drawn on it and a table of two columns, read as printed text, because English handwriting is not read well, see **How well it reads** below. The reader misread nine words (the orange boxes
are where it was least sure) and then **the AI button was pressed: it put seven right** (*learnisg*, *ot*, *tlowers*, *mun*, *Mosday*, *Toesday*, *Tharsday*) and left two (*saths*, *mosie*), as the status line says. The text at the right is laid out like the page: the heading and the first line of the paragraph are indented, the sticker is
cut out and stands between the paragraph and the table, and a tab separates the two columns of the table. See **Pictures on the pages** and **Fix the text with AI**.)

- **The pages** are in a list at the left, with a thumbnail, a number and a mark for where each stands: nothing (not scanned), a check mark (scanned, not changed) or a pencil (you changed it). **Add pages...**, **Remove** (it asks
  first when the page has text; the photo file is not touched) and the two arrows (move the page up or down) arrange them. A photo you **Remove** stays out when you open the window again, until **Add pages...** brings it back; a photo that is new in the folder joins the pages. A folder of more than 1,000 photos
  gives its first 1,000 as pages (it is a folder of photos, not of a manuscript), and the status line says so. **The window opens at once, however many photos there are**: the thumbnails are read in the background, and only for the pages you can see (the others when you scroll to them). A window you only looked at leaves nothing in the folder.
- **Photos from.** The box over the list of pages, as in [Make a book](#make-a-book), says where the pages come from: **Current** (the photos that are loaded; picked when the window opens), **Liked** (the liked photos) or one of the **groups**,
  each with its number of photos (counted one folder after the other in the background, so the window still opens at once). **Each place has a manuscript of its own, kept in its own folder** (`photo-liker-manuscript.json` there): picking another place saves the one
  that is open and opens that of the other, with its pages, its texts, its title and the settings of the window; the photos that are new in the folder are added as pages, in the order of their names, and a photo taken out stays out of that place only. A place you only looked
  at writes nothing in its folder. The box is off while a scan or a turn works (a pick made then is put back), and **Add pages...** still adds any photo to the manuscript that is open.
- **Writing and Language.** **Handwriting**, **Printed text** or **AI service** (see below), and the language: **Ukrainian**, **Russian**, **English** or **Multilanguage** (a page with Ukrainian, Russian and English together, such as a vocabulary table). For handwriting there are two models: the Russian
  one for Russian, the Ukrainian one for all the others (it knows the Latin letters too, but it was not trained on English handwriting, so English and mixed pages read worse than Ukrainian ones); **English** holds the reader to the Latin letters, **Multilanguage** to none. For printed
  text the language also keeps the reader from the letters that language does not have (no *ы* in Ukrainian text, no *і* in Russian, no Cyrillic in English), and a Latin *o*, *a* or *i* among Cyrillic letters is put right. **The kind of writing and the language each page was scanned in are
  kept with the page, and are picked again in the two boxes when you open it** (a page that was not scanned leaves the boxes as they are: they are what the next scan of it will use).
- **Scan page** reads the page that is open: the lines are found, each is read, and the text goes to the box at the right **laid out like the page**. A line that starts further in than the others (the first line of a paragraph, a heading) is **indented** as far as it is on the page;
  lines side by side on one row (the columns of a table, a word and its translation) are one line of the text with **a tab** between them, and the tab stops are where the columns are; **a blank line is put where the page has more room than usual** between two lines (a new
  paragraph, a greeting, a signature). A box is drawn round each line on the photo, **green where the reader is sure, orange where it is not, red where it hardly is**: look at the orange and red ones first. If the page has text you wrote
  or changed, it asks before replacing it. **Scan all pages** reads, one after the other, every page that has no text yet (it leaves the others as they are); **Rescan all pages** reads every page again, also those that have text, with the kind of writing and the language that are picked now: use it after you change them (it asks first, and says how many pages have text that you wrote or changed, which is replaced too); **Stop** ends it after the line that is being read.
- **The photo and the text side by side.** The wheel of the mouse zooms the photo, dragging moves it, a double-click fits it to the window. **A click on a box selects its row in the text**, and the caret in a row of the text selects its box
  on the photo (the first of the row, when the row is a table row), as long as the text has one line for each row of the photo (a picture and a blank line are no row; after you join or split lines they are no longer paired). **Show lines** turns the boxes on and off.
- **The text** is a Rich Text Box with the tools of the [Make a book](#make-a-book) window (bold, italic, underline, strike-through, size, colour, alignment, bulleted and numbered lists, and the **¶** button that shows the spaces, the tabs and the ends of lines; **T✕** takes the formatting off, the indents and the list too). **Undo** and **Redo** (the two arrows at the start of the
  buttons, which the descriptions of the Make a book window have too; <kbd>Ctrl</kbd>+<kbd>Z</kbd> and <kbd>Ctrl</kbd>+<kbd>Y</kbd>) take back and bring again what was typed or done with the buttons, and **Join lines**, and every change of the AI button, are one step each.
  What the window puts in the box (the text of the page that is opened, what a scan read, the text of another place) is not a step: Undo never goes back into the text of another page. **Join lines** joins the lines of a paragraph into one (a line break between two lines
  becomes a space, a blank line stays, a word split by a hyphen at the end of a line is joined), for the selected text or, with nothing selected, for all of it; the look of the text stays (a joined paragraph keeps the indent of its first line).
- **Fix the text with AI.** The button with the stars at the right end of the buttons of the text corrects what the scan misread, with **a language model that runs on your computer** (Qwen2.5 1.5B Instruct, Apache 2.0; nothing leaves your computer).
  It works on the **selected text**, or on the whole page when nothing is selected, a paragraph at a time, with its progress in the status line (**Stop** ends it and changes nothing). The first press asks once to download the model (1.8 GB, and its list of words, 7 MB);
  the model is read from the disk for the work and let go of when it is done. **What the model answers is not taken as the text.** Its words are laid against the words of the text, and only a word that it put in the place of a word that is much like it (no more than two fifths
  of the letters changed: the way a scan misreads) is taken, with the marks round it; a word it added or lost, the lines, the tabs, the indents, the pictures and the numbers stay as they were, and a corrected word has the look of its first letter. **One <kbd>Ctrl</kbd>+<kbd>Z</kbd> takes all the changes back.**
  How well it works, tried on made-up text with the slips of a scan: on the card of the picture above it put right seven of the nine words the reader got wrong; in **English and Russian** sentences with such slips it puts nearly all right (*lbrary* becomes *library*, *гриоов* becomes *грибов*, *Wensday* in a table of days becomes *Wednesday*, a missing comma is put);
  **in Ukrainian it is less sure** (a small model: it mends *недилю* and *дистала*, but a word that is misread beyond recognition may get another wrong word, which the limit on the change keeps from being a very wrong one). It cannot guess what the scan lost altogether (*saths* stayed *saths*), so read what it did against the photo. It runs at about 6 tokens a second on a processor of 12 cores (a word of English is about a token, a word of Ukrainian two or three): a page of 100 Ukrainian words takes about a minute. Qwen2.5 3B knows Ukrainian better
  but is not under a free licence, and Gemma 3 1B (half the size) was no better on Ukrainian and added remarks of its own, so the 1.5B model of Qwen is the one used.
- **ChatGPT, Gemini or Claude instead of that model.** The **AI** box in the row above the text (by the AI button) says which AI the AI button uses: **This computer** (the model above), or **an AI service you gave a key for**.
  **AI services...** opens the window of the keys: a box each for **OpenAI (ChatGPT)**, **Google Gemini** and **Anthropic Claude**, with the **key** (hidden until you tick **Show**; **Get a key** opens the page where the service makes one) and the **model** to ask.
  **Check key** asks the service for its list of models: it costs nothing, says whether the key is accepted and fills the list of the model box (the services rename their models every few months, so the one a box starts with is only a start, and any name can be typed).
  **OK** keeps the keys; a service with no key is not in the AI box, and the first key you give is picked for you. **A key is kept on this computer, in `ai-services.json` of the data folder of the program (`%LocalAppData%\PhotoLiker`), encrypted with Windows data protection for your Windows account**
  (the file is of no use on another account or another computer; a program that runs as you could still ask Windows for it, as it could for the passwords of your browser), **and it goes only to its own service, in a header and never in an address**, and is never in a message of the program.
  **What the AI button sends to the service is the text of the page, a paragraph at a time (never the photo)**, with the same instructions and examples the model on your computer is given, so what the company does with it is in its terms and in your plan (some free plans use what they get to improve their models):
  for what is private keep **This computer**. **The answer is taken as the model's is**, word by word, so a service that explains itself or rewrites a sentence changes nothing it should not, and **one <kbd>Ctrl</kbd>+<kbd>Z</kbd> takes it back**. Nothing is downloaded for a service.
  A busy service (a limit of requests, a server that is down) is asked again twice, after the wait it asks for; a key that is not accepted, a limit that is reached, a refusal, an answer that was cut off or no connection is shown in the status line with the words of the service, and the text stays.
  The model a box starts with is only a start (`AiVendors.DefaultModel`: the names change faster than the program): **Check key** gives the real list. The Claude requests are of the Messages API version `2026-10-21`, which takes no `temperature`, `top_p` or `top_k`, so none is sent.
  The code is in `PhotoLiker.Manuscripts/Cloud` (no window: `CloudChat` asks, `CloudCorrector` corrects, `CloudReader` reads a photo, `AiServiceSettings` keeps the keys) and `AiServicesDialog` in `PhotoLikerUI`; the tests use a stand-in for the Internet, so none of them calls a service.
- **An AI service that reads the photo.** The third kind of the **Writing** box, **AI service**, sends the photo of the page to the AI service that is picked in the AI box (ChatGPT, Gemini or Claude) and puts the text it writes back into the page. A service that can see reads
  handwriting and print in any of the languages, far better than the models of this computer can (cursive, a table of words and their translations, English handwriting, which no model of this computer reads). **The photo leaves your computer**, so the window asks the first time for each
  service (once while it is open; a no is asked again); it is sent as a JPEG of at most 2,000 pixels on a side, upright, and the instructions tell the service to write exactly what is on the page (the spelling as it is, a line to a line, a blank line where the page has more room, a tab
  between columns, `[?]` for a word it cannot read) and nothing else. **A page read this way has no boxes on the photo** (a service says what is written, not where), unless you turn on **Lines on the photo** (see below); the pictures of the page are still looked for,
  and are put between the lines by their height on the page (the lines are taken to be spread evenly over it when there are no boxes). **Scan page** and **Scan all pages** work as they do for the other kinds (a page that has text asks before it is replaced; **Stop** ends it); a service that fails (a key that is not accepted, a limit,
  a model that cannot see) ends the scan with its words in the status line, and the pages that were read stay read. A page is one request with one image: what it costs is in your plan. The kind each page was read in is kept with the page.
- **Lines on the photo.** The check box next to the AI box (kept with the manuscript; off until you turn it on; on only while an AI service is picked and the Writing box says **AI service**) gives the pages that an AI service reads **boxes on the photo** and the pairing of boxes
  and lines of the text that the other two kinds have: a click on a box selects its line in the text, and the caret in a line selects its box. A service cannot say where a line is (asked to, it gave boxes that were squeezed into the top half of a page and a line off at the bottom), so
  **the lines are found on this computer first**: the model that finds the lines (3 MB, asked for and downloaded once) puts a numbered red box round each, the service is sent that photo and writes **what is in each box**, and the text of a box goes where its box is. The boxes are exact, and the
  text is the service's, so the page is laid out like a scan (rows, tabs between columns, indents, blank lines). It costs about what the plain reading costs (the same one request for a page; the photo has the boxes on it and the answer has the numbers). **What the finder gets wrong, the page gets wrong**:
  it also puts a box on a ruled line or a stain (the service leaves it empty), it may cut a line into pieces on squared paper (each piece is read, and the pieces are put in one row again), and a line it misses is not read at all, so **look at the boxes, and at the text of a page that has few**. A box is
  **green**, or **orange** where the service marked a word of the line with `[?]`. When no line is found on a page, or the answer cannot be used box by box (the service wrote plain text, or numbers that are not on the photo), the page is read as a whole and has no boxes, and the status line says so.
- **Use context of previous pages.** The check box next to the AI box (kept with the manuscript; off until you turn it on) gives an AI service **the end of the text of the pages before the one that is corrected or read**: up to 3 pages and 3,000 characters, the nearest page last, and only pages that
  are in the book and have text, to go by (the names of the people and places of this manuscript, the words the writer uses, the way things are spelled). It goes with the **AI button** (in the instructions of every piece of the text) and with an **AI service** reading a photo (with the photo), and the service is told not to correct it,
  repeat it or write it again. **That text is sent to the service too.** It is for a service: the model on this computer is not given it, and the box is off while that model is picked.
- **Your work is kept.** Everything (the pages and their order, what was read, what you typed and how it looks, the boxes, the kind of writing, the language, the title and the author) is written to **`photo-liker-manuscript.json` in the folder** of
  the photos, a second and a half after the last change and when the window closes, under another name first and moved into place. The paths in it are relative to the folder, so the folder can be moved. Open the window again, in the same
  folder, and it is all there.
- **Rotate left and right** (the two round arrows; <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>+</kbd>) **turn the photo in its file**, so the page is upright for the scan and for everything else: a JPEG by its Exif orientation (nothing is coded again; the Exif and
  the date taken are kept, the date taken and both dates of the file become one moment, as for the Rotate buttons of the main window), another photo (PNG, BMP, GIF, TIFF) by its pixels, with its notes and the dates of its file. The boxes of the lines turn with the photo, so the
  page does not need a new scan. The list, the copies of the photo in the Liked and group folders and the screen follow, as they do for a photo that **Draw** wrote over.
- **Pictures on the pages.** A page can have a picture on it: a sticker, a drawing, a pasted photo, a stamp (a postcard with a flower, say). **Find pictures** looks for them on the page that is open, the way the [Telegram stickers](#telegram-sticker) are cut out: the model draws a contour round
  what stands out on a photo. On a page of writing that is the writing, so the lines of text are found first and **painted over with the colour of the paper round each**, and the model then sees a sheet with nothing on it but the pictures. What it draws a contour round is judged by its shape: a picture is a solid blob (it fills at
  least 60 % of its convex hull and 45 % of its rectangle, and is between 1.5 and 60 % of the page); what is left of handwriting or of the squares of the paper is thin and ragged, and is not taken for one. **Each picture is cut out of the photo along its outline** (what is outside it is see-through, in the text box, in a PDF and in an EPUB)
  **and put into the text, between the rows where it is on the page**: before the first row when it is above it, after the last when it is below, between two rows when it is between them, at the left, in the middle or at the right as it was, as wide as it was on the page (at least a seventh of the text). **A picture is part of the text**: delete it, or cut it and paste it
  somewhere else, as you would a word, and the book has it where it stands. Finding the pictures again puts them in again (the pictures that were in the text are replaced). The outline of each picture is shown on the photo in **blue-green** (**Show lines** turns it off with the boxes), kept with the page, and turns with the photo. **Find pictures when scanning**
  (the box under the text; on unless you turn it off) makes **Scan page** and **Scan all pages** look for the pictures too. The first time the models are asked for (the model of the stickers is 179 MB, and is the same file as the Telegram sticker button uses); when you say no the scan goes on with the text only, and the window does not ask
  again until you press **Find pictures**. A picture is kept in the text at up to 1,000 pixels on its long side, so the file of the work grows by a few hundred kilobytes for each. Pictures in colour and solid are found; a pencil sketch among pencil writing looks too much like writing and is not. Tried on ten photos of a family's notebooks, postcards and a vocabulary table:
  it found the sticker on the two photos of a postcard, cut out cleanly along the rim of the sticker, and nothing on the eight pages of writing (about two seconds a page).
- **Save as PDF, EPUB or DOCX...** makes the book: a file dialog asks for the name, and the extension decides the format (a **DOCX** is a Word document, see **Make a book** above: the text is Word text you can go on editing). The **title** and the **author** are on the first page (the title starts as the name of the folder); the language of the book is the one most of its pages were scanned in (an EPUB says it as `ua`, `ru` or `en`, and `mul` when the pages are in more than one language).
  **Photo of each page above its text** puts the photo of the page in the book, above its text (a page with no text is only its photo); without it the book is only the text (with the pictures that are in it, see above), and the pages that have none (no text and no picture) are left out. **Cut each page out of its photo**
  finds the sheet in the photo with the model of the [Telegram sticker](#telegram-sticker) (IS-Net: the model, 179 MB, is downloaded once, if you have not used it for a sticker), takes the desk away and straightens the sheet, so the book shows each page upright and
  filling its page. It takes about two seconds a photo. A photo in which the model cannot find a sheet that looks like one (a sheet that fills the photo, a page with nothing but the writing to go by) stays as it was photographed, and the status line says how many did not
  get cut. **Look at the pages of the book that was made**: the sheet is found from the model's idea of the page, and a page with an odd shape can come out cut short.
- **Page as photo.** The button after the arrows that move a page (the page that is open; pressed again it puts the page back) puts **that page in the book as its photo: the whole photo as it is** in its file, not cut out or straightened (the cutting above leaves it alone), with
  **no text on it**, and in the book **whether or not the book has the photos**: for a page that is a drawing, a table, a map or a page of writing that no scan reads, in a book that is otherwise the text. The page shows **▣** in the list, and the book gives it a page of the shape of the photo (a PDF
  page of the other pages is a portrait page of text). The text of the page is kept (it only stays out of the book while the page is its photo), and the choice is kept with the manuscript. A photo that cannot be read is left out of the book, as any other.
- **How well it reads.** The handwriting models are trained on pages of the 19th and 20th century, and on a clean pen line: Ukrainian reads at **about 5 % wrong characters on the model authors' own test pages**. On pages photographed with a phone
  (of the RUKOPYS dataset of the Ukrainian Catholic University, CC BY 4.0, used to try the program) it read **neat pen cursive at about 10 % wrong characters, school work and exam sheets at 20 to 60 %, and cramped or faint pencil on squared paper, and mixed
  English and Ukrainian words, far worse** (the program was also tried on photos of a child's pencil notebooks, which read mostly as words that are nearly right and often as nothing) (there is no model of English handwriting: English is read by the Ukrainian one, which knows the Latin letters but was not trained on English). A family's letters and diaries are in between: expect a text you can read and correct, not one you can trust. The sureness of each line is the colour of its box; the text
  at the right is made to be corrected against the photo. Printed text reads far better: the lines of the picture above were all read, and the only slip is a full stop that is missing at the end of the second paragraph. Ukrainian printed text has a few *и* for *і*, because the reader sees the two letters as alike.
  ![Printed text in English: the lines were found and read, and Join lines made the paragraphs](docs/images/55-manuscripts-print.png)

  (The printed page was typeset for this documentation; **Join lines** has been pressed, so the paragraphs are whole.)

- **The models.** The first time you press **Scan page** or **Scan all pages** for a kind of writing the program asks once (what they are, how big, where they come from) and downloads the models to the folder of the others
  (`%LocalAppData%\PhotoLiker\models`), checking each against its SHA-256: **handwriting**: the PP-OCR finder of lines of [Draw](#draw) (`ppocr-v3-det`, 3 MB) and the handwriting model of the language, one of the two **CRNN-CTC** networks of the **Polyscriptor** project of Achim Rabus,
  University of Freiburg (**Apache 2.0**; Hugging Face `achimrabus/crnn-ctc-ukrainian` and `crnn-ctc-russian`, at fixed revisions, 43 MB each); **printed text**: the finder and the reader of Draw (`ppocr-v5-eslav-rec`, 8 MB). The pictures use the finder of lines and the model of the Telegram stickers (`isnet-general-use`, 179 MB), asked for the first time you press **Find pictures** or make a book with pictures. The handwriting models are published as PyTorch checkpoints, which no program of
  this solution can run, so **the program turns the checkpoint into an ONNX file on your computer, once** (a second): its pickle is read by a reader of its own that only builds the weights and never runs anything of the file, the batch normalizations are folded into the convolutions and the
  gates of the LSTM layers put in the order ONNX has them; the ONNX file and its characters are kept beside the checkpoint. The numbers it gives were checked against PyTorch's own, on a small network of the same kind made by PyTorch (the tests do it) and on the real models. Nothing leaves your computer. The button that **fixes the text with AI** asks, the first time you press it, for `qwen2.5-1.5b-instruct`: the 4 bit weights of Qwen2.5 1.5B Instruct by Alibaba Cloud (**Apache 2.0**; the ONNX export of the Hugging Face repository `onnx-community/Qwen2.5-1.5B-Instruct`, `model_q4.onnx`, 1.8 GB) and its `tokenizer.json` (7 MB), at a fixed revision, each checked against its SHA-256.
- **How it works.** The PP-OCR detection model of [Draw](#draw) gives a thin strip along each line of handwriting, even on ruled and squared paper; each strip is made 2 times as tall (a crop that is much taller or shorter than a line with its tall and long letters reads far worse: adding a quarter of the height above and below doubled the errors in
  the test) and the line is cut out straight, 128 pixels high. A CNN of four 3 by 3 convolutions with batch normalization, a three layer bidirectional LSTM of 256 units and a linear layer give, for each column of 8 pixels, a chance for each character, which CTC turns into text. A scan of a page of 20 lines takes about 1 to 3 seconds
  on a processor of 12 cores, and the memory the models use is given back when the window closes.
- **The library.** The reading is its own project, `PhotoLiker.Manuscripts`, with no window and nothing of Windows: the reader of PyTorch files (`TorchCheckpoint`), the writer of ONNX files (`OnnxWriter`), the converter (`CrnnConverter`), the reader and the scanner of handwriting (`HandwritingReader`, `HandwritingScanner`), the
  languages, the finding of the sheet in a photo and its straightening (`PageOutline`, `PagePerspective`, `PageCutter`), the pictures of a page found with the same model and cut out along their contours (`PictureFinder`, `PictureOutline`, `PictureCutter`) and where each goes in the text (`PicturePlacement`), the text laid out like the page (`ManuscriptLayout`: rows, indents, tabs, blank lines), the file of the work (`ManuscriptFile`) and the joining of lines (`ManuscriptText`), and the AI that corrects the text (`Fixing`: the tokenizer of the model `ByteLevelTokenizer`, which gives the same numbers as the tokenizers library of Hugging Face; `ChatModel`, which runs the ONNX file with a cache of its keys and values; `LlmCorrector`, which tells the model what to do; `TextFixer` and `WordAlignment`, which take its answer word by word). Making the PDF or the EPUB is the job of `PhotoLiker.PhotoBook` (a page with no photo is only its text; pictures, indents and tabs are in the text it is given);
  the finder of lines is the one of `PhotoLiker.Drawing`, now also a class of its own (`TextFinder`) that the reading of print and the reading of handwriting share. The window, the viewer of the photo and the toolbar button are in `PhotoLikerUI`.

#### Computer voice

The **Computer voice** button (a teal tile with the bars of a sound wave; the very last button of the toolbar, after **Scan manuscripts**) turns a **video with speech into a video with a new voice**, in
another language if you like: the words are heard, the speakers are told apart, the text can be corrected, translated and read by a computer voice, and the video is made again with that voice,
subtitles and an even loudness, ready for YouTube. The window follows the dark theme of the program.

![The Computer voice window](docs/images/56-computer-voice.png)

(The windows are shown in the dark theme, with made-up talks and made-up videos, plain pictures with the time written on them. Everything runs on this computer except what you choose to send to an AI service. The [user manual](docs/manual.en.html#voice) tells it step by step, with the same pictures and a short way through the window.)

- **A sound recorded separately.** The **Audio** row (under the video) takes a sound that you recorded for the video by itself (a voice recorder, a microphone: any sound file): it is used **instead of the sound of the
  video**. **Hear Audio** listens to it (the words are heard in it, so a clearer recording gives better words), and the finished video has it in place of the sound of the video (which is muted) when **Sound of the
  video** is kept or lowered (taken away, the usual, leaves only the new voice). The recording must begin together with the video. It is kept with the work of the video, and **Clear** goes back to the sound
  of the video. The words are heard again only when **Hear Audio** is pressed again.
- **Record your own voice while you watch the video.** The **Record** row (under **Audio**) has a list of microphones (the one Windows uses first; the list is read again each time you open it) and the buttons
  **Record**, **Pause**, **Stop**, **Play** and **Play recordings**. **Record** plays the video in the small player and records the microphone together; **Pause** stops both (**Continue** goes on from where the video is);
  **Stop** finishes the recording. Each piece you record between **Record** and **Pause** (or **Stop**) is kept on its own as an MP3 in the `recordings` folder of the work, named by the times of the *video* it
  begins and ends at (`00-01-05.800 - 00-02-10.000.mp3` is from 1 minute 5.8 seconds to 2 minutes 10 seconds: a file name cannot hold a colon). The recording does **not** become the **Audio** and does not change the sound of
  the video. **Record** begins where the video is, also where you moved it by hand (click the strip, a line or the slider first); move the video back and record over a place that already has a piece, and the new piece is the one
  that counts there (the older one stays in the folder). A bar shows how loud you are, so a microphone that is off is seen at once, and a recording that is silent or very quiet says so when it is saved. The end of
  the video finishes the recording. Use headphones, or the microphone records the sound of the video too. **Play** lets you listen to the **Audio** (a sound picked in the **Audio** row: the sound alone, with the level bar);
  **Play recordings** plays the pieces one after the other in the order of the video (the picture goes to the place of each, and the time beside it is the time of the video; pressed again it stops); the folder button right after it (a folder with a red dot; its tip says **Open the recordings folder**)
  opens the `recordings` folder of the work in Explorer, to see the pieces, copy them or take one away (the folder is made if there is none yet, so it opens before the first recording); and
  **Video volume** sets how loud the video's own sound is in the small player, apart from your recording.
- **Hear recordings: what you said, in words.** It is the second button of step 1, beside **Hear Audio**. The video has to be heard first (the words go on its lines). **Hear recordings** reads every piece in the `recordings` folder with the
  same speech recognition as **Hear Audio** (Whisper on this computer, or OpenAI or Gemini as chosen on the heading of step 1, in the **Spoken language**) and puts the words in the column **Recorded**, right after **Said**, on the line whose
  time they were said in; words said where no line is go on the nearest line, and a piece recorded later covers what it reaches of an earlier one, so a sentence said again is there once. The column shows only when it has words; you can
  correct it, it is saved with the script and goes with the text when a line is cut or joined, and **Undo** takes it back. The lines themselves, the computer voice and the subtitles are not changed. The box **Lay the recordings at their times**
  (off at first) in the FilmCraft group has FilmCraft put every recording on a track of its own, each at its place of the video, when the video is made or the project is saved. They are your own voice, so **Sound of the video**
  does not touch them; they are laid beside the **Audio** file, if there is one, and a piece that was recorded again over an earlier one covers the part of it that it reaches.
- **Which words are translated: Said and Recorded.** **Translate** and **Translate all** make **To say** from **Said** (what was said in the video); a line that has nothing in **Said** is translated from **Recorded** (what you said into the
  microphone), told to the service in the language the recording was heard in. Each of the two columns has a box in its heading: untick it and the column is greyed, cannot be typed in, and is left out when translating (a line with nothing
  in the columns that are on has nothing to translate); the right button on the heading offers the same switch, **Undo** takes it back, and it is kept with the script.
- **The window opens with a cover.** Reading the video, its subtitles, an earlier script and the voices takes a moment: a cover with a moving bar and the name of what is being read stays over the window until everything is there, and
  comes back when another video is opened.
- **1. Hear the video.** **Hear Audio** (it hears the sound of the video, or the **Audio** you picked when there is one) does four steps, each leaving its file in the **work folder** (next to the video, named after it, with `voice-over` added; change it if you like), so a step that is
  done is not done again: the **sound** of the video as 16 kHz mono, evened out where it is quiet (ffmpeg; `original-audio.wav`); the **words with their times** (Whisper, the speech model of the speech search,
  on this computer: Ukrainian, Russian, English and the other languages it knows, or **Detect it**; `transcript.json`); **who speaks when** (the segmentation model of pyannote 3.0 and the WeSpeaker speaker
  model, run with ONNX Runtime on the processor, no Python; `speakers.json`; **Speakers** says how many voices there are, 0 lets the program decide from how much the voices differ); and the two **put together**
  as a **script** (`script.json`), a line for each thing a speaker says. The times of the lines are made true to the sound (Whisper puts the pause before a word into the word). **with**, on the heading, says where the words are heard: **This computer** (Whisper, as above), **OpenAI (needs a key)** or **Gemini (needs a key)**, which send the sound of the video (or of the separate audio) over the Internet to the transcription of that service (the model in the **Model** box under the heading: `whisper-1` of OpenAI or `gemini-3.5-transcribe` of Gemini unless you pick or type another; a model must give the time of every word, which OpenAI's newer transcription models do not) with the key of **AI services...**, in pieces of about ten minutes cut where it is quiet; the service charges for it. The Whisper model is not downloaded then, and who speaks when is still told on this computer. Gemini is asked not to keep the sound, takes no list of names (the AI correction does use them), and when it does not say which language it heard, the program tells it from the words, or asks you to choose the language of the talk instead of **Detect it**. The first time the program asks
  to download the models (Whisper small 465 MB if the search of speech did not already; the two speaker models 6 MB and 27 MB).
- **The script and the names.** The grid shows each line with its **Start**, **End** and speaker; **Said**, **To say** and the times can be edited (a wrong word, a line to leave out: no text, no voice). Under it each **speaker** can be
  given a name and a voice (the list of speakers scrolls when there are more than it has room for). **Names and terms** is a table you can edit: the name or term the way it is to be written, and in the next column what it is called otherwise (`Lena, Olenka` for `Olena Kovalchuk`, separated by commas; the **×** at the end of a row takes the row away, and a new name is typed in the empty row at the end): the speech model is told these words, and when the text
  has one written another way (an alias, a different case or alphabet, a word that sounds like it) it is proposed under **Corrections**, ticked, and **Make the ticked corrections** writes them into the text. The two ways are meant for two kinds of
  certainty. Words that only sound alike, or the name in another case, are guesses, so they wait in the list for you to look at them and untick what is wrong. An alias is not a guess: you wrote it to say that it is wrong. So a row of the table that has its
  aliases standing in the script shows a **✓** with the number of places (`✓ 3`), and pressing it writes the name in place of those aliases at once, in every place, without the list (hold the pointer over it to see what it will do); a row with nothing to make shows no button.
  <kbd>Ctrl</kbd>+<kbd>Z</kbd> takes it back like any correction, and what is not sure stays under **Corrections**.
  **Add names of people** adds the people you labelled in the photos of the folder.

  ![The script: the AI buttons, the buttons for the lines, the strip, the grid and the speakers](docs/images/58-voice-script.png)
- **A video with no sound, or words you write yourself.** When the video has no sound, there is nothing to hear: its length says **no sound track** in orange and **Hear Audio** is grayed (it is on again when an **Audio** is picked for the video), and the lines are yours. A sound track that is there but holds only silence (a screen recording made with the microphone off) is told the same way, in orange:
  **the sound track is silent**. It is measured in the background, by ffmpeg, and only for a track that is so thin that it can hardly hold sound (about 16 kb/s or less), so a video with real sound is not read through to be sure;
  the limit is the one the video search uses (a mean level under -50 dB). **Hear Audio** is grayed for it too, and **Do everything** stops with the same words before a model is asked to write words for the silence. The buttons above the grid are pictures only, in one row (hold the pointer over one to see its name and what it does): **Add line** (**Insert**)
  adds an empty line after the picked one, **Split** (**Ctrl+Enter**) cuts the picked line in two where the cursor is (the time is shared by the letters of each part), **Join** joins it with the next one,
  **Delete** takes it away, **Remove all** takes every line away after asking how many there are, and **Undo** (**Ctrl+Z**, when the cursor is not in a cell) takes back the last change of the lines, or the last correction. **Start** and **End** can be edited, written like `1:05.250`,
  `1:05` or `65.25`; a line that is moved goes to its place in the order. Lines may overlap: the start of such a line is orange, and the voice says them one after the other. **Import subtitles...** takes the lines
  and their times from a `.srt` or `.vtt` file (UTF-8, UTF-16 or an old Windows code page) instead of the lines there are, after asking; Undo brings them back. **Hear Audio** on a video that has a script asks first too,
  since it makes the script anew. Then the video is voiced like any other: the voice track is as long as the video, and the second audio track is not made, as there is no sound to keep.

  ![A script written by hand over a video with no sound](docs/images/59-voice-by-hand.png)
- **Many lines, speakers and times.** Pick several lines together (**Ctrl** or **Shift** and click, or drag over the rows): **Delete**, **Join** (lines that follow each other) and the **Speaker** item of the right button's menu work on all of them.
  The **Speaker** column of the grid is a list that picks who says the line; **Add speaker** makes one more (**Speaker > New speaker** in the menu makes one and gives it the lines that are picked). A speaker who says nothing is taken away with the **×**
  at the end of its row; one who says some line stays until those lines are given to another. **Times...** works on the picked lines (on all of them when none is picked): **Spread over a time** lays them one after the other again, **Move by** moves them by
  some seconds (a minus makes them earlier; the lines after them too, if you tick it), and **Stretch to a time** fits them to a new start and end, keeping the spaces between them in proportion. Each is one step of Undo, and lines that end up in
  another order are put in order.

  ![The menu of the right button on picked lines, with its Speaker submenu](docs/images/61-voice-many-lines.png)
- **Paste text.** **Paste text...** cuts a text you paste into sentences, paragraphs or lines (a full stop after an abbreviation such as `Dr.` or an initial does not end a sentence) and lays the pieces one after the other over the time you give:
  from, to, a silence between them, and the time shared by the length of the words or the same for each line. It can replace the lines there are, after asking; Undo takes it back.

  ![The Paste text window](docs/images/60-voice-paste-text.png)
- **The voice and the time.** After **Generate Voice** the end of a line whose voice is longer than its time is marked: orange when the voice is said a little faster to fit, red when it runs on into the next line (the tip says how long the voice and the room are).
  The voice is also drawn on the strip: under each block is a bar where the voice of that line really is (green fits, orange is said faster, red is too long, and the part that sticks out past the next line is taller), the place after the end of the video is hatched in red when the voice goes on into it, and a line under the strip says in words how long the voice is against the lines (a translation is often longer or shorter than what was said: Spanish than Ukrainian), where it ends against the video, and how many lines run on. It is worked out again when you open the video or change the language, the voice or the pace.
  **Fit to voice** writes the real times of the voice to the lines: each starts when its voice does and ends when it is over, and the lines after a voice that runs on are made later. **Add here**, **Start here** and **End here** take a time from where the player
  (at the right of the script) is: move the video to the place, then press the button (the first press opens the player). **Add here** makes a line that starts there, the other two set the start or the end of the picked line.

  ![After Generate Voice: the end of the first line is orange and the end of the second is red](docs/images/65-voice-and-time.png)
- **The subtitles inside a video, and who speaks.** **From the video...** takes the lines from the subtitles that are inside the video file (a film often has some; the one that is text, not pictures of the words; it asks which when there are many). When subtitles
  tell who speaks (`ANNA: Hello`, `[Ivan] Hello`, or a dash for each person of a talk), the window asks whether to make those people the speakers of the lines; the names are kept, and so are the voices you had chosen for speakers of the same number.

  ![Which subtitles of the video to take](docs/images/64-voice-subtitle-track.png)
- **The strip of lines.** Above the grid every line is a block in the time of the video, in the colour of its speaker (lines that lie over each other are above each other). Click a block to pick it (**Ctrl** adds it to the picked ones), drag it to move
  the lines that are picked, drag its edges to change the start or the end (they snap to the edges of other lines, the ends of the video and the place of the player), click an empty place to move the video there, and turn the wheel to zoom. A drag is one step of Undo.

  ![The strip of lines over the grid](docs/images/63-voice-strip.png)
- **Hearing a line, and correcting it with an AI.** The **play button** at the start of every line plays it: its new voice when the voice has said it as it is now, and the sound of the video where it is
  said when it has not (so a word can be checked against what was really said); pressed again, it stops. **AI** corrects the line that is picked and **AI all** every line, the way the **AI** button of
  **Scan manuscripts** corrects a page: the box **AI:** picks the language model on this computer (Qwen2.5 1.5B, 1.8 GB, downloaded the first time, nothing leaves the computer) or an AI service you gave a key
  for in **AI services...** (the text of the lines, not the video, goes to it; the **AI services...** button, where the keys are given, and the **Translate** buttons are in the same row as **AI** and **AI all**). The AI is told what a recording that was written down gets wrong (a word taken for one that sounds like it, a name spelled as it is
  heard, a lost ending), the names and terms of your list, and what you write in the box **Tell the AI more:** under the buttons (more context, or the problem explained: what the talk is about, who speaks, which
  words come out wrong and what they should be; up to 1500 characters, kept with the video; for the model on this computer keep it short), and its answer is taken **word by word**: only a word that is a little
  different from the word it replaces is taken, so lines, times and speakers never change, and a note cannot make the AI translate or rewrite a line. <kbd>Ctrl</kbd>+<kbd>Z</kbd> in the script takes back the last correction (the AI's, or **Make the ticked corrections**). A line that was translated keeps its translation: translate again to carry
  the change into the new voice. The **Translate** buttons use the service that is picked in the **AI:** box too. The language model on this computer works at a few words a second (it is the one that
  corrects the pages of **Scan manuscripts**), so **AI all** on a long talk is quicker with a service; **Stop** ends it, and what was done is kept.
- **The preview.** The video is shown at the right of the script. **Play the video**, under its note, plays it from the start, so a video can be looked at without hearing it first (one with no sound has no lines to pick); a video opened next is shown in the player at once. Pick a line and it goes to the place where the line starts (stopped on the picture the first time; a video that is playing goes on playing from
  there). What is said there is written under the picture, and the slider has a tick at the start of every line. The engine that plays it is the one the viewer uses (VLC); it is asked for the first time it is needed.

  ![The preview and the corrections](docs/images/66-voice-preview.png)
- **The splitters.** The grey bars between the steps and the script, between the script and the speakers under it, between the script and the preview, and between the preview and the corrections can be dragged, to give the script or the video more room;
  where they are is kept for the next time.
- **2. Voice.** **Voice speaks** is the language of the new voice (the language of the video, or Ukrainian, Russian, English, German, French, Spanish, Polish, Italian). When it is another language,
  **Translate** (in the row of the AI buttons above the script) translates the line that is picked, by itself, and **Translate all** every line, with the AI service you gave a key for in **AI services...** (ChatGPT, Gemini or Claude; the lines are sent to it in groups, the names of your list are kept as they are
  written, and the translation goes into **To say**, where it can be corrected). A service may decline some lines (Claude's safety rules decline harmless words now and then: "declined to answer (bio)"):
  the lines it declined are asked again in smaller pieces, down to one line, so that the others are still translated; a line that stays declined has no translation, is listed in the status line, and **Do everything**
  stops there: write the line in **To say**, or pick another service in the **AI:** box and translate again. **Voice from** picks the voices: **Piper** (neural voices on this computer, free: Ukrainian Lada, Mykyta and Tetiana,
  Russian Irina, Denis, Dmitri and Ruslan, English Lessac, Ryan and Amy; 63 to 77 MB each, downloaded the first time they are used, with Piper itself), **Kokoro** (neural voices on this computer too, free: 13 English, American and British, three Spanish, two Italian and one French; none for Ukrainian or Russian; about 260 MB downloaded once, after asking, and a line takes about three quarters of its own length to say on a 12-core processor, a little longer than with Piper), the **voices of Windows** (nothing to download; usually
  English and Russian only), or the speech of **OpenAI** or **Google Gemini** (a key is needed, and the text of each line goes to the service). A service retires its models after a year or two, so for these two a **Model** box is under **Voice from**: it holds the program's own choice (`gpt-realtime-2.1-mini` of OpenAI, `gemini-3.8-flash-tts` of Gemini) until you pick another from the list (opening it asks the service which models it has; asking costs nothing) or type a name, and an empty box goes back to the program's own choice. Each model has its own voices: OpenAI's live models (`gpt-realtime-…`) have Alloy, Ash, Ballad, Coral, Echo, Sage, Shimmer, Verse, Marin and Cedar, but not Fable, Nova or Onyx (a speaker who had one of those gets a voice automatically). A live model is made to converse, so what it says it said is compared with the line: a line it answers, or reads very differently from how it is written, is asked again, and after three tries it is reported and not put into the video. The lines are said again when another model is picked. Every speaker gets a voice of their own (the next one that is
  not used, or the one you pick); the **play button** beside a voice says an example of it (the first words that speaker says, or a greeting in the language of the voice; a voice of a service on the Internet makes a short request for it, and an example that was made is kept while the window is open). **Say lines that follow each other in one go** (for the voices of OpenAI and Gemini, which read a text as a whole): lines of one speaker with no long silence between them are said in one request, so that they sound like one story and not like separate sentences, and the sound is cut back into the lines (each is still put where its own line begins; changing one line says its whole run again; if a run cannot be cut with trust its lines are said one by one); Piper, Kokoro and the voices of Windows say every line alone anyway. **Generate Voice** says every line (a sound file for each replica, in the `phrases\en` folder, `en` being the language of the voice; the **Open folder** button right after it opens that folder) and lays the phrases on one voice track the length of the video (a phrase is put where its line begins, sped up by a third at most to fit, and the
  next one waits if it is still too long) and writes the **subtitles** (`subtitles.en.srt`, timed by the voice). A line that was said and has not changed is not said again. A service that answers "too many requests" (a key allows only so many a minute: hearing, translating, correcting with the AI and every line said are all requests) is waited for as long as it asks, up to eight times for a request, and the status line shows the wait (**Stop** ends it); a key with no quota left stops it at once, with what the service said. The voice track is `voice.en.Ryan-male.wav` (the language, then the voice that says the lines: its name and whether it is a man's or a woman's; speakers with different voices are joined by a plus, `voice.en.Low-male+High-female.wav`); when a program has it open (a player that was used to hear it) the new track is saved as `voice.en.Ryan-male (2).wav` instead, and the status line says so.
  Everything the voice makes has the **language of the voice** in its name (`subtitles.en.srt`, the replicas in `phrases\en`, the finished video `name (voice).en.mp4`), and the voice track, the FilmCraft project and the replicas have the **voice** in it too (`voice.en.Ryan-male.wav`, `name (voice).en.Ryan-male.fcproj`, `0003-Ryan-male-<hash>.wav`), so a video can be given a voice in a second language
  without the first being written over: pick the other language in **Voice speaks** (or another voice for a speaker) and the buttons show what is made for that one; the replicas of the voice you leave are kept, so going back to it says nothing again. What belongs to the video as it is does not have a language in its name: the sound of the video
  (`original-audio.wav`), the words (`transcript.json`), who speaks (`speakers.json`) and the script (`script.json`: the lines, and each line's translations into every language it was given, so picking a language again brings its translation back into **To say**).
- **3. The video.** The **sound of the video** is **taken away** at first (the new voice is all there is), or **kept**, or **lowered** (by so many dB: the music and the noise of the place stay, the old voice is only
  a murmur). The subtitles are laid as a caption track and written as a `.srt` file beside the video; they are **drawn into the picture** (and cannot be turned off) only when that box is ticked, which it is not at
  first. The **loudness** is made even (-14 LUFS, what YouTube plays at; 0 leaves it). **Video codec** is **H.265** at first (the same look in a file about half the size; an old player or TV may not play it) or **H.264** (plays everywhere): FilmCraft has no H.265 encoder (version 0.21 says so), so it writes the picture H.264 at a high quality and ffmpeg makes it H.265 after it, which takes longer (the sound is copied as it is). **Audio file** is **MP3** at first, or **WAV**: the kind that **Save the audio for YouTube...** offers first, and the kind the voice's own files are kept as (the replicas and the voice track: an MP3 takes a fourth of the room of a WAV, and costs a few seconds of ffmpeg's work for a hundred phrases; a file of the other kind that is there already is used as it is, so changing this says nothing again). **Keep the original sound as a second audio track** (not ticked at
  first) puts the original sound (the sound of the video, or the sound picked in **Audio**), untouched, into the finished video as a second audio track after the new voice: a player plays the voice unless it is told otherwise, and in
  VLC, Media Player or MPC-HC you switch to the original in the audio track menu; the two tracks are named by their language (`English`, `Original (Ukrainian)`). A website or a phone may play only the first track, and YouTube takes
  other languages as audio files that are added to the video in YouTube Studio, not as a track inside it (an upload with two tracks was not tried). FilmCraft writes one sound track, so the program adds the second to the video it
  wrote, with ffmpeg (the picture and the voice are copied, not encoded again); the FilmCraft project file does not have it. **Export subtitles (.srt)...** saves a copy of the subtitles that **Generate Voice** made (timed by the voice) where you
  say, named after the video with the language of the voice in the name (`Birthday.en.srt`, `Birthday.uk.srt`), ready to give to a player or to YouTube; the subtitles that are written beside the finished video have
  the language in their name too (`Birthday (voice).en.srt`).
- **FilmCraft.** The name **FilmCraft:** is a link to the page of the free open source video editor on GitHub; it is where it is downloaded from; beside it is where the program was found (**Find...** if it is somewhere else). **Make the video** hands the video, the voice track and the subtitles to FilmCraft through its MCP server (`filmcraft-cli mcp`, no window): the voice goes on a track of its own, the
  sound of the video is treated as set above, the subtitles go on as captions, and the video is written with the loudness made even, as H.265 or H.264 (see **3. The video**). **Save the FilmCraft project file** puts the same project, without
  making the video, into a FilmCraft project file (`name (voice).en.fcproj` in the work folder) to open in FilmCraft and go on there (cut, add titles, music, effects); **Open in FilmCraft**, right beside it,
  does that: Windows does not know the files of FilmCraft, so it starts FilmCraft's window program (`filmcraft.exe`, beside `filmcraft-cli.exe`) with the project file as its argument; the project points at the video and the
  voice track in the work folder, so leave them where they are, and the loudness and the drawing in of the subtitles are settings of FilmCraft's export. FilmCraft has no decoder for some old kinds of
  video (DivX, DV, interlaced H.264): the program then converts the video to H.264 once with ffmpeg (`video-h264.mp4` in the work folder) and goes on with that. The finished video is `name (voice).en.mp4`
  in the work folder. **Play the finished video** (a picture of a film frame with a green triangle), right after **Make the video** (it is on once the video is made), plays that file in the video player of Windows, so the result
  is seen without looking for it in Explorer (the small player of the window stays with the video that is worked on). **Save the audio for YouTube...**, beside them, saves the sound of the finished video (the new voice, with the original sound under it as set above) as a sound file of the same
  length (`.mp3` is much smaller, `.wav` keeps everything, `.flac` keeps everything in half the size; the kind of the box **Audio file** is offered first), named after the video with the language of the voice (`Birthday.en.mp3`). YouTube Studio takes such a file as the audio of another language of
  a video (multi-language audio: it asks for sound only, about as long as the video, and not every channel has it yet); a file from here was not uploaded to YouTube to try it.
- **Do everything** does the steps that are not done yet, one after the other, and stops at the first that does not go; **Stop** ends what is running. The values of the window are kept for the next video.
- **What is not there.** The speech model makes mistakes with children and with noise, the speakers of two people who talk at the same time are not told apart, a computer voice does not copy the person, and
  nothing here changes the speech inside the video (the old voice is lowered, not taken out). The cloud voices were written from the services' documentation and have not been tried with a key. The program uses
  the same Whisper model as the search (Whisper.net, not MLX Whisper, which is for Apple computers) and ONNX Runtime for the speakers (not pyannote with Python).
- The libraries are their own project, `PhotoLiker.VoiceOver` (the steps, with no window; the speaker detection, the voices, the voice track, the subtitles and the conversation with FilmCraft are all there, and
  are tested with real ffmpeg, real models and the real FilmCraft where they are installed) and `PhotoLiker.VoiceOver.Tests`.

### About box

The **Help** button (the question mark; only **Make a book**, after a separator, **Trace bitmap**, **Video to GIF**, **Telegram sticker**, **Draw**, **Scan manuscripts** and **Computer voice** come after it) or <kbd>F1</kbd> opens the About box: the version (the release, like `2.1.0`; a
build that is no release shows its assembly version) and build date, the list of
keys and mouse moves of the window (the table under [Keyboard and mouse](#keyboard-and-mouse), without the explanations; keep the two
in step: the list is `AboutStrings.Shortcuts`), the **Check for updates** button (see [Updating](#updating)), and two buttons,
**User manual (English)** and **Посібник користувача (українською)**, that open the
[user manual](#user-manual) in the browser. The box follows the dark theme of the window. If the page is not beside the program (a build
that did not copy it) a message says where it should be.

![The About box](docs/images/16-about.png)

When a newer version is found the box says so, lists what is new in it and offers it (a stand-in for GitHub made this picture, see the [smoke tour](#smoke-tour)):

![The About box after Check for updates found a newer version](docs/images/27-about-update.png)

## Settings

The settings grid (the upper one of the two in the [Properties panel](#the-properties-panel), at the left of the photo unless you moved it) shows the progress, the current
file and the settings of the folder. It scrolls back to the top whenever another photo is shown:

![The settings grid, LikedFolder selected with its "..." button](docs/images/06-settings.png)

The rows are in six groups: **1. Progress**, **2. Current File**, **3. Common Settings**, **4. Photo Settings**, **5. Video Settings** and **6. Slideshow**.

**2. Current File** (the shown photo; all rows are read-only but one):

| Setting | Meaning |
|---|---|
| **LikedFolder** | Where liked photos are copied. By default the folder `Liked` inside the photo folder. Click the **...** button for a folder picker. A folder with any other name than `Liked` is kept as it is, wherever it is. |

**3. Common Settings** (the whole program, photos and videos alike):

| Setting | Meaning |
|---|---|
| **Language** | The language of the program, `English` or `Українська`. It changes at once and is kept for all folders. See [Language](#language). |
| **CacheSize** | How many photos on each side of the current one are kept decoded in memory. |
| **ThumbnailSize** | Size of the thumbnails in pixels. <kbd>Ctrl</kbd>+mouse wheel over the strip changes it. |

**4. Photo Settings** (which files are listed, and in what order):

| Setting | Meaning |
|---|---|
| **GoThroughSubFolders** | Also list the photos in the subfolders (on by default). The Liked folder itself is left out. |
| **Extensions** | The file extensions that count as photos, separated by `;` or `,`, each with its dot: `.jpg; .png`. Case does not matter. |
| **SortOrder** | The order of the photos: `OldestFirst` (the default) or `NewestFirst`, by the date the file was created, `ByName` by the name of the file, `Random` in a random order, or `None` for the order the disk gives (by name on most local disks). See [below](#order-of-the-photos). |
| **SupportModels** | List the 3D models (STL files) of the folder with its photos (on by default). See [3D models (STL)](#3d-models-stl). |
| **ModelExtensions** | The file extensions that count as 3D models when **SupportModels** is on: `.stl` (only STL files can be read). |

**5. Video Settings:**

| Setting | Meaning |
|---|---|
| **SupportVideo** | List the videos of the folder with its photos (on by default). See [Videos](#videos). |
| **VideoExtensions** | The file extensions that count as videos when **SupportVideo** is on: `.mp4; .mov; .avi; .mkv ...` (the default list has the usual ones). |
| **VideoSpeech** | Also turn what is said in the videos into text when the index is updated, so that a spoken word finds the video (off by default; about a third of the length of the speech, and a model of 465 MB). See [Videos](#videos). |
| **SpeechModel** | `tiny`, `base` or `small` (the one to use). |
| **SpeechLanguage** | The language that is spoken: `ru`, `uk`, `en` ..., or `auto` (the model hears it for each video). |
| **CpuCores** | How many cores of this computer the speech recognition may use, from 1 to all the cores it has (the default). With more cores several videos are heard at the same time. It can be changed while **Update index** runs: the next video that is started follows it. |

The group **6. Slideshow** has its own eighteen rows, **Mode**, **Monitors**, **Timeout**, **Watermark**, **PeopleFaces**, **PeopleNames**, **Effect**, **EffectRun**, **Look**, **LookFile**, **Border**, **Collage**, **UseVideo**, **MuteVideo**, **VideoPart**, **LowerOtherAudio**, **ShowCaptions** and **Gpu**; see [Slideshow](#slideshow).

The rows of **Current File** (except **LikedFolder**) and **TotalFiles** are read-only, and so are **PhotoCount**, **VideoCount** and **ModelCount**, which say how many of the files in the list now are photos, how many are
videos and how many are 3D models (together they are **TotalFiles**; there are no videos unless **SupportVideo** is on, and no models unless **SupportModels** is). **CurrentIndex** is the number of the shown photo, counted
from 0: type another number into it to jump to that photo (a number outside the list goes to the nearest end).

Every row has a description: select it and the pane under the grid says what it is for (drag the divider above the pane to
make it taller when a text is cut off).

### Folder picker

The **...** button of **LikedFolder** opens the Windows folder dialog, starting at the current folder. Cancelling keeps
the old value.

![The folder dialog opened from the LikedFolder row](docs/images/07-folder-picker.png)

*(The navigation pane of the dialog is blurred in this screenshot, it lists the folders of whoever took it.)*

### Changes that reload the folder

Changing **GoThroughSubFolders**, **Extensions** or **SortOrder** lists the folder again straight away: the settings are
saved first, and the photo you are looking at stays selected if it is still in the list. The other settings do not need
that: the new **LikedFolder** is used from the next like. (A folder that was listed before opens from its saved list, see
[Big folders open at once](#big-folders-open-at-once).)

With **GoThroughSubFolders** on, the title of the window names the subfolder of the current photo:

![GoThroughSubFolders switched on: 8 photos instead of 5, the current one in a subfolder](docs/images/08-subfolders-on.png)

Adding `.png` to **Extensions** brings the PNG files of the folder in:

![Extensions set to .jpg; .png: 10 photos](docs/images/09-extensions.png)

### Order of the photos

**SortOrder** decides how the list is ordered, and so what <kbd>Right</kbd>, <kbd>Left</kbd>, <kbd>Home</kbd>, <kbd>End</kbd>
and <kbd>PageDown</kbd> / <kbd>PageUp</kbd> walk through:

- `OldestFirst` (the default) and `NewestFirst` go by the date each file was **created**. That date comes with the listing of
  the folder, so sorting costs nothing extra, even on a network share. (Reading the date a photo was taken from its EXIF
  data would mean opening every photo, which is what takes minutes over a network.) Photos created at the same moment are
  ordered by their path, so `NewestFirst` is exactly `OldestFirst` backwards.
- `ByName` goes by the name of the file, the way Explorer lists a folder: case does not matter and numbers count as numbers,
  so `IMG_2` comes before `IMG_10` and `IMG_007` is the same as `IMG_7`. With subfolders, the photos of a folder come first,
  then those of its subfolders, each folder in this order. The name comes with the listing, so it costs nothing extra either.
- `Random` shuffles the photos, and it is a **new** order every time the photos are listed: when the folder is opened again,
  with <kbd>F5</kbd>, when the folder changed while it is open (the photo that is shown stays on screen), and for each search
  and each video. To get another order, list the folder again.
- `None` does not sort: the photos come in the order the file system lists them, by name on most local disks (which is not
  quite `ByName`: `IMG_10` comes before `IMG_2` there). It is the quickest on a folder with very many photos.

Keep in mind that the created date is when the file appeared on that disk. A photo copied from a card or another disk
usually has the date of the copy, not of the shot, so a folder copied in one go is in the order it was copied.
A folder whose settings file has no **SortOrder** yet is listed `OldestFirst`.

The results of a [search](#photo-search) follow the same setting, but by the date the photos were taken, which the index
knows for every photo without opening it: `OldestFirst` and `NewestFirst` order them by that date (photos of the same moment by
path), `ByName` by the name of the file, `Random` shuffles them, `None` leaves them as the search ranked them. Where the created date and the date taken differ (a folder copied in one
go), the results are in the order of the photos, the folder in the order of the copying; [Align dates](#aligning-file-dates) makes them agree.

## Groups

Besides liking a photo, you can sort it into groups. Press `1`-`9` or `A`-`Z` (without Ctrl/Alt/Shift) and a copy of the
current photo is saved in the folder `<key> - Group` under the Liked folder, e.g. `A - Group` or `3 - Group`. The
folders are created when they are first needed, together with the Liked folder. Pressing the same key again removes
the copy. Liking with `Space` works as before and is independent of the groups.

![A photo that is liked and in the groups 1 and A](docs/images/05-groups.png)

You can rename a group folder as long as the new name still starts with `<key> - Group`: `A - Group Family` is
used for `A` from then on. The **Current File** section of the settings grid lists every folder that holds a copy
of the current photo (**SavedInFolders**). The row shows them on one line, e.g. `[Liked]; [3 - Group]; [A - Group Family]`,
and expands into one row per folder.

A photo that is in the Liked folder or in any group gets a green check in the top-left corner of the viewer (and on its
thumbnail). The viewer lists the folders next to the check, each in brackets, e.g. `[Liked] [3 - Group] [A - Group Family]`.

The bottom-left corner of the viewer shows a legend of all group folders, under their current names, so you can see which
key saves where. The folders that hold a copy of the current photo are ticked and highlighted. A group shows up in the
legend once its folder exists, that is after the first press of its key.

`0` is not a group: it fits the image to the viewer. (It used to be `O`, which is a group like every other letter now.)

**All the results at once.** While the results of a [search](#photo-search) are shown, <kbd>Alt</kbd>+`1`-`9` or <kbd>Alt</kbd>+`A`-`Z`
saves *every* photo of the results in that group. Nothing is copied before you agree: a box tells how many photos will be copied
and how many MB they take (and how many of the results are in the group already, which are left as they are), and asks. On
*Yes* the program is blocked and a progress bar shows how far the copying is; **Cancel** stops after the photo that is being copied,
and the copies made by then stay. Unlike the single key this only ever adds: a photo that has a copy in the group is never taken
out again. A photo that cannot be copied (it was moved away after it was indexed, the drive is gone) is listed afterwards and the
others go on; after ten in a row the run stops, because the same thing will happen to the rest (a full disk, a share that went
away). Outside the results the keys do nothing but say so in the status bar. The digits of the numpad work with <kbd>Alt</kbd>
too (<kbd>Alt</kbd>+numpad `3` is group 3).

If the group has no folder yet, it is made for the occasion and named after the search: after `children on a stage` the
folder is `A - Group children on a stage` (the request is tidied for a folder name, quotes and characters Windows does not
allow are dropped, and it is cut at 50 characters), and the box says so before you agree. That is a renamed group folder like any
other, so the group is still `A` and you can rename it again. A group that has a folder is used as it is, whatever it is
called; the single key (<kbd>A</kbd> without <kbd>Alt</kbd>) still makes `A - Group`.

A copy has the id of its photo in its name: `IMG_0001 [3f9a1c2e].jpg`. Photos of different folders often share a file
name (every camera folder has its own `IMG_0001.jpg`), and the id keeps their copies apart: a copy never replaces the copy
of another photo, and a photo is never shown as liked because another one of the same name is. The id is made from the
size of the photo and the time it was last written, and from nothing else, not from its folder, its drive or the
computer. So the same photo gets the same name wherever it is found and whatever else is open, and the Liked folders of
different computers can be put together. Copies made before the ids (`name.jpg`, `name (2).jpg`) are still recognised, by
size and date.

## Deleting photos

<kbd>Delete</kbd> moves the shown photo into the folder `Deleted` inside the photo folder, takes it out of the list and
shows the photo that came after it (the one before it, if it was the last). Nothing is erased. The photo keeps its path
below the photo folder: `314CANON\IMG_0001.jpg` goes to `Deleted\314CANON\IMG_0001.jpg`, so photos of different
subfolders with the same name don't meet. If a photo with that name is already in `Deleted`, the new one is called
`name (2).jpg`. To put a photo back, move it out of `Deleted` in Explorer; the next time the folder is listed it is there.

The `Deleted` folder of the photo folder is left out when the folder is listed (also with **GoThroughSubFolders** on) and
by the search indexer. Only that one: a folder called `Deleted` further down is yours and is listed as any folder. A photo
that is deleted leaves the search index at once (a video leaves the catalog of the videos too, with its moments, its faces and its speech); its copies in the Liked and group folders stay where they are. Open the
`Deleted` folder itself with the folder button to look at what is in it. The copies that [Find duplicates](#finding-duplicates) moves
away are in `Deleted\Duplicated`, in the same way.

While search results are shown, <kbd>Delete</kbd> works the same on the photo shown. Like the other keys, it does nothing
while you type into a text box.

## Rotating photos

The two buttons in the right corner of the status bar turn the shown photo a quarter counterclockwise (the first) or clockwise
(the last) and save that in its file; press again for the next quarter. <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>+</kbd>
do the same (the plus and minus of the numpad, and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>=</kbd> on a keyboard that makes the plus with <kbd>Shift</kbd>,
work too). It works on JPEG files (`.jpg`, `.jpeg`); with another kind of file the status bar says so and
nothing is written.

A JPEG is not decoded and written again: that would lose a little of the picture each time. What changes is its **orientation**,
the number in its EXIF block that tells every viewer how the stored picture is turned to show the photo upright (this app,
Windows, phones and browsers all follow it). So turning is lossless however often you do it, and on a network share it costs two
bytes instead of a new file.

- A photo that has the orientation already (every phone and most cameras write it, also when it is 1) gets the new number in the
  same place: the file keeps its size and nothing else in it changes.
- A photo that has none (a scan, a picture saved by an editor) gets it added: a new EXIF block of 36 bytes, or, if it has an EXIF
  block, a copy of its directory with the entry in it at the end of the block (nothing the block points to moves, maker notes
  included). That file is written next to the old one and replaces it, so it is a little larger. A block that is almost 64 KB
  full has no room for the entry; the photo is then left as it is and the status bar says why.
- The **Date Taken (Original)** of the photo and the **dates of its file** (created, modified) become one moment: the date taken
  the photo has when the app believes it (the EXIF date, by the rules of [Aligning file dates](#aligning-file-dates)), else the
  date of its file (created, else modified), which is then **written into the photo** as its Date Taken (Original) as well, so a
  photo that had none (a scan) ends with the two equal, and the **File Date** row says `(= Date Taken (Original))`. A photo that has
  no date at all to go by keeps the dates it had. The dates of the file are set again after the write (writing moves them to now),
  and if the drive does not keep a date that is set, the status bar tells.
- The copies of the photo in the Liked and group folders are not turned; they are the photo as it was when it was liked. The app
  knows a photo by its size and its date of change, so when either changed (the orientation was added, or the file got the date
  taken) the copies get the dates of the photo and are renamed to the new id (see [Groups](#groups)), and are still shown as its
  copies. The saved list of the folder and the search index take over the new size and date, and the boxes of the faces in the
  index turn with the photo, so "Update index" does not analyze it again. The list is not sorted again until the folder is
  listed anew (<kbd>F5</kbd>).

## Slideshow

<kbd>Alt</kbd>+<kbd>Enter</kbd> shows the photos of the list as a slideshow on the whole screen the window is on (or on every monitor, see **Monitors**
below), beginning with the photo that is shown (while search results are shown, the results). Each photo is as large as the screen lets it be, with
black around it, and the mouse pointer is hidden. <kbd>Esc</kbd> (or <kbd>Alt</kbd>+<kbd>Enter</kbd> again) goes back, and the window shows the photo the slideshow ended on.

![The slideshow on a monitor: the photo as large as the screen lets it be with black around it, the date taken in the bottom right corner, and in the top left corner the name of the effect that the Down key has just chosen](docs/images/39-slideshow.png)

- **Any key but <kbd>Esc</kbd> pauses the show**, and <kbd>Space</kbd> continues it (<kbd>Space</kbd> is a key like the others, so it pauses a show that runs; a
  held <kbd>Space</kbd> does not flicker between the two). While it is paused nothing changes by itself: the timer is off, a video that plays is held (and plays on
  from the same place), and **Paused (Space to continue)** is written in the top right corner of every monitor. The keys still work, and the show stays paused after them:
  <kbd>Right</kbd> / <kbd>Left</kbd> browse, <kbd>Backspace</kbd> goes back. **The keys that only change how the show looks do not pause it**: <kbd>Down</kbd> / <kbd>Up</kbd> (the effect), <kbd>F</kbd> / <kbd>N</kbd> (the faces and
  the names), <kbd>C</kbd> (the captions), <kbd>Ctrl</kbd>+<kbd>M</kbd> (the sound of the videos), <kbd>L</kbd> (the look), <kbd>B</kbd> (the border), <kbd>1</kbd> <kbd>2</kbd> <kbd>3</kbd> <kbd>4</kbd> and <kbd>M</kbd> (the collage; the digits of the number
  pad too); a show that runs goes on, and one that was paused stays paused. The letters work with <kbd>Shift</kbd> as well (a Caps Lock), the others only alone. <kbd>Space</kbd> gives the shown photo its full time again from that
  moment. A change of photo that is under way when the key is pressed finishes, and a change the timer has just asked for, whose photo is not ready yet, is called off
  (the photo you were looking at stays). A modifier key alone (<kbd>Shift</kbd>, <kbd>Ctrl</kbd>, <kbd>Alt</kbd>, <kbd>Win</kbd>, <kbd>Caps Lock</kbd>) and <kbd>Alt</kbd>+<kbd>F4</kbd> do not
  pause; <kbd>Esc</kbd> and <kbd>Alt</kbd>+<kbd>Enter</kbd> go back, paused or not.
- **Media keys and remote controls** (a keyboard with media keys, or a remote such as that of Windows Media Center): **Play** continues a paused show (and does nothing
  to one that runs), **Pause** pauses it, and a single **Play/Pause** button does what <kbd>Space</kbd> does. **Volume up and volume down do not pause**: they are left to
  Windows, so the sound changes and the show goes on. **Mute does not pause either, and in a show that has videos it mutes only the videos** (and gives them their sound back when you press it again), as <kbd>Ctrl</kbd>+<kbd>M</kbd>
  does: the show takes the button, so Windows never gets it, the computer is not muted and the music of other programs goes on. In a show without videos there is nothing to mute, and Mute goes
  to Windows and mutes the computer as usual; the volume buttons leave the videos alone. The buttons are understood both as keys (Play/Pause, Play, and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, which is how
  Media Center remotes send Play) and as Windows application commands.
  **FWD, SKIP, REW and REPLAY (fast forward, next track, rewind, previous track) do not pause the show and are not taken by it**: like the volume, they are left to Windows, so the music
  or video that plays in another program (a music player, a browser) still skips and rewinds, and the show goes on as it was (running, or paused). They are recognised both as keys
  (next and previous track, and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>F</kbd>, <kbd>Ctrl</kbd>+<kbd>F</kbd>, <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>B</kbd>, <kbd>Ctrl</kbd>+<kbd>B</kbd>, which is
  how Media Center remotes send them) and as Windows application commands. To move through the photos use <kbd>Right</kbd> and <kbd>Left</kbd>; the **Back** button of a remote does what <kbd>Backspace</kbd> does (below).
- **The computer stays awake while the show runs** (paused or not): the screen saver does not start, the display does not go off and the computer does not go to sleep because of
  idleness, even if nobody touches the keyboard for hours. Windows gets all of this back as soon as the show ends (or the program does).
- **An indexing that runs behind the show is shown**: a small bar at the top, in the middle of every monitor, says `Indexing: 1,234 / 16,000 (7%), 5 min left`, with a green line that
  fills as it goes (for videos only the percent, while the folder is looked through or the models are loaded `Indexing: getting ready...`, while the models are downloaded
  `Indexing: downloading the models, 50%`). It is updated four times a second at most, so it costs the photos nothing, and it lies over a video as well. When the indexing ends the bar goes
  and `Indexing is over` is written in the top left corner for a moment. (The show is of the photos that were listed when it began; it does not take the photos that are indexed meanwhile.)
- <kbd>F</kbd> turns **the faces of the people** on and off, and <kbd>N</kbd> **their names**: <kbd>F</kbd> puts a box round the face of every known person with the name above it (green
  and solid for a face you named, gold and dashed with a `?` for a look-alike, as the main window shows the faces), <kbd>N</kbd> writes the names in one line in the bottom left corner
  (`Anna, Oleh, Mom`). They are two switches that do not depend on each other, on every monitor, and the photo that is shown gets (or loses) them at once and so do the photos after it.
  They do not pause the show. Each press writes `Faces: on` / `Faces: off` / `Names: on` / `Names: off` in the top left corner for
  a moment; a held key counts once. They show the people the search found, so the folder has to be indexed and the people named: without an index the corner says
  `No people to show: index the folder and name the people first`. The rows **PeopleFaces** and **PeopleNames** of the grid are how the show begins, and how the keys left them when it ended
  is the setting from then on (as with the effect). The boxes follow the photo through every effect.
- <kbd>C</kbd> turns the **captions** of the videos on and off (the row **ShowCaptions**, see [below](#videos-in-the-slideshow)): the video that plays gets or loses its caption at once, and so do
  the videos after it. It does not pause the show (a paused video shows the words of the place it stands at). Each press writes `Captions: on` /
  `Captions: off` in the top left corner for a moment; a held key counts once. A show without videos has nothing to caption: the corner says `No videos to caption: turn UseVideo on (and SupportVideo)`
  and the setting is left as it is. How the key left the captions when the show ended is the setting from then on.
- <kbd>Ctrl</kbd>+<kbd>M</kbd>, and the **Mute** button of a keyboard or a remote, turn the **sound of the videos** off and on (the row **MuteVideo**, see [below](#videos-in-the-slideshow)); the Mute button does the same and does not mute the computer (in a show without videos it goes to Windows as usual). The video that plays goes quiet (or loud) at once, and so
  do the videos after it. **A video that plays without its sound says so**: `Muted (Ctrl+M for sound)` is written over its picture in the top right corner (under `Paused` when the show is
  paused too), whether the row or the key muted it; a photo has no sound, so it has no mark. It does not pause the show. Each press writes `Video sound: off` / `Video sound: on` in the top left
  corner for a moment; a held key counts once. The sound of the other programs, which is turned down while a video plays with its sound (see **LowerOtherAudio**), comes back at once when the
  video is muted, and goes down again when the sound is turned on. A show without videos has nothing to mute: the corner says `No videos to mute: turn UseVideo on (and SupportVideo)` and the
  setting is left as it is. How the key left the sound when the show ended is the setting from then on. (<kbd>M</kbd> alone is still the collage.)
- <kbd>Right</kbd> / <kbd>Left</kbd> show the photo next to the shown one **in the list, also in the random mode** (where only the timer picks
  at random), and give that photo its full time again (when the show is not paused). After the last photo comes the first, and before the first the last. A key that is held
  down keeps scrolling.
- <kbd>Backspace</kbd>, and the **Back** button of a remote, show **what was on the screen before**: the very photos and videos, in the order they were shown, **also in the random mode** (where
  <kbd>Left</kbd> shows the neighbour in the list), further back with each press or while the key is held (up to the last 1,000 changes). It pauses the show, as <kbd>Left</kbd> does; with several monitors they all go
  back together. A video you go back to is paused with the show (<kbd>Space</kbd> plays it) and is followed by what came after it the first time; from a photo <kbd>Space</kbd> goes on as from any photo,
  so in the random mode the next one is a new pick. When there is nothing further back, `Nothing was shown before this` is written in the top left corner. After the collage was changed, it goes to the page that
  holds the earlier photo. Remotes send Back in one of two ways, as the browser back key or as the Windows application command "browser back", and both are understood.
- <kbd>Down</kbd> / <kbd>Up</kbd> choose **the next / previous effect** (in the order of the drop-down of the **Effect** row, round at the ends: `None`,
  `Fade`, `Slide`, `Zoom`, `KenBurns`, `Parallax`, `Portrait`, `Tilt`, `DollyZoom`, `PushUp`, `PushDown`, `CrossZoom`, `Wipe`, `Iris`, `Pixelate`, `Ripple`, `Cube`, `BlurDissolve`, `DipToBlack`, `DipToWhite`, `Random`) while the show runs (`Parallax`, `Portrait` and `DollyZoom` are left out while the depth model is not on this computer). The name is written in the top left corner of every monitor for about two seconds
  (`Effect: Slide`), the next change of photo is made by that effect, and with `KenBurns` the photo that is on the screen begins to move at once. The effect
  the show ended with becomes the setting: the **Effect** row shows it afterwards, and it is saved with the other settings of the folder.
- <kbd>L</kbd> chooses **the next look** (the colour grade, in the order of the **Look** row: `None`, `Vintage`, `Film`, `Sepia`, `BlackAndWhite`, `Cinema`, `Vignette`, `Grain`, `OldPhoto`, `Season`, `Lut`, `Random`, round at the end; `Lut` is left out when there is no
  table), <kbd>B</kbd> **chooses the next border** (`None`, `Polaroid`, `Frame`, `Film`, `Stamp`, `Glow`, `Shadow`, `Random`, round), and <kbd>1</kbd> <kbd>2</kbd> <kbd>3</kbd> <kbd>4</kbd> <kbd>M</kbd> <kbd>R</kbd> **choose the collage** (see [Looks, the card and the collage](#looks-the-card-and-the-collage)).
  Each writes its name in the top left corner for a moment (`Look: Film`, `Border: Polaroid`, `Collage: Two`), the photos that are ready are made again that way, and the one on the screen changes with the next change of
  photo (a collage changes the screen as soon as its pages are ready). **None of these keys pauses the show.** What the show ended with is kept in the **Look**, **Border** and **Collage** rows.
- The settings are the eighteen rows of the **6. Slideshow** group of the settings grid (five of them, before the last, are for [videos](#videos-in-the-slideshow)). They are kept in the settings file of the folder, so a
  folder can have its own.

| Setting | Meaning |
|---|---|
| **Mode** | `Random` (the default): after the time of a photo, another one of the list, every photo once before any comes a second time and never the same one twice in a row (the photo the slideshow began with counts as shown). `OneByOne`: the next photo of the list. |
| **Monitors** | `Current` (the default): the screen PhotoLiker is on. `All`: every connected monitor, each with a photo of its own: **never the same photo on two monitors**, and all of them change together (a new set is shown once the photos of all are ready). In `Random` every monitor takes the next photo of the random order. In `OneByOne` the monitors, from left to right as Windows places them, show photos that follow each other (the shown photo stays on the monitor the window is on, the one before it is on the monitor to its left) and the next set begins where this one ends. <kbd>Right</kbd> / <kbd>Left</kbd> move every monitor to its neighbouring photo, so the row of photos moves a place. With more monitors than photos the ones farthest from the window are left out. |
| **Timeout** | How many seconds a photo stays on the screen: 2 by default, not less than 0.2. The time counts from the moment the photo is on the screen, so a photo that is slow to come (a network share) is not shortened. |
| **Watermark** | What is written in the bottom right corner, white on a dark band: `DateTime` (the default), the day and the time the photo was taken (`14 Aug 2025 09:12:07`, as everywhere in the program), `Year`, or `None`. The date is the one the search and <kbd>PageUp</kbd> / <kbd>PageDown</kbd> use: the date the camera wrote into the photo if it can be believed, else the date of the file (see [Aligning file dates](#aligning-file-dates)). A photo with no date at all gets no text. |
| **PeopleFaces** | `False` (the default): no boxes. `True`: **a box round the face of every known person with the name above it**, as the main window shows the faces: green and solid for a face you named yourself, gold and dashed for a face that only looks like that person (the name is written the same, without a `?`); a face nobody is known by gets no box. The faces are the ones the [search](#photo-search) found, so the folder has to be indexed and the people named (the **Faces** button); a photo that is not in the index yet, or has no known person, is shown as it is, and videos have no boxes. The <kbd>F</kbd> key turns it on and off while the show runs, and what the show ended with is kept here. The boxes are drawn on the window after the photo, at the place the photo has at that moment, so they go with it through every effect (Ken Burns, Slide, Zoom) and fade with it while it dissolves into the next; the lines and the letters keep their size on the screen, so they stay sharp when the photo is magnified. The name goes under the box, or inside it, or to the left, where there is no room above it or at the right. **What it costs.** Drawing the boxes takes about a millisecond for each picture put on the screen (0.6 ms for 3 faces at 720p, about 1 ms for 6 faces at full HD) and nothing while they are off. Working out who is who takes about 0.6 microseconds for every face and every named example (7 ms for a photo with 6 faces against 2,000 named faces, 38 ms against 10,000): it is done once for a photo, in the background, along with the making of its frame, and only while the boxes or the names are on (with both off the index is not asked at all; turning one on during the show works out the photos that are ready already, two at a time, and a photo that is painted before its turn comes is worked out at once). A frame of a 12 MP JPEG at full HD took about 65 ms on this PC, so the lookup adds 5 to 11 ms with 2,000 named faces and 37 ms with 10,000: the show goes on as fast as it did, only the photos that are made ahead come a little later. |
| **PeopleNames** | `False` (the default): no names. `True`: the names of the people in the photo in one line in the bottom left corner, in the same band as the date has on the other side, left to right as the people stand (`Anna, Oleh, Mom`). They come from the same faces as **PeopleFaces**, and a person with several faces is written once. A long list is wrapped over more lines upwards and leaves room for the date, and while a change is under way the names fade like the date. The <kbd>N</kbd> key turns it on and off while the show runs, and what the show ended with is kept here. It does not depend on **PeopleFaces** (with both on the names are written twice). |
| **Effect** | How one photo takes the place of the last. `Fade` (the default): the old photo dissolves into the new one. `Slide`: the new photo pushes the old one out to the left (the date in the corner stays where it is). `Zoom`: the new photo grows from 80% of its size while it fades in over the old one. `KenBurns`: every photo drifts and zooms slowly all the time it is on the screen (in or out, by 8 to 16%, and never so that part of the screen it covered at the start is left bare), and dissolves into the next. **It keeps the faces in view**: when the folder is indexed, the photo zooms about a point that lies on the faces the search found in it (the largest and those not much smaller; the head round each face is kept too) and no more than they allow, so the drift never slices through a head, and a face at the edge is kept by a zoom about that edge; a photo with no known face drifts about a random point as before. `Parallax`: every photo is a little scene in depth: while it is on the screen the camera goes sideways across it, so the near parts of the photo move against the far ones (see [Depth parallax](#depth-parallax)); it needs the depth model, and without it moves like `KenBurns`. `Portrait`: every photo is taken in portrait mode, as a phone does: what is at the depth of the people (the largest face; else the middle of the photo) stays sharp and what is nearer or farther is blurred (see [The Portrait effect](#the-portrait-effect)), with the slow drift of `KenBurns`; it needs the same depth model and without it moves like `KenBurns`. `Tilt`: the drift of `KenBurns` (faces kept in view), and the photo also turns slowly, 1 to 2.5 degrees either way. `DollyZoom`: the vertigo shot of the cinema: while the photo is on the screen the far parts of it grow and the near ones shrink (or the other way round) about its middle, while what is at the middle depth keeps its size; it needs the depth model, like `Parallax`, and without it moves like `KenBurns`. `PushUp`, `PushDown`, `CrossZoom`, `Wipe`, `Iris`, `Pixelate`, `Ripple`, `Cube`, `BlurDissolve`, `DipToBlack`, `DipToWhite`: the eleven new changes of photo, see [The new changes of photo](#the-new-changes-of-photo). `Random`: one of **all the effects that need no model** (every one but `None`, `Parallax`, `Portrait` and `DollyZoom`, which cost half a second of work for every photo), the same one for as many photos as the **EffectRun** row says (5 by default) and then another, never the same twice in a row. `Random` only chooses the effect: the **Look**, the **Border** and the **Collage** are what they are set to, also when they are `None` (each has a `Random` value of its own, see [below](#random-looks-cards-and-pages)). `None`: the next photo appears at once. A change takes 0.8 seconds at most and never more than 40% of the **Timeout** (so a short timeout still leaves the photo on the screen for most of it); it begins when the timer ends, and the time of the new photo counts from then. While a change is under way the date fades out in the first half and the new one fades in in the second, so two dates are never written over each other. <kbd>Right</kbd> / <kbd>Left</kbd> put the next photo there at once, with no change (whoever holds a key wants to get on), but with `KenBurns`, `Tilt`, `Parallax` and `DollyZoom` it still moves. <kbd>Down</kbd> / <kbd>Up</kbd> change the effect while the show runs (see above). With **Monitors** `All` all the monitors change at the same moment, each by the same effect. |
| **EffectRun** | How many photos a random effect stays for, when **Effect** is `Random`: the same effect for this many photos in a row, then another one (never the one that was on). A number from 1 to 100, `5` by default, or one of three values that leave it to chance how many photos each effect stays for: `Random` (from 1 to 100, drawn evenly on a logarithmic scale, so short stays are likelier than long ones and the middle is 10), `Random 1-10` and `Random 3-20` (from 1 to 10, or from 3 to 20, with every number of the range as likely as another). `1` chooses a new effect for every change. A photo is counted whenever the show puts one on the screen, whether the timer or a key does it (a page of a collage is one photo, and with several monitors a change of all of them is one). In the cell you can type a number (kept between 1 and 100; 0 or less is `Random`) or one of the three words (in any case; `Random 3–20` with any dash is read too); the drop-down offers `Random`, `Random 1-10`, `Random 3-20`, 1, 2, 3, 5, 10, 20, 50 and 100. The settings file has the number, or the words. It does nothing for any other effect. <kbd>Down</kbd> / <kbd>Up</kbd> onto `Random` begins a new run. It is read when the show starts. |
| **Look** | How the colours of the photos are graded, as a film or a filter would do it: `None` (the default), `Vintage` (an old colour print: lifted blacks, paler warm colours, darker corners, a little grain), `Film` (gentle contrast, cool shadows, warm lights, grain), `Sepia`, `BlackAndWhite`, `Cinema` (teal shadows, orange lights, more contrast), `Vignette` (the corners darkened, nothing else), `Grain` (the grain of a fast film, nothing else), `OldPhoto` (brown, faded, dark corners, grain, a few scratches and specks of dust), `Season` (by the date the photo was taken: cool in winter, fresh in spring, warm in summer, golden in autumn) `Lut` (the table of the **LookFile** row) and `Random` (a look of its own for every photo, by chance, see [below](#random-looks-cards-and-pages)). Done once to every photo when its frame is made, on the pool threads (about 20 ms for a full HD photo); the photos on the disk are not touched. The <kbd>L</kbd> key chooses the next look while the show runs. See [Looks, the card and the collage](#looks-the-card-and-the-collage). |
| **LookFile** | A colour lookup table in the `.cube` format (a 3D LUT, as colour grading programs and many free packs of film looks write them; a 1D table works too), used when **Look** is `Lut`. It is read when the show starts; a file that can not be used is told in the status bar (with the line of the file that is wrong) and the show goes on without it. The row has a **...** button for the file dialog, which opens in the folder `Luts` beside the program (and has that folder among its places on the left): **twelve looks come with the program**, see [below](#looks-the-card-and-the-collage). Once you have chosen a file the dialog starts in its folder. **The row shows only the name of the file, without its folder and its extension** (`Teal and Orange`); the setting keeps the whole path, and the **tip of the row** (hold the mouse over it) is the whole path. A name typed in the cell is looked for, with and without `.cube`, beside the file that is chosen and in the folder `Luts`, and a whole path is taken as it is. Empty: none. |
| **Border** | What every photo is put in. `None` (the default). `Polaroid`: a white card like an instant print, with the date it was taken written in the margin below it by hand. `Frame`: a picture frame, a gilt moulding and a cream mat. `Film`: a length of 35 mm film with sprocket holes, and the date stamped in orange in the corner of the photo. `Stamp`: a postage stamp with a perforated edge and the date printed in capitals below. `Glow`: a neon line round the photo, glowing in the colour the photo has most of. `Shadow`: the photo with rounded corners on a sheet of paper, with a soft shadow. `Random`: some of the photos, about one in three, in a border of one of these kinds, by chance (see [below](#random-looks-cards-and-pages)). The <kbd>B</kbd> key chooses the next border while the show runs. See the bullet **Border** under [Looks, the card and the collage](#looks-the-card-and-the-collage) for how each is made. |
| **Collage** | `None` (the default): one photo at a time. `Two`, `Three` (one large, two small) or `Four` (a grid): that many photos of one event on the screen at once; `Mixed`: three, two and four in turn. `Random`: one to four photos by chance (see [below](#random-looks-cards-and-pages)). The photos that follow each other in the list make a page while they were taken within six hours of each other (so a page can have fewer photos where an event ends). The keys <kbd>2</kbd>, <kbd>3</kbd>, <kbd>4</kbd>, <kbd>M</kbd> and <kbd>R</kbd> choose it while the show runs (<kbd>1</kbd> takes it away, and the key of the collage that is on takes it away too), and the one the show ended with is kept here. See [Looks, the card and the collage](#looks-the-card-and-the-collage). |
| **UseVideo** | `False` (the default): the slideshow shows photos only. `True`: it plays the videos of the list as well, between the photos (there are videos in the list while **SupportVideo** is on). See [below](#videos-in-the-slideshow). |
| **MuteVideo** | `True`: the videos of the slideshow play without their sound, and a muted video says so in the corner. `False` (the default). The <kbd>Ctrl</kbd>+<kbd>M</kbd> key turns the sound off and on while the show runs, and what the show ended with is kept here. |
| **VideoPart** | How much of a video is played. `OnlyFoundTimeFrames` (the default): only the places a search found in it, 6 seconds around each (2 before, 4 after; places that touch are one stretch); a video of a folder, where nothing was searched for, has none and is played whole. `FullVideo`: the whole video. |
| **LowerOtherAudio** | While a video plays with its sound, the sound of the other programs (a player in the background, a browser) is turned down by this many percent, and put back when the video ends: 50 by default, 0 leaves them as they are, 100 silences them. Not used when **MuteVideo** is `True`. |
| **ShowCaptions** | `True`: what is said in a video is written over the picture as captions while it plays. `False` (the default). The <kbd>C</kbd> key turns it on and off while the show runs, and what the show ended with is kept here. The words are the speech the index read (**VideoSpeech**, see [Videos](#videos)); a video whose speech was not read has no captions. See [below](#videos-in-the-slideshow). |
| **Gpu** | `True` (the default): **the graphics chip draws the effects that are heavy for the processor**: the `Ripple`, `Cube` and `BlurDissolve` changes, the turn of `Tilt`, and the depth of `Parallax` and `DollyZoom` (see [The graphics chip](#the-graphics-chip)). The light effects are always done by the processor, and so is everything on a computer with no usable chip, with a software one, or when the chip fails during the show. `False`: the processor does everything, as before the chip was used. The row is read when a show starts, so a change counts from the next show (Alt+Enter) on. |

**How the effects stay smooth.** GDI+, which draws everything else in the program, needs 13 ms (plus 7 ms for the black around it) to draw a full HD photo that is only partly there and 23 to 43 ms
to draw one that is magnified (four times that on a 4K monitor: 50 ms, and 85 to 190 ms): that is a slide show of slides. So while an effect lasts, the photos are put together by a small compositor of our
own (`FrameCompositor`) working on the pixels, on all the cores at once: the sum of the two photos by their shares (so the black around a photo dissolves too), copied
as they are when they only move, and smoothed (bilinear) when they are magnified. The result goes into a buffer the size of the screen (8 MB at full HD, 33 MB at 4K,
made when the first effect runs) which GDI+ copies on the screen, which takes 1 ms. The steps follow the clock and not a count, so a slow computer shows fewer
steps and not a longer effect. When nothing moves, a photo is drawn as it always was. In a test on this PC, off screen, one step with everything (the photos, the
buffer, the date) took 6 to 19 ms at full HD and 11 to 39 ms at 4K, in the middle of a Fade, Slide, Zoom or Ken Burns. To make that possible the pixels of a frame are kept in an
array in memory that does not move, and the bitmap GDI+ draws is a view of the same array, so there is still one copy of each frame. The photo that is leaving stays in
the cache while it is painted.

**How it stays quick.** The slideshow does not show the decoded photos of the main window (a 24 MP photo is 96 MB, and every repaint
would have to scale it to the screen). It makes **frames** of its own: each photo is decoded by the Windows imaging component straight at the
size of the screen, turned upright (a JPEG is decoded at the reduced size from the start, several times quicker than with GDI+, which
also cannot make several at once), so a frame is drawn as it is. A full HD frame is 8 MB however large the photo was, which is why
many can be kept ready: the frames of the 6 photos ahead (the way you last went with <kbd>Right</kbd> / <kbd>Left</kbd>), the 2 behind, and, in the
random mode, the next 3 photos of the random order, which is decided ahead for this purpose. They are made 4 at a time, the most likely first, and never more than
about 512 MB are kept. So the timer and the keys show a photo from memory. In the random mode only the two photos next to the shown one are kept ready
until a key is used, because every new photo has new neighbours; then the frames follow the way you go. With **Monitors** `All` every monitor has frames
of its own, made for its own size (monitors of different sizes are fine), the memory for frames (512 MB) and the photos made at a time are shared by the
monitors, and in the random mode only the photo after each is kept ready until a key is used.

A key that comes while its photo is still being made is not lost: up to three are kept and the photo is shown the moment it is there, the
nearest that is ready first, so holding a key scrolls as fast as the photos can be made and never stands still. In a test on a local disk
(12 MP test photos) a held key showed 59 of the 60 photos, at the 30 a second the keyboard repeats at; over a network share the reads set the pace.
A photo that cannot be read is passed over (a list of only such photos says so on the black screen).

### The new changes of photo

Eleven changes of photo, a drift that turns and a vertigo shot were added to the **Effect** row (the drop-down and <kbd>Down</kbd> / <kbd>Up</kbd> go through them in this order, after `Portrait`). `Random` chooses from all of
them but `DollyZoom`. Each takes the time of any change (0.8 seconds at most, never more than 40% of the **Timeout**), and the date in the corner fades out and in as it does for the others.

| Effect | What happens |
|---|---|
| `Tilt` | The drift of `KenBurns` (the zoom, the faces kept in view) and the photo also turns, evenly, 1 to 2.5 degrees either way, by the time it goes. The boxes of the faces (<kbd>F</kbd>) are not drawn on a photo that is turned. |
| `DollyZoom` | The vertigo shot of the cinema. A model works out how near each part of the photo is (the depth model of `Parallax`); while the photo is on the screen the parts that are far grow and the near ones shrink about the middle of the picture, or the other way round (the way is chosen for each photo), by up to a quarter, and what is at the middle depth keeps its size. The photo is magnified a little all the time so that nothing shows beyond its edge. A photo on a card, and one whose depth is not ready, drifts like `KenBurns`. |
| `PushUp`, `PushDown` | Like `Slide`, but the new photo pushes the old one out upwards or downwards. |
| `CrossZoom` | Both photos fly towards you: the old one grows to 1.5 times its size and fades out, the new one grows from 70% and fades in. |
| `Wipe` | The new photo is wiped on from the left, behind an edge that is soft (15% of the width). |
| `Iris` | The new photo shows through a circle that opens from the middle of the screen until the corners are inside it. |
| `Pixelate` | The photo turns into squares of the colour of their middle that grow (to 5.5% of the height at the most) while it is the old photo, the new one takes their place half way, and the squares shrink to it. |
| `Ripple` | Waves run out from the middle (1.1% of the height high, 12% apart) and bend the picture while the old photo dissolves into the new one. |
| `Cube` | The two photos are the front and the right face of a box (as wide as the screen, as high, and as deep as wide) that turns a quarter about its vertical axis, seen in perspective by a camera in front of it: the face that is turned away is darker, and the screen round the box is black. |
| `BlurDissolve` | The old photo blurs (the blur is a 70th of the height wide at the most), dissolves into the new one half way, and the new one comes into focus. |
| `DipToBlack`, `DipToWhite` | The old photo fades to black or white in the first half, the new one fades in out of it in the second. |

**How they are made.** `PushUp`, `PushDown` and `CrossZoom` are drawn by `FrameCompositor` as `Slide` and `Zoom` are: two pictures laid over each other. The other eight are done **pixel by pixel from the two pictures** by
`TransitionMixer`: while the change lasts the screen is put together twice (once for the old photo, once for the new one, each as it moves at that moment, on its card, with the black round it) and every
pixel of the change is worked out from the two. So the change begins on the old photo and ends on the new one exactly (a test checks every one of them at progress 0 and 1), and a photo that drifts keeps drifting
under the change. All the cores work at once and the functions are compiled fully optimized at the first call (no slow first steps). Measured on this PC for one step, without the two compositions (which cost
what an effect did before, 6 to 19 ms at full HD): at full HD `Wipe` 2 ms, `Pixelate` 2 ms, `DipToBlack` / `DipToWhite` 2 ms, `Iris` 4 ms, `Cube` 14 to 18 ms, `Ripple` 30 to 40 ms, `BlurDissolve` 25 to 35 ms; at 4K about
three times that for the dear ones (`Ripple` 75 to 85 ms, `BlurDissolve` 75 to 85 ms, `Cube` 45 ms), where they run at about 10 steps a second, not 60. The clock decides how far the change has come, so a slow
computer shows fewer steps and not a longer change. Two buffers of the size of the screen (8 MB each at full HD) are made for the first of these changes of a show.

**The turn of `Tilt`** is drawn by the compositor too: every pixel of the screen is taken from the place of the picture it falls on when the turn is undone (bilinear), and an edge that is less than a pixel inside is only
partly there, so the edge of a photo that is turned is smooth. It costs about 10 ms at full HD, which is what a magnified picture costs.

### The graphics chip

The steps of an effect that cost the processor most are drawn by the **graphics chip** (**Gpu** `True`, the default): Direct3D 11 pixel shaders, the same arithmetic as the processor's compositor and mixer, ported line for line
(`PhotoLiker.Effects\Gpu`: `GpuRenderer` and `GpuShaders`). It is the **first thing that is not done with the processor alone in the program**, and it is only used for what it does much quicker.

**What goes to the chip.** A step is drawn by it when a picture is turned (`Tilt`), moved by its depth (`Parallax`, `DollyZoom`), or the change is `Ripple`, `Cube` or `BlurDissolve`. Everything else (`Fade`, `Slide`,
`Zoom`, the pushes, `CrossZoom`, `Wipe`, `Iris`, `Pixelate`, the dips, the plain drift of `KenBurns`) stays with the processor: it needs 2 to 20 ms, which is less than the chip needs to give the picture back. The chip does not
show the picture itself: the window still draws everything else with GDI+ (the date, the names, the boxes round the faces, a playing video, the notice), so the picture the chip makes is **read back into memory** and
copied on the window as the processor's would be. That keeps all of that as it was; the price is the read back, which on this PC (Intel UHD 630, shared memory) is the larger part of what the chip costs.

**How it works.** Every frame of the show gets a **texture** (its pixels copied once to the memory of the chip) made on a thread of the pool **as soon as the frame is made**, while the effect is one that may use the chip, so the
first step of a change does not wait for it (5 to 17 ms for two pictures of full HD and of 4K) and the work of the next change is done before it. The textures are kept for as long as their frames live, within **384 MB**, and let go of with the frames (the oldest first when the
memory is short, never one that the step in hand uses). A step puts the layers together on the chip (one pass for each, added on black, with the same rules for a picture that only moves, is magnified, is turned
with a smooth edge, or is moved by its depth), then the change is mixed from the two pictures in one more pass (the blur takes its smaller copies from the mip levels of the two pictures, which the chip makes), and the result goes
through a staging texture to the window: the bitmap that GDI+ copies is a view of the mapped memory, so there is no copy in between. The device and the shaders (HLSL, compiled when the show is made: 15 to 40 ms) start on a
thread of the pool when the show is made and are used from the moment they are there.

**Measured** (real slideshow windows off screen, one paint mid-change with the picture captured into a bitmap, which costs about 20 ms at full HD and 50 ms at 4K by itself and is in every number; processor / chip):

| Step | Full HD | 4K |
|---|---|---|
| `Ripple` | 118 / 29 ms | 133 / 62 ms |
| `Cube` | 58 / 27 ms | 107 / 68 ms |
| `BlurDissolve` | 66 / 27 ms | 138 / 62 ms |
| `Tilt` (every paint while the photo moves) | 44 / 23 ms | 99 / 54 ms |
| `DollyZoom` | 47 / 24 ms | 106 / 53 ms |
| `Wipe` (stays with the processor) | 22 / 22 ms | 52 / 53 ms |

Taking the fixed 20 and 50 ms off, a heavy step costs the chip 3 to 9 ms at full HD and 4 to 18 ms at 4K, against 25 to 100 and 55 to 90 ms for the processor, and the processor is free for decoding the next photos while the chip works.

**When there is no chip.** The renderer is not started with the setting off, with no Direct3D 11 device (feature level 11.0, which every Windows 10 and 11 computer with a graphics driver has), or when the adapter is a **software** one
(WARP or the Microsoft Basic Render Driver, as a virtual machine has: it is no quicker than the processor's code, which is tuned for the purpose). If a step throws (a driver that resets, a device that is removed) the chip is turned off for the rest of the show and the processor draws that step
and all the next; nothing is seen of it. A build machine with no chip (the GitHub runner of the release has none) runs the tests of the processor's way; the tests of the chip itself ask for WARP, the software device that Windows has, and fail loudly if there is no Direct3D 11 at all. **Not seen on GitHub yet:** the release workflow has not run with these tests.

**How it is tested.** `GpuRendererTests` put 32 cases through the chip and through the processor's `FrameCompositor` and `TransitionMixer` and compare the pictures pixel by pixel: a picture only moved is **exactly** the
same; a magnified or turned one within 4 to 6 steps of 255 (the chip smooths in 1/256 steps like the processor, a little differently); each of the eight changes at five moments of the change, and exactly the first and the
second picture at 0 and 1; the depth layers; and the rules of the textures (made once, within their memory, from many threads at once, let go of when forgotten). `SlideshowGpuTests` run real slideshow windows: the heavy steps are
counted as drawn by the chip, the light ones are not, with the setting off or after a failed step the processor does it all and the change still ends on the next photo, textures are made ahead and let go of with their frames.
Breaking the code two ways (the chip never judged worth it, no textures made ahead) fails the tests each time. **Not verified:** a real full-screen window on a real 4K monitor (the numbers above are from windows
captured off screen), a driver that really resets under a show, mixed DPI and several monitors of different chips, and the memory of the textures over a very long show.

The library is Vortice.Windows (`Vortice.Direct3D11`, `Vortice.D3DCompiler`, MIT): managed wrappers of `d3d11.dll` and `d3dcompiler_47.dll`, which every Windows has, so nothing native is shipped with them (about 3 MB of managed DLLs).

### Depth parallax

The **Parallax** effect of the slideshow, and the same choice in the **Effect** box of [Generate Video](#generate-video), make a photo look like a little scene in depth: while it is shown the "camera"
goes sideways across it, and the near parts of the photo (a face, a flower) move against the far ones (the hills, the wall), as if the photo were real space. No two photos move the same way:
the direction, how much the camera leans up or down, and how far the photo is pushed in are drawn at random for each.

- **The depth.** A model works out for every part of the photo how near it is: Depth Anything V2 Small (Apache 2.0, 25 million weights), run on this computer with ONNX Runtime. Its file
  (`model.onnx`, 99 MB, the ONNX export of the `onnx-community` repository on Hugging Face at a fixed revision, checked against its SHA-256) is downloaded to
  `%LocalAppData%\PhotoLiker\models\depth-anything-v2-small` the first time it is needed, after asking: when a slideshow starts with **Effect** `Parallax`, or when `Parallax` (or `Portrait` or `DollyZoom`,
  which need the depth too) is chosen in the Effect box of Generate Video. Without it the slideshow moves the photos as Ken Burns does (the setting stays `Parallax`) and the <kbd>Down</kbd> / <kbd>Up</kbd> keys skip the effect. The float32 file is used
  although the 8 bit one is four times smaller: on a processor that one is 2.4 times slower (1.2 s against 0.5 s for a photo). On this PC (12 cores, four of them used) the depth of a photo
  takes 0.55 to 0.8 s. The slideshow works it out along with the frame, ahead of time, on its threads of the pool, so a photo is shown with its depth; choosing the effect while a show runs
  works out the depth of the photos that are ready already (the one that is shown moves like Ken Burns until the next change).
- **The movement.** The camera goes across the photo at an even speed for 2.8 s in the slideshow (the time the photo stays and the change that takes it off the screen). In a video a photo that
  is shown for 3 seconds or more goes the whole way across, a shorter one goes a part of the way, from the middle of it, so that the speed is the same for every photo and a photo of half a
  second does not jerk. A part of the photo of depth *d* (0 the farthest, 1 the nearest) is moved by (*d* − ½) times the shift: over the whole way the nearest and the farthest parts go
  5% of the longer side of the photo against each other (96 px on a full HD photo). The photo stays in the place it has on the screen (the black bars stay black) and what it shows moves
  inside it, magnified by 2.5% (a little more for a photo that is taller than wide) and pushed in by another 1.5 to 3.5% by the end, so that moving it never shows what is beyond its edge.
  The cover of a video does not move.
- **How it is drawn.** In the same compositor as the other effects (`FrameCompositor`), on all the cores. For the grid of the depth (about 500 points on the longer side) it works out how far
  each point is moved: the place the point is taken from is where it would be without the depth, moved by the depth found there, which is looked for in two steps (the depth to use is that of
  the place it comes from). The points of the screen between those of the grid are given their displacement by interpolation, and the colour is taken smoothly (bilinear) from the four points
  of the photo round the place. The edges between near and far things in the depth are softened by 2 points of the grid first: a picture that is moved by a cliff of depth tears along it into
  a ragged edge (seen at 1:1 on a 1080p screen; with 2 it is clean and still sharp, with 4 it begins to look soft). The first version worked every point of the screen out for itself and took
  20 to 30 ms for a frame at full HD and 65 to 80 ms at 4K; working the displacement out on the grid takes about half of that: **10 to 14 ms at full HD and about 40 ms at 4K** on this PC (the first
  frames of a run take twice that while the code warms up). The boxes round the faces (<kbd>F</kbd>) are placed as for a magnified photo, so with this effect they can be off by a few pixels.
- **In a video** ffmpeg is not given the photos as files: the frames are drawn here, 25 for every second of the video, and written to ffmpeg's standard input as raw pixels, which it encodes and
  adds the audio to as for any video, so the times, the cover, the repeat for the audio and the cut on the beat all work as they do without it. The next three photos are made ahead (read, and
  their depth worked out) while a frame is drawn and the one before it is written, and the depth of the last 400 photos is kept, so photos that play over and over for a longer audio are not
  worked out again. A photo that cannot be read is black for its time (the log says which), and one whose depth cannot be worked out is shown still. On this PC a video of four photos of 3 seconds
  at 960 × 540 took 6.3 s to make, twice as fast as it plays.
- **Checked.** On real photos (a cat, a cup of coffee, a rendered flower, a landscape with a sun) the frames at the start and at the end of a photo show the near part moved against the far
  one, with clean edges and the black bars unchanged. The tests of the compositor check the movement on made-up depths (and fail if its direction or the lookup of the depth is broken), the
  window tests run a real slideshow with a made-up depth and a real Generate Video window, and one test makes a real video with the real model and ffmpeg and looks at its frames.
  **Not checked:** a real full-screen slideshow by eye on a monitor (smoothness at 60 Hz, 4K at about 25 frames a second by the numbers), photos from the router, and a long video of hundreds of photos.

### The Portrait effect

The depth model of the [parallax](#depth-parallax) does one more thing: it lets a photo be **refocused**, as a phone does in its portrait mode. What is at the depth of the focus stays as it is,
what is nearer or farther is blurred (the more the farther it is from the focus), and what is far can be lost in haze.

**The Portrait effect** of the slideshow does that to every photo when its frame is made (with the face-aware drift of `KenBurns` on top). The focus is on the largest face of the photo
(the faces the search found; the middle of that face), else on the middle of the photo, so a photo of a person has the person sharp and the room blurred. It uses the depth model of Parallax
(asked for in the same way) and without it the show moves like Ken Burns. Choosing the effect with <kbd>Down</kbd> / <kbd>Up</kbd> while a show runs makes the photos that are ready again with the blur,
and choosing another takes it away (a blurred frame keeps no original). To refocus a photo by hand, and keep a copy of the result, see [Refocusing photos](#refocusing-photos).

### Looks, the card and the collage

Three settings of the **6. Slideshow** group dress the photos; all three are done to the pixels of a frame when it is made, on the pool threads, so a photo is shown as quickly as without them.

- **Look** grades the colours: `Vintage`, `Film`, `Sepia`, `BlackAndWhite`, `Cinema`, `Vignette`, `Grain`, `OldPhoto`, `Season`, or the table of a `.cube` file (`Lut`, see **LookFile**). `Season` goes by the date the photo
  was taken (the same date as the watermark; the months of the northern hemisphere: December to February winter, March to May spring, June to August summer, September to November autumn): cool and pale in winter, fresh in
  spring, warm and bright in summer, golden in autumn, and a photo with no date is left as it is. `OldPhoto` is sepia with the blacks lifted, dark corners, grain and a few scratches and specks of dust that are
  the same every time the photo is shown. A look is a few numbers (paler or stronger colours, contrast,
  a tint in the shadows and another in the lights, the black lifted and the white lowered, darker corners, grain; the grain is the same on all three colours, so it never colours a grey) and costs about
  20 ms for a full HD photo; the grain of a photo is the same every time it is shown. A `.cube` file is read when the show starts: `LUT_3D_SIZE` up to 129 (red changes fastest in the list) with trilinear
  interpolation, or `LUT_1D_SIZE`, with `DOMAIN_MIN` / `DOMAIN_MAX`; a file with a wrong count of colours, a number that is none, or a size out of range is refused with the number of the line.
  <kbd>L</kbd> goes through the looks while the show runs.
- **The tables that come with the program.** The installer (and the zip) puts twelve `.cube` files in the folder `Luts` beside `PhotoLikerUI.exe`, in the styles people use most: `Teal and Orange`, `Warm Vintage`,
  `Matte Fade`, `Soft Portrait Warm`, `Cool Green Film`, `Bleach Bypass`, `Cross Process`, `Golden Hour`, `Cold Night`, `Vivid Pop`, `Black and White Contrast` and `Black and White Soft Film`. They are 33 by 33 by 33
  tables, the project's own (MIT, like the program) and not copies of any pack: popular packs from other makers are not shipped because their licences usually do not allow it. They were made by the small tool
  `tools\LutGen` (a few lines of arithmetic for each look; `dotnet run` with that project writes the folder `luts\` of the repository again), and any program that reads `.cube` files can use them. To use one,
  set **Look** to `Lut`, click **...** in the **LookFile** row and choose it; to add your own, put more `.cube` files in that folder or choose them from anywhere. Reading a table takes about 25 ms and grading a
  full HD photo with it about 10 ms.
- **Border** `Polaroid` puts the photo on a warm white card: the photo is 84% of the card each way, with 4% above it, 8% at the sides and 12% below, a thin edge round it, and the date the photo was taken
  written in the margin in a handwriting font (Ink Free, else Segoe Script, Segoe Print, ...). The other borders are made the same way, on the pixels of the frame, and take the photo smaller (the same share
  each way, so it keeps its shape), so nothing is cut off:
  - `Frame`: the photo at 78% each way, a cream mat round it with a bevelled opening (a light line, and a little shadow along the top and left edge of the photo), and round that a gilt moulding with mitred
    corners, lit from the top left (bright above and at the left, dark below and at the right). No date.
  - `Film`: the photo at 80%, black bands above and below it with a row of rounded sprocket holes in each (as many as fit, evenly spaced), and the date stamped in orange in the lower right corner of the
    photo, as `'14  8  9` (year, month, day), in Consolas (else Lucida Console, Courier New), with a dark shadow so that it can be read on a light sky.
  - `Stamp`: the photo at 86% on cream paper with a fine line a few pixels outside it, the edge of the paper perforated with round notches (the black of the screen shows through them; none at the corners),
    and the date printed in capitals below the photo (`9 AUG 2014`, in Georgia, else Cambria, Times New Roman, dark red). A picture too small for the notches to be more than a pixel has none.
  - `Glow`: the photo at 86% on a dark ground, with a nearly white line along its edge and a glow that fades out from it, in the colour the photo has most of: the hues of its points, each weighted by how vivid
    and bright the point is, averaged round the colour wheel, made vivid (the sea glows blue, a field green); a photo that is nearly all grey, white or black glows a cool white-blue. No date.
  - `Shadow`: the photo at 86% with rounded corners on light grey paper that is a little darker towards the corners, with a soft shadow that falls down and to the right. No date.

  The photo is graded first, the border is not. The faces (<kbd>F</kbd>) and the drift of `KenBurns` go by the photo in the border; a photo in a border is not moved by `Parallax` (it drifts like Ken Burns
  instead). <kbd>B</kbd> chooses the next border while the show runs (none, the six borders in the order above, a border for some photos by chance). Making one takes 10 to 40 ms for a full HD photo, on the thread
  that makes the frame, ahead of the time it is shown.
- **Collage** puts two to four photos of one event on the screen at once. The photos that follow each other in the list make a **page**, as many as the setting says, as long as each was taken within six hours of
  the one before it (the dates are those of the index of the folder; a photo with no known date does not end an event; with no index the photos of a page are just those that follow each other); a photo that
  starts another event starts a new page, so a page can have fewer photos, and a photo alone is shown as it is. Two photos go side by side (one above the other on a screen that is taller than wide), three as one
  large and two small, four in a grid, each as large as its cell lets it be, with a gap of 1.2% of the height of the screen between them. A page is one step of the show: the timer, <kbd>Right</kbd> /
  <kbd>Left</kbd> and the random order all go by pages, a video follows the page of the photo it followed, and the show ends on the first photo of its page. The effects, the look and the border go by the page as
  a whole. The faces and the names (<kbd>F</kbd>, <kbd>N</kbd>) are not shown on a page. A photo of a page that can not be read leaves its cell black.
  **The collage can be changed while the show runs, without stopping it**: <kbd>2</kbd>, <kbd>3</kbd>, <kbd>4</kbd> (also on the number pad) choose two, three or four photos, <kbd>M</kbd> three, two
  and four in turn, <kbd>R</kbd> one to four photos by chance, the key of the collage that is on takes it away again, and <kbd>1</kbd> takes it away at once. The photos are divided into pages again and the show goes on from the page that holds the
  photo that is shown (the first photo of the page that was on the screen of the window; with several monitors the others follow it as at the start, or take random pages in the random mode); the new
  pages come with the effect as soon as they are ready, and the old ones stay on the screens until then. `Collage: Three` (and so on) is written in the corner. A show with fewer than two photos, or fewer
  pages than monitors, says `No collage` and is left as it was. How the keys left the collage when the show ended is the **Collage** setting from then on.

### Random looks, cards and pages

**Look**, **Border** and **Collage** each have a value `Random`, which leaves that one thing to chance for every photo of the show. It has nothing to do with the **Effect**: the effect `Random` only chooses the effect for
every change, and a Look, a Border or a Collage that is `None` stays `None` with it.

- **Look `Random`:** every photo gets a look of its own, any of the looks of the row (`None` too, so some photos stay as they are; `Lut` only when there is a table in **LookFile**; never `Random` itself), each as likely as the others.
- **Border `Random`:** one photo in three is put in a border, and which of the six (`Polaroid`, `Frame`, `Film`, `Stamp`, `Glow`, `Shadow`) is by chance too, each as likely as the others; the other two in three stay as they are.
- **Collage `Random`:** the pages hold one to four photos by chance, each size as likely as the others (a photo alone is shown as it is, and the rule about events, six hours, is the same as for the other collages).

The choice is made **for the file and for the show** (a number that is drawn when the show starts), not for the moment: a photo has the look and the border it had when it comes again (<kbd>Left</kbd> and <kbd>Right</kbd> go
back to the same pictures), and the pages are the same all through the show. A new show draws new ones. It is done when a frame is made, so it costs what the look and the border cost. The things that are not `Random` are
what they are set to, so `Look` `Sepia` with `Border` `Random` is every photo in sepia and some of them in a border. The keys reach them while the show runs: <kbd>L</kbd> goes on from `Lut` (or `Season` where there is no
table) to `Random` and then round to `None`, <kbd>B</kbd> goes `None`, `Polaroid`, `Frame`, `Film`, `Stamp`, `Glow`, `Shadow`, `Random`, and <kbd>R</kbd> chooses the random collage (the same key again takes it away, as with the others); the corner says
`Look: Random`, `Border: Random`, `Collage: Random`, the photos that are ready are made again, and what the show ended with is the setting from then on.

### Videos in the slideshow

With **UseVideo** on, the videos of the list are part of the show: the shown folder, or the results of a search (the **Photos** and **Videos** buttons of the search strip make them videos only, for
a slideshow of what a search found in them). The photos go on exactly as they did; a video is played **in between**, and when it is over the show goes on.

![A video in the slideshow: it plays over the whole screen, with the date it was recorded in the bottom right corner as a photo's date is](docs/images/40-slideshow-video.png)

- **Where it plays.** On the screen PhotoLiker is on, and only there: with **Monitors** set to `All` the other monitors keep their photos while the video plays (the photos change together again when
  it is over). A video that was shown in the window when <kbd>Alt</kbd>+<kbd>Enter</kbd> was pressed plays first.
- **Where in the show.** `OneByOne`: a video plays where it lies in the list, after the photo it follows, when the screen goes past that photo. `Random`: videos are drawn in as often as they are
  among the items, each once before any comes again. A list of videos only plays them one after the other (also in this order, or at random), on that screen.
- **What is played.** With `OnlyFoundTimeFrames` and the results of a search shown, the places the search found (the orange places of the viewer's strip), 2 seconds before to 4 after each; a search by
  date alone finds nothing in a video, so such a video is played whole. The date the video was recorded is written in the corner, as a photo's is.
- **Keys.** <kbd>Right</kbd> / <kbd>Left</kbd> skip a video that plays (and in a list of videos only go to the next / the previous one); <kbd>Backspace</kbd> goes back to what was shown before, a video too; any other key but <kbd>Esc</kbd> pauses the video (and the show), <kbd>Space</kbd> plays it on; <kbd>Esc</kbd> and <kbd>Alt</kbd>+<kbd>Enter</kbd> go back.
- **Sound.** The other programs' sound is turned down by **LowerOtherAudio** percent through the Windows mixer (every program has a volume of its own there) and put back when the videos are over
  or the show ends; a volume you changed meanwhile is left as you set it. With **MuteVideo** nothing is touched.
- **Captions.** With **ShowCaptions** on, the words that are said in the video are written at the bottom of the screen, centred, white on black, above the date: the line of the speech that covers
  the playing time, from 0.3 s before the voice starts to 1.2 s after it stops (the same lines as under the player of the viewer), up to four lines on two thirds of the screen's width, the rest
  cut with `…`. They come from the speech the index read, so **VideoSpeech** has to have been on while the folder was indexed; a video without it, or with no sound, shows none. They are written
  also when **MuteVideo** is on (the show is read, not heard), and in a part found by a search they appear while that part plays. The box is a plain black one, not see-through: the picture of
  a video is a window of its own, over which the program can only draw whole controls.
- **The player.** Videos are played by the same engine as in the viewer; if it has to be [downloaded](#videos), you are asked before the show starts. It is started before the first video so that
  the screen does not wait for it (the first start can take seconds).

## Videos

A folder of an old family archive holds videos next to its photos: the AVI of a camera, the MP4 and MOV of a phone. **SupportVideo** is on
in the [settings grid](#settings) by default (turn it off to have a folder look as it did before videos), and the videos of the folder are listed with its photos,
in the same order, also in the subfolders if **GoThroughSubFolders** is on. Which files are videos is the **VideoExtensions** row; the player is VLC's, so it plays
nearly every format there is. A folder that holds only videos works the same: open it as a folder of its own. Changing either row lists the folder again at once.

**What you see.** A video shows its poster picture (a frame from a tenth of the way in, at most 5 seconds in) with a round play mark and its length in the corner; its
thumbnail in the strip has a small play mark. The grid under the settings has a category **0. Video** instead of EXIF: **Duration**, **Frame size** (as it is seen: a phone
video held upright is stored sideways, and the row says so), **Frame rate**, **Video codec**, **Audio**, **Bitrate**, **File size**, **Recorded**, **Date from** and **File dates**
(and **Location** and **Encoder** where the video has them). **Recorded** is the date the camera or phone wrote into the video, by the same rules as for photos
(see [Photo search](#photo-search)); a Canon camera writes its own clock, a phone writes UTC, which is shown as local time. **File dates** shows the dates of the file next to it:
a copied file is created when it is copied, so it is often days younger than the recording (`≠ Recorded`).

**Changing the date a video was recorded.** The **Recorded** row can be edited, like the date rows of a photo: type a date (`2015-05-01 14:30:00`, `01.05.2015 14:30`, a day alone is
taken at noon) or press the `...` button of the row and pick one. The date is written into the video where it keeps it (MP4, MOV, M4V, 3GP: the creation time in the movie and track headers;
AVI: the `IDIT` chunk a camera writes; the size of the file and every picture and sound stay as they are) and **the created and modified dates of the file become the same moment**.
The catalog of the videos is told, so the video keeps its moments and its speech. A video that has no place for a date (Matroska, MPEG, WMV, an AVI with no `IDIT` chunk) gets the dates of its file
only, and the status line says so; a date such a video already says inside is not touched, and the program still goes by it. The copies in the Liked and group folders get the new dates and names,
as for a photo. A video that is playing is let go of first. There is no Undo for a single edit (type the old date back); the **Align dates** tool does the same for many videos at once, keeps a log and can undo.

![A video in the viewer: its poster picture with the round play mark and the length in the corner, the video's thumbnail with a small play mark in the strip, and the 0. Video category in the grid](docs/images/34-video-poster.png)

**Playing.** <kbd>Enter</kbd>, or a click on the poster, puts the player over the picture; under it are the play / pause button, where you are (`0:12 / 1:17`), a slider to go
anywhere (click or drag), a **Go to** box where you type a time and press <kbd>Enter</kbd> (`83`, `1:23`, `1:02:03` or `1m23s`), a mute button and the volume. A click on the
picture pauses and plays. The keys are in the [table above](#keyboard-and-mouse): <kbd>Enter</kbd> pauses, <kbd>Shift</kbd>+<kbd>Left</kbd> / <kbd>Right</kbd> go 5 seconds and
<kbd>Ctrl</kbd>+<kbd>Left</kbd> / <kbd>Right</kbd> 30 seconds, <kbd>Ctrl</kbd>+<kbd>Up</kbd> / <kbd>Down</kbd> change the volume, <kbd>Esc</kbd> goes back to the poster. Going to
another item of the list stops the video. The first start of the player after an installation can take ten seconds or more while the virus scanner looks at its files; it starts in the background as soon as a video is shown,
and the bar says **Starting the video player...** until it is ready. If it cannot start at all, the video is opened in the program Windows plays such files with.

![The player over the picture: play / pause, 0:08 / 0:12, the slider, the Go to box, the mute button and the volume, and the keys in the status bar](docs/images/35-video-playing.png)

**Searching the videos.** With **SupportVideo** on, **Update index** goes through the videos after the photos, with the same model and the same Stop button. ffmpeg takes a picture out of each
video every two seconds (the key frames only, where a video has them: 60 times faster than playing it) and the model looks at it; a picture that is no longer like the last one kept becomes a
**moment** of the video (about one in three, with a small picture of it and the faces in it, found with the same models as in photos), and the rest are dropped. The search box then searches
photos and videos together: words ("a cat"), a person ("Mom", or "Mom and Dad"), a date ("September 2009"), or any mix, and the result is one list, the better fits first. A video is in it
once, and the viewer shows where it fits: under the picture is a strip of the moments of the video, the ones the search found marked in orange, and the slider has orange ticks at the same
places. <kbd>Enter</kbd> (or a click) plays from the best fitting place, a click on a picture of the strip goes there, and <kbd>.</kbd> / <kbd>,</kbd> go to the next / the previous place that
was found (without a search, the next moment of all). Two buttons in the search strip, a picture (**Photos**) and a video camera (**Videos**) (there while **SupportVideo** is on; hold the pointer over one for its name), choose what a search looks through: both on is the default, **Photos** off searches the videos only ("a cat" among
the videos), **Videos** off the photos only; the last one on cannot be switched off, the choice is kept with the folder, and a search that is shown is run again when it changes. The precision slider works on videos too; a picture out of a video has to fit a little better than a photo to count, because motion blur and
compression make words match by chance more often (on clips with no cat in them, "a cat" scored as high as a photo needs to). A person is found by the faces in the moments, with the examples from
the photos: a video is searched for people from the photos you named. On the real clips this was made with (a Canon camera, 640 x 480): 144 seconds of video took 19 seconds with faces.
Switching the search model makes the moments again with the new model, like the photos.

![The search strip with SupportVideo on: the status says 8 photos and 2 videos with 6 moments, and the Photos and Videos buttons stand next to the faces and people icons](docs/images/38-search-strip-video.png)

![The results of the search "birthday cake": one video, with the strip of its moments under the picture and the moment that fits best marked in orange](docs/images/36-video-search.png)

![The same video playing from the best fitting place, 0:04 / 0:12: the slider has an orange tick there](docs/images/37-video-search-playing.png)

**What is said.** Turn **VideoSpeech** on (it is off by default) and **Update index** also turns what is said in the videos into text, on this computer: Whisper (whisper.cpp), the **small** model
(465 MB, downloaded the first time after asking), reads the sound of each video, a video with no sound worth reading (digital silence) is skipped, and what is heard is kept with the time of each
sentence. It takes about a third of the length of the speech: 3 hours of video in about an hour; it continues where it stopped. A word that you type is then looked for in what is said, in whatever
form it was said (<q>лошадка</q> finds <q>лошадку</q>), also when the sentence was cut in two by the model, and a video where it is said comes before the ones that only look right. The words are
shown in a line under the player while the video plays. The text is the model's guess: it is good with adult speech and poor with children's and with noise (a song is written as its words), and the
**SpeechLanguage** row (`ru`, `uk`, `en`, or `auto`) helps it when the family speaks one language: left to find the language itself (`auto`), the small model takes a short or noisy video for Norwegian, Japanese, Javanese or Korean and writes nonsense (about a fifth of the videos of a real Russian-speaking library). With a language set, **Update index** also hears again the videos that were heard as another language; it asks first, with how many videos and how long they are, because that replaces their text (so a language changed for a try cannot replace the good text of a whole library), **No** reads only the videos not read yet, and a run that is stopped continues where it stopped. **SpeechModel** chooses `tiny`, `base` or `small`. Nothing leaves the computer.

**Which videos were found by what is said.** A video found in its speech carries a teal **speech bubble** on its thumbnail in the list at the side (hold the pointer over it to read the words), and the
status line says how many of the videos were found that way. In the viewer the places found in the speech have a speech bubble on the strip and a teal tick on the slider, while what the pictures found stays
orange; hold the pointer over a moment of the strip, or a place on the slider, to read what is said there. The line under the player shows only while somebody is speaking, and only for videos whose speech
has been read: **Update index** reads the rest, a folder after a folder (it goes by path, so a library is read in that order, and a video not read yet is found by its pictures only).

**More than one model.** The text is kept for each speech model apart (`tiny`, `base`, `small`): changing **SpeechModel** never replaces what another model wrote. **Update index** with a new model reads
every video again for it (the whole library, with the model downloaded first), and going back to the old model costs nothing, its text is still there. The words the viewer shows under the player
and the slideshow writes as captions (**ShowCaptions**) are those of the model set in **SpeechModel** if it heard anything in the video, else of the model that heard the most (a tie goes to the smaller
name). So a weaker model that was tried on a video does not take its captions over from the one that is set. The word search and the table (below) look at the set model only.
(The words are searched in the text whichever search model is chosen; for a query in Russian or Ukrainian the pictures are best searched with the XLM-R model of the [photo search](#photo-search).)

**The table of what is said.** The **Video speech** button of the toolbar (a video frame with a speech bubble; it is there while **SupportVideo** is on) opens a table of every video the catalog
knows (all the videos below the folder, whether the list shows the subfolders or not): its path below the folder, its length, **when it was recorded** (the date and time, as dates are written everywhere in
the program), where it stands (**With speech**, **Nothing heard**, **Not read yet**, **No sound**, or a failure), the language it was read as, how many moments it has, and what is said in it. A click on a column
title sorts by it (a second click turns the order round; **Recorded** goes oldest first, then newest first, and a video with no date that can be believed is left blank and is always last, so it is never
mistaken for the oldest or the newest). The **Models** column lists the models that have heard the video, each with how many stretches of speech it found (`base (2), small (1) ✓`); the tick marks the
model whose words are the captions of the video (see above). The **Model** box next to the status box chooses the model the table is *of*: its text, its status (what that model has not heard is
"Not read yet") and its language; each model in the box is followed by how many videos it has speech for, and the tick does not move with it, it follows the **SpeechModel** setting. **Hear again...**
uses the model that is chosen, and the question names it; so does the right-click item **Hear again with the model**, which lists the three models: it turns the table over to the one you pick and asks
for the language, so one video (or a few) can be tried with another model without a run over the whole library, and only that model's text for them is replaced. The **Find** box keeps the videos whose path or words
contain what you type, and the box next to it keeps one status. Select a video and under the table are its moments (the small pictures, a speech bubble on the ones where something is said; hold the
pointer over a picture to read the words) and the words with their times; a click on a moment selects the words said there. A double click (or <kbd>Enter</kbd>) plays the video in the program Windows
has for it, and the right-click menu has **Open**, **Show in File Explorer** and **Hear again in another language...**. That asks for the language (one of the 99 the model knows, or `auto`; the
one set in **SpeechLanguage** is the first offer) and hears the selected videos again; **Hear all again...** does it for every video that has sound, which takes a third of their length, so for a whole
library hours: a bar shows how far it is, with a **Stop** button. The text of a video is replaced when its new text is ready, so a run that is stopped leaves the rest as they were. The language is kept as
you chose it, so **Update index** with the same language in **SpeechLanguage** does not hear them again (with another one it asks first, as above). While **Update index** runs the videos cannot be heard
again: both write the same catalog. **Export to Excel...** saves every video, also the ones nothing is known of, as an `.xlsx` file with two sheets: a row for every video (path, length, recorded, status,
language, moments and their times, the whole text) and a row for every stretch of speech (path, start, end, text), which is the one to filter and search in. An Excel cell holds 32,000 characters, so a
longer text is cut there. The file is written whole or not at all, and a file that Excel has open says so instead of being replaced.

**Saving a picture of a video.** <kbd>Ctrl</kbd>+<kbd>S</kbd> saves the picture the video shows now (the first one, if it is not playing) as a photo in the Liked folder: full size, named after the
video and the place (`MVI_4069 1m23s.jpg`), with the date it was recorded at that place as its date taken, so it is a photo like any other.

**What works on a video, and what does not.** <kbd>Space</kbd> likes it, a group key sorts it, <kbd>Delete</kbd> moves it to the `Deleted` folder (a video that is playing is let go of first),
<kbd>Ctrl</kbd>+<kbd>C</kbd> copies the file: all as for a photo. The [slideshow](#videos-in-the-slideshow) (with **UseVideo** on) and [Align dates](#aligning-file-dates) take the videos along;
rotating, duplicates, "More like this" and Generate Video work on photos only for now: the videos are left out of them.

**Where it keeps what it knows.** What ffmpeg reads from a video (its size, length, codec and dates), its poster picture, its moments (with their pictures, vectors and faces) and what is said in it
are kept in a catalog of their own, `video-<folder>-<hash>.db`
next to the photo index in `%LocalAppData%\PhotoLiker\index`: a separate file, so the photos and the videos never get in each other's way. A video is read when it is first shown and not again
until the file changes: on a router, 24 videos of a Canon camera took 9 seconds the first time and 17 milliseconds the second. The catalog is a cache: deleting it costs nothing but that time.

**The video player is downloaded.** The engine that plays videos (VLC's libvlc, LGPL 2.1 or later) is not in the installer or the zip of a release (23 MB of the installer): the first time **SupportVideo**
is turned on, or a video is played, the program says how big it is and where it comes from, and asks. Yes downloads it once, with the progress in the status bar, into
`%LocalAppData%\PhotoLiker\libvlc\<version>` (40 MB from the releases of this project on GitHub; if it is not there, 83 MB, the same files, from VideoLAN's own server). A download is used only if it is the file whose
SHA-256 the program knows, and the folder is made whole or not at all. No means that videos open in the program Windows plays them with, and the question comes again when **SupportVideo** is turned off and on. When it was turning **SupportVideo** on that started the download, the folder is listed again once the player is there (as <kbd>F5</kbd> does); a download started by playing a video does not interrupt the video.
A build from the source, and an installer made with `installer\build-installer.ps1 -BundleVlc` (for a computer with no internet), have the engine in `libvlc\win-x64` next to the program (86 MB) and download nothing.
`installer\pack-libvlc.ps1` makes the zip for a new version of VLC (and the list of its files, `PhotoLiker.Video\libvlc-files.txt`); it is attached once to a pre-release named `libvlc-<version>`. Its licence and the place to get the source of VLC are in `libvlc\VLC-NOTICE.txt`.
## 3D models (STL)

STL is the file a CAD program writes when it saves a 3D model, and a slicer reads before it prints it. **SupportModels** is on in the [settings grid](#settings) by default (turn it off to have a
folder look as it did before models), and the STL files of the folder are listed with its photos, in the same order, also in the subfolders if **GoThroughSubFolders** is on. Which files are
models is the **ModelExtensions** row (`.stl`: no other 3D format is read). A folder that holds only STL files works the same. Changing either row lists the folder again at once. Binary and text
STL files are read, also several solids in one text file; a file that is neither says so in the status line instead of showing an empty picture.

**What you see.** The thumbnail in the strip and the picture in the viewer are the model, seen from the front right and a little above, light blue-grey on a dark stage (the same in the dark and
the light theme: it is a viewport, like the player of a video). The grid under the settings has a category **0. 3D model** instead of EXIF: **Triangles**, **Size** (X × Y × Z in millimetres),
**Volume**, **Surface area**, **Format** (binary or text), **Model name** (what the file calls it), **File size** and **File dates**, and **Skipped triangles** when the file had some that are not
numbers or were cut off. An STL file does not say what unit its numbers are in; like the programs that print it, Photo Liker reads them as millimetres. The volume is right for a closed surface;
for one with holes it is only what the part that is there encloses.

**Turning it.** The model is drawn at the size of the viewer, and the mouse turns it as in a CAD program: the **left button** turns it about its middle (Z is up, as a CAD program writes it), the
**right** or the **middle button** moves it, the **wheel** zooms about the point under the pointer (no <kbd>Ctrl</kbd> needed), a **double click** starts over. The buttons in the top right corner
look at it from the front, the back, the left, the right, the top, the bottom and from the corner it is first shown from (**Iso**), and **Wireframe** draws the edges of the triangles over it (the
ones that can be seen, not those behind the surface). The three lines under the buttons are the axes: X red, Y green, Z blue. While the mouse is moving, the model is drawn from a part of its
triangles (at most 80,000), so that it follows the hand; when the mouse rests for a moment, it is drawn whole, with smooth edges. The check mark of a liked model, the folders of its copies, the
group list and the date are drawn over it as over a photo.

**Without a graphics card.** The drawing is done on the processor by Photo Liker's own renderer (a depth buffer, flat shading with two lights, an orthographic camera; the project
`PhotoLiker.VectorFiles`), so there is nothing to install and nothing that depends on the card. A model of a million triangles is drawn whole in a fraction of a second. A model is held in memory with
its triangles (36 bytes each, counted in the budget of the photo cache like the pictures of photos), and the photos next to the shown one are read ahead as usual, so a folder of very big models fills
the cache sooner: a smaller **CacheSize** helps.

**What works on a model.** It is liked (<kbd>Space</kbd>), put in groups, copied (<kbd>Ctrl</kbd>+<kbd>C</kbd> puts the file and the picture as it is shown on the clipboard), deleted and moved like a
photo, and **Save** makes a copy of the file as it is. The tools that work on the pixels of a photo do not work on it and say so (Draw, Trace bitmap, Telegram sticker, Colorize, Refocus, Rotate, Scan
manuscripts); the search, the slideshow, Make a book, Generate Video and the index use the photos (and videos) of the folder only.

**Photo Liker for `.stl` files in Windows.** The **STL files** button of the toolbar (a blue cube with a green check mark, next to the context menu button) puts Photo Liker in the list of programs
Windows offers for `.stl` files and opens the **Default apps** page of Windows Settings, at Photo Liker's own page. Windows keeps the choice of the default to the person (since Windows 8 a program
cannot make itself the default: the choice is stored under a hash that only Windows' own Settings can write), so the last click is yours: pick Photo Liker for `.stl` there; or in Explorer right-click
an STL file, **Open with**, **Choose another app**, Photo Liker, **Always**. After that a double click on an STL file starts Photo Liker on the folder of the file, at that file (also in a folder where
**SupportModels** is off: the file you asked for is shown, and the setting is turned on). The button is lit when Windows' choice is Photo Liker; when Photo Liker is in the list already, a click asks
whether to open **Default apps** again or to take it out of the list. Nothing needs administrator rights: everything is written under the current user (`HKCU\Software\Classes\PhotoLiker.StlFile`,
`Applications\PhotoLikerUI.exe`, `Software\PhotoLiker\Capabilities` and an entry each in `RegisteredApplications` and `.stl\OpenWithProgids`), and the uninstaller removes all of it. Any other file Photo
Liker is started with (a photo, a video) opens the folder it is in, at that file, in the same way, so Photo Liker can be picked in **Open with** for those too.

## Big folders open at once

Listing a folder on a network share costs a round trip per subfolder, however few photos each holds: 6.6 seconds for
16,000 photos in 985 folders on a router, minutes for a big archive. So the list is kept. The first time a folder is
opened it is listed (a little faster than before: four folders at a time), and the list is saved on this computer, in
`%LocalAppData%\PhotoLiker\listing`, one file per folder and set of settings (625 KB for those 16,000 photos). From then
on the folder opens from the saved list in a fraction of a second, and is checked for changes while you already look at
the photos.

The check asks every subfolder for the time it last changed: one short question each (a router answers in about 1.5 ms),
instead of a listing. A folder's time moves when something is created, renamed, moved or deleted in it. The folders whose
time differs are listed again, and new subfolders are found through their parent. When the check ends, photos that came
or went are in the list or out of it, the photo you are looking at stays where it is, and the status bar says what was
found:

> Loaded 16,337 photos from 'Y:\OldFotik\Photo'. Checked for changes in 1.5 s: 2 added.

For the 16,000 photos above that is 1.5 seconds in the background where it was 6.6 in front. If the folder cannot be reached
(a share that is off) the saved list is shown and the status bar says so.

What the check does not see is a photo that another program changes in place: the time of a folder does not move when a
file inside is rewritten. For an archive that is only touched with PhotoLiker that does not matter. <kbd>F5</kbd> lists
the folder from scratch, and **Align dates**, **Find duplicates** and **Remove empty folders** do the same themselves after
they changed files. Photos that you delete with <kbd>Delete</kbd> are taken out of the saved list by the app.

Changing **SortOrder** only puts the saved list in another order. Another **Extensions**, **GoThroughSubFolders** or
**LikedFolder** (the liked folder is left out of the list) is another list, made the first time it is used. The saved lists
are only a cache: they can be deleted at any time, and the folders are listed again.

## EXIF and GPS

The grid below the settings shows the metadata of the shown photo in categories: Image, GPS Decoded, EXIF, Thumbnail, and
the tags PhotoLiker has no name for under Unknown. The *All Metadata* row under Debug holds everything as text. Select a row
and the pane under the grid explains the tag: what shutter speed or ISO means, what the numbers of *Flash* or *Orientation*
stand for, which date PhotoLiker takes as the date of the photo.

GPS tags are decoded into decimal and degree/minute/second coordinates, altitude, speed and the UTC time. When the photo has a
position, the **Map Link** row and the **Maps** link at the right of the status bar open it in Google Maps.

![The metadata grid with the decoded GPS data](docs/images/10-metadata-gps.png)

Dates are shown with the month as a word, `14 Aug 2025 09:12:07` (the month is English whatever the language of Windows), in
the grids and in the dialogs below; the file itself keeps them the way EXIF writes them, `2025:08:14 09:12:07`. The format is
set in one place, `DateText` in `PhotoLiker.Core`.

The **File Date** row (in the Image rows, right after *Date Last Saved* when the photo has that tag) is not EXIF: it is the
date of the file on the disk, created and, if different, modified. It ends with `(= Date Taken (Original))` when the file has the
time of shooting that the camera wrote into the photo and with `(≠ Date Taken (Original))` when it has not (a copied file gets
the day of the copy); the note names the row it was compared with, and that one is never *Date Last Saved*.

**Editing the dates.** In a JPEG the date rows of the grid can be edited: **Date Taken (Original)**, **Date Time Digitized**,
**Date Last Saved** and **File Date**. Type a date (`2015-05-01 14:30:00`, `01.05.2015 14:30`, `14 Aug 2025 09:12:07`; a day alone is
taken at noon; always day first or year first) or press the `...` button of the row and pick one. The photo is saved with it: a new
*Date Taken (Original)* is also given to the dates of the file, the other EXIF dates change only themselves, and *File Date* sets
created and modified both and nothing inside the photo. A photo that has no Date Taken shows `(none)` in that row, and typing a
date there adds one (its Exif block grows a little). The copies in the Liked and group folders follow, as with Rotate, and the
search index takes over the new date. Rows of a PNG or another kind of file are read-only.

Two EXIF dates look alike and are not. **Date Taken (Original)** (in the EXIF rows) is when the picture was shot. **Date Last Saved**
(in the Image rows, EXIF's `DateTime`) is when a program last saved the photo: a photo that was turned or edited in Windows Photo
Viewer shows that day there, months after it was shot. Everything in PhotoLiker (search by date, the order of the list, Align dates) goes by the first.

## Aligning file dates

A file that was copied from a card, a phone or an old disk has the day of the copy as its created date, and the date of the
photo only sits inside it (EXIF). The **Align dates** button of the toolbar sets the dates of the files to the date taken, so
that Explorer, other programs and the order of the list (**SortOrder** goes by the created date) agree with the camera.

![The Align dates dialog: 7 photos will change, each with its date taken, the created and modified dates now, and what would be set; the ticks, the filters and the buttons are under and over the list](docs/images/30-align-dates.png)

The dialog looks at the folder first (it reads only the start of each file, so it takes minutes for tens of thousands of photos
even on a network drive, and can be stopped) and shows, before anything is touched, how many photos will change and which:

- **Will change** lists each photo with its date taken, its created and modified date now, and what would be set; **Already
  match**, **No usable EXIF date** and **Unreadable** list the others. The counts and the list follow the ticks at once.
- The ticks are *File created date* and *File modified date* (on) and *Dates inside the photo too* (off). With the last one on,
  the other two dates inside the photo (Date Time Digitized and Date Last Saved) are made equal to Date Taken (Original). They are overwritten
  in place (a date has a fixed size), so the file does not grow and the picture is not touched.
- A photo can be taken out of the run: select it, then <kbd>Space</kbd> or the right-click menu *Leave out of this run*.
- A **double click** on a row opens the photo in the program Windows has for it (the right-click menu also has *Open* and *Show in
  File Explorer*, which opens the folder with the file selected), to look at it before deciding. This works while a run is in progress too.
- **Videos.** With **SupportVideo** on, the videos of the folder are looked at too: the date a video says it was recorded (read from its header with ffmpeg, kept in the video catalog, and believed by the
  same rules) is its date taken, and its file dates are set to it. A video has no EXIF, so *Dates inside the photo too* is for photos only: a video is the same byte for byte after a run,
  **unless you give it a date with Use a date...** (below) and leave the tick that writes the date into the file on. Then the date it says it was recorded is overwritten in place, where its
  kind keeps one: the movie header of an MP4, MOV, M4V or 3GP (the creation time, UTC, also in the tracks that had one) or the date chunk of an AVI (in the form the camera wrote it). Nothing
  else moves: the size stays, and no picture or sound is touched. A video of another kind (MKV, MTS, MPG...) or an AVI without a date chunk only gets its file dates, and the question says
  how many. **Undo last run** puts the old bytes back. The catalog of the videos is told the new date of change (and, for a written video, the new date recorded; its moments and speech stay),
  so that **Update index** does not analyze them again.
  The first look reads the header of every video that has not been read (about 0.4 seconds each over a network share, a few at a time).
- Only the date the camera wrote is used, and only if PhotoLiker believes it (see [Photo search](#photo-search): not before
  1900, not in the future, not a camera that lost its clock). A photo without such a date is listed under **No usable EXIF
  date** and left as it is, unless you give it one (next list). The date of the camera has no time zone, so it is taken as the
  time of this computer.

**Photos without a usable date.** Select some of them (or none, for all) and press **Use a date...** (<kbd>Enter</kbd>, or
the right-click menu). It asks where their date taken comes from, and shows for each answer how many of the photos have one
from there, and what it would be. The same button dates **any files you select**, also ones that already have a usable date
(say, some videos or a few photos that must follow another rule than the rest): the date you choose replaces the one the file
has, and the file is then changed like the others. With nothing selected it is for the photos that have no usable date:

- *The date the photo has: I know it is right*: the EXIF date that looks like a camera that lost its clock but is real, a
  photo of New Year's night in a folder `2016-01-01`; for a file that is dated already, the date it has;
- *The date in the name of its folder*: a day in the folder name (`2015-05-01`, `20150501`, `01.05.2015 Anna`), the innermost
  folder that has one, at the time of day the photo has, or at noon (a folder called `2015-05` has no day and gives none);
- *The date of the file*: when it was created, else changed. For a photo that was copied this is the day of the copy, which
  the dialog says. A file date that is not believed otherwise (before 1995, a card whose clock was reset) is used too, when no
  believable one is there: you chose this source for these files. For a video whose recorded date is wrong and whose file dates are right, this
  is the way to make the date it says agree with the date of its file;
- *The exact modified date of the file*: only when the file was last changed, exactly as it is (no look at the created date, no
  doubt about the year). For an archive that was copied: every file is *created* on the day of the copy, but the *modified* date
  went along with it and is the right one. With the default ticks the created date of the file becomes the modified one, and the modified date stays as it is;
- *This date*: one you type.

![The question of Use a date: the selected photo, the date in the name of its folder chosen with the example it would get, and the tick that writes the date into the photo](docs/images/31-use-a-date.png)

The photos then count as having that date taken: they move to **Will change** (marked "(given)") and are changed like the others,
with the file dates set to it, and, if *Write it into the photo as its Date Taken (Original)* is ticked in the question (it is by
default), the date written into the photo as its Date Taken (Original): replacing the date that was not believed, or added to a
photo that has none (no EXIF at all, or no date in it), whose Exif block then grows a little and whose file is written anew. That
makes the date a date of the photo itself and not only of its file. **Undo last run** takes it out again: the log keeps the old block
of the photo. The copies in the Liked and group folders get the new dates and, as the size of the photo changed, the new id in
their names. Without the tick a photo that has no place for a date inside it only gets its file dates, which is also the date the
app goes by for it (the date of its file). "Forget the date given" in the right-click menu takes a date back; a given date is
not kept after the dialog closes, and the run is logged and can be undone like any other.

**Change N photos** does it. Things that go along:

- Every run writes a log (`photo-liker-datefix-<date>-<time>.jsonl`) in the photo folder, before the first file of each hundred is
  touched. **Undo last run...** puts the dates (and the dates inside the photo) back from it; a photo that was changed after the
  run, or whose date was changed again, is left alone and counted.
- The copies of a changed photo in the Liked and group folders get the same dates. A copy is matched with its photo by the id in its
  name, which comes from the size and the date the photo had when it was copied, or else by size and date.
- If the folder is indexed, the index is told that the photos are the same ones: without that, "Update index" would take every
  changed date for a changed photo and analyze it again. (Stop indexing before using the button.)
- The dates are read back after writing. A network drive that does not keep the created date is reported, not ignored.
- The folder is listed again afterwards, so the list is in the new order and the **File Date** row is up to date.

## Removing empty folders

Moving and deleting photos leaves folders behind, and Windows leaves a thumbnail cache (`Thumbs.db`) in the ones it showed. The
**Remove empty folders** button of the toolbar lists the folders of the photo folder, at any depth, that hold nothing of use:
nothing at all, or only thumbnail files (`Thumbs.db`, `ehthumbs.db`, `desktop.ini`, `.DS_Store`, `._*` stubs of macOS), or only
other folders like that. Every folder is ticked and nothing is deleted until you press **Remove N folders**.

![The Remove empty folders dialog: four folders ticked, each with what is in it (nothing, an empty folder, Thumbs.db), and the Unreadable photos list as the second choice](docs/images/32-empty-folders.png)

- The rule is strict: any other file, whatever it is, keeps its folder and every folder above it. A folder that can not be read
  is not guessed at. A link to another folder, the `Deleted` folder, the Liked folder with its group folders, and NAS or system
  folders (`@eaDir`, `#recycle`, `$RECYCLE.BIN`) are left alone, and so are the folders that hold them. The photo folder itself is never removed.
- Unticking a folder unticks the folders above it (they could not go without it); ticking a folder ticks the ones inside it.
- A **double click** on a row opens the folder in File Explorer (also *Open in File Explorer* in the right-click menu), to see what is in it before it is removed. It does not change the tick.
- The thumbnail files are deleted with their folder, the folder is deleted without recursion (a folder that got a file since
  the list was made stays, and is reported), and the folders inside go before the folder around them.
- Nothing can be undone here: there is nothing in these folders to bring back, and a missing folder is made again when needed.

**Photos that can not be read.** The second list of the dialog, *Unreadable photos*, holds the photos that no program can show:

- the ones the [search index](#photo-search) could not decode (a damaged or cut-off file: "The image header might be corrupted"). These
  are the "unreadable" of the index status, and they are only as many as the indexer has got to, so index the folder first;
  they are taken from the index, so listing them reads nothing from the (possibly slow) drive;
- empty files (0 bytes) with the extension of a photo, found on the same walk of the folders.

Unlike a thumbnail cache, a photo may still be worth something to another program, so the list starts **unticked**; double click
a row to look at it, tick the ones to go (*Tick all* ticks them all) and press **Move N to Deleted\Unreadable**. They are moved, not
erased, with the path they had, like every deleted photo, and the search index forgets them; to bring one back, move it up again in File Explorer
(to erase them for good, empty that folder). A folder that held only such photos is empty afterwards: press *Look again* to find it. Moving is
not offered while the folder is being indexed. Photos in the `Deleted` and Liked folders are left out.

## Finding duplicates

Photos get copied: a card into a folder named for the day, the same card again, a folder of discards. The **Find duplicates**
button of the toolbar finds photos that show *exactly the same picture* in different folders, keeps one of each and moves the other
copies to `Deleted\Duplicated` inside the photo folder, with the path they had, so a copy goes back by moving it up again.

**How they are found.** The name plays no part (a renamed copy is a copy; two cameras that both count to `IMG_1234` are not).
Neither does what is written around the picture: a JPEG has a header (EXIF, XMP, a thumbnail) in front of its picture data, and a
program that writes a rating, a keyword or a date changes the header, often without changing the size of the file. Two copies of
one camera photo are then not the same *file*, but they are the same photo, so the comparison is of the picture data after the
header. Only files with the same size can be the same, and the folder listing says that for free, so only those are looked at, by a
fingerprint of three blocks of 64 KB of the picture data (the start, the middle and the end), which takes minutes for tens of
thousands of photos even on a network drive. Tick *Compare all of the picture* to read all of it instead: much slower, no doubt left. The
sample can miss two photos that are the same everywhere but between the blocks; the unit tests show that case. A group whose
metadata is not the same in all copies says so in the list ("metadata differs from the others"): the copy that stays keeps
its own, so look at those if you rated or tagged photos in a folder that loses. A file that is not a JPEG is compared as it is.
Subfolders are always included, and the photos in a folder called `Liked` or in a group folder (`A - Group ...`) are left out: they are copies on purpose.
A copy whose metadata has another *size* (an XMP block that was added to one of them) is hidden from a comparison of sizes; tick
*Also look at photos that only share their name with another* to look at those too: it reads more files, and the name is only
what picks the photos to look at, the picture decides.

**Which copy stays.** The folder decides, the way you would have sorted them by hand:

- a folder **named for a date** (`2014-11-23`, `20141123`, `23.11.2014`, `2014`) or **with a name of its own** (`Natasha's camera`,
  `Crete trip`) beats a folder that only holds what the camera called the card (`107_2311`, `135___07`, `314CANON`, `100NIKON`);
  what all the copies have in common (the folder `Photo` that every photo is in) counts for nothing;
- anything inside a folder called `Deleted` (or `Duplicated`, `Trash`) loses, and among copies that are all in such folders the better name still wins;
- between copies in equally good folders, the one whose file name is not that of a copy stays: `IMG_5407 - копия.JPG`,
  `IMG_5407 - Copy.JPG`, `IMG_5407 (2).JPG` and `Copy of IMG_5407.JPG` move, `IMG_5407.JPG` stays (the folder still counts first);
- the copies that still tie (two date-named folders, two card folders) are left to you, and are never moved until you choose.

![The Find duplicates dialog: three groups of identical photos, the copy that stays in green and the ones that move below it, each row with the reason, and the two boxes that override the rules](docs/images/33-find-duplicates.png)

Every row says why. You can fill in the two boxes to override the rules: *Always keep copies in folders with* and *Always move
copies out of folders with* take parts of a path, separated by `;`, with `*` and `?` as wildcards (`107_*; Fotik1`). Select a
photo and press **Keep this one** (<kbd>Enter</kbd>) to make it the one that stays whatever the rules say, or **Leave group
alone** (<kbd>Delete</kbd>) to keep a group out of the run; both work from the right-click menu too. At least one copy of every group always stays.
A **double click** on a row opens that copy in the program Windows has for it, to see which one is the better picture before you
decide (the right-click menu also has *Open* and *Show in File Explorer*).

**Move N photos** does it. A copy is only moved if the photo that stays is still there with the same size and the copy itself
is unchanged since the look. Every run writes a log (`photo-liker-duplicates-<date>-<time>.jsonl`) in the photo folder before the
first move of each hundred, and **Undo last run...** puts the copies back (a copy whose old place is taken stays where it is, and is counted).
The search index forgets the moved copies at once (after an undo, *Update index* adds them again). Stop indexing before using the button.
Which folder you open matters for one thing: the `Deleted` folder directly inside the opened folder is the app's own and is not
scanned; a `Deleted` folder deeper down is a folder like any other, and its copies are found and are the first to go.
Afterwards **Remove empty folders** clears the card folders that are left with nothing in them.

## Colorizing black and white photos

**Colorize** gives colours to black and white photos with an AI model that runs on this computer, in two ways: a **bar over the photo** that is shown, where the colours are seen and tuned
before they are saved, and a **window for many photos** at once. **No photo is changed**: each colorized copy is saved next to its photo as `name (colorized).jpg` (`name (colorized) 2.jpg` when
that name is taken; nothing is ever written over another file), with the Exif of the photo (the date taken, the place, the camera; the orientation is put to "upright", since the copy is) and the
creation and change dates of the photo's file, so that it is listed beside the photo and found by the same searches. A copy is not made while an index is being made.

### The bar over a black and white photo

When the photo in the viewer is black and white (no colour at all, or one tint only, a brown print or a blue one: see *What counts as black and white* below), a small bar floats at the bottom of
the viewer, in the middle. It comes a moment after the photo (not for each photo that a held arrow key goes through) and goes with it. Its buttons show pictures, not words: point at one to see its
name and what it does (the names below are the ones in those tips).

![A black and white photo with the Colorize bar over it, ready: the strength and the warmth sliders and the buttons for the colours, a copy and many photos](docs/images/44-colorize-bar.png)

![The same photo with the colours the model gave it, a little stronger and warmer: the picture follows the sliders as they are dragged](docs/images/45-colorized.png)

(The pictures are of a drawn demo photo made grey; the model sees a drawing, so its colours are a guess, as they are for a real old print.)

- **Colorize** (a photo that is grey in its lower left and in colour in its upper right) runs the model on the photo (about 2 seconds for a photo of 12 megapixels; about 2 more the first time, while the model starts) and the viewer shows the photo with its colours. The button then shows a grey photo and is called **Show
  original**: it brings the grey photo back at once; the colours are kept, so asking for them again costs nothing. The first time the model is not on the computer, PhotoLiker asks before
  downloading it (135 MB, once).
- **Strength** (20 to 200%; 100 is as the model gives the colours) and **Warmth** (-100, cooler, towards blue, to +100, warmer, towards yellow and red; it is added to the middle tones, so that
  black and white stay as they are) change the picture **while the slider is dragged**. The model is not run again: the colours it gave are put on the photo again, which takes 0.1 to 0.25 s
  for a photo of 12 megapixels, less for a smaller one (a Release build on 12 cores; the picture on the screen is at most 4096 px on the longer side, and while one is being made the sliders may
  move on: only the last position is made after it). Saving the copy of such a photo takes about 0.2 s more. A double click on a slider puts it back. With the strength at 0 the warmth gives the whole photo one tone, like a sepia print. Where the sliders are is
  kept for the next photo and the next start (in `global-config.json` in the program's data folder).
- **Save a copy** (a floppy disk) writes what is on the screen as the copy next to the photo, at the size of the photo (up to 8000 px on the longer side), without running the model again. The copy joins the list
  at once and the photo stays where it is, so more copies can be made with other settings (`name (colorized) 2.jpg`).
- **Many photos...** (a stack of photos) opens the window below, which starts with the strength and the warmth of the bar. **✕** closes the bar: it then stays away from the photos until the **Colorize** button of the
  toolbar is pressed. The dotted handle on the left moves the bar (the place is kept until the program is closed); the status text tells what is going on, and its tip has the whole of a long text.

The colours **go on to the next black and white photo**: it is coloured after about half a second (so that a held key does not run the model for each photo), until **Show original** is pressed. A
photo with colours, a video and a copy that Colorize made get no bar of themselves. The **Colorize** button of the toolbar brings the bar (and the colours) to any photo that is shown: the model
takes the lightness of a photo only, so a photo that has colours gets the model's instead (with the bar there already it does what the bar's **Colorize** does; only ✕ closes the bar); with no
photo shown it opens the window for the list.

The viewer shows a picture of its own while the colours are on: the photo that the program keeps in its cache is not touched, and a photo that is turned or edited meanwhile (its file is not what the
colours were made from) is shown as it is. The colorizing model is let go of (135 MB on disk, about 270 MB in memory while it works) when the bar is closed. The bar was tried in real windows with
the real model on made-up photos and its states, sliders, original, save, the next photo and the settings are tested that way; it has **not** been tried on real old scans, or on photos over the router.

### Many photos at once

The **Colorize** button with no photo shown, or **Many photos...** on the bar, opens a window that gives colours to many photos; when it closes after copies were made, the folder is listed again.

- **Which photos.** **This photo** (the one shown in the main window; it is colorized whatever its colour is: the model takes the lightness of a photo only, so a photo that has colours gets the
  model's instead) or **The black and white photos of the list** (the list of the main window: the folder, or the search results that are shown). For the list the window looks at every photo in
  the background, and puts the ones that have no colour, or one tint only, in a list with ticks, all ticked: untick the ones that should stay as they are. A photo that has a copy already is listed
  but not ticked (`has a copy: name (colorized).jpg`), and a copy that was made by this window is not offered at all. A double click on a row opens its copy, or the photo. Looking at a photo
  takes a small decode of it (128 px on the longer side, a JPEG is decoded at that size straight away): 32 ms for a 3840 × 2400 JPEG on one thread and 9.7 ms on four, which is about 100 photos
  a second with the files in the cache of Windows (what a real disk or the router add is the reading of the files; not measured).
- **What counts as black and white.** The photos with an average strength of colour (the chroma of CIE Lab) below 5 (a scan has a slight cast, a JPEG a little noise), and the photos whose colours
  all lie on one line from grey to a single tint (a brown print, a blue one) that is not stronger than 30: the colours spread across their main direction by less than 1.5. On test photos
  (a portrait, a cat, a cup of coffee, a rocket, made grey, brown and blue and saved as JPEG at quality 75, 90 and 100) every copy came out at a spread of 0.4 to 0.8 and the chroma of the tinted
  ones at 4 to 16, so they were all found; the photos with colours came out at 2.2 to 15 for the spread, and the two lowest (a rocket and a muted sunset landscape, 2.2 and 2.5) would have been taken for black and white with a limit of 3, which is why it is 1.5. It is a rule of thumb, tested on those test photos and **not on real old scans**: look at the list before pressing Colorize, and
  use *This photo* for one that is left out.
- **Strength of the colours** (20 to 200%, 100 to begin with) multiplies the colours the model gives: less is paler, more is stronger. **Warmth** (-100 to 100, 0 to begin with) moves them
  towards blue or towards yellow and red, as on the bar; both start with the values the bar has. What you set here is kept when the window is closed (also when nothing was colorized), together with the bar's values, in `global-config.json`: the bar over the next photo and the window the next time start from it.
- **The model** is DDColor tiny (Apache 2.0; "DDColor: Towards Photo-Realistic Image Colorization via Dual Decoders", ICCV 2023, by the DAMO Academy of Alibaba), exported to ONNX with float16 weights
  by the `edgetools` repository on Hugging Face from the authors' `ddcolor_paper_tiny` checkpoint. Its file (135 MB) is checked against its SHA-256 and kept in
  `%LocalAppData%\PhotoLiker\models\ddcolor-tiny`; it is downloaded after asking, when **Colorize** is first pressed. The model sees the photo as a grey picture of 512 × 512 and says what colour
  (the *a* and *b* of CIE Lab) each point of it should have; the lightness of the result is the photo's own, at the size it has, so nothing of its detail is lost, and the colours, which are smooth,
  are stretched to the size of the photo. A photo takes 1.7 to 2.5 s on this PC whatever its size, with about 300 MB of memory for the model (ONNX Runtime's memory arena is switched off for it: with it the model kept 4.6 GB for as long as it was open, for runs a quarter faster), and is saved as a JPEG of quality 95
  (one that is more than 8000 px on its longer side is made smaller first). The colours are a guess from what is in the picture: skin, sky, grass and wood come out as they usually are, a dress can
  be any colour.
- **Checked** on grey copies of real photos (a portrait, a cat, a cup of coffee, a rocket): the skin, the nose of the cat and the coffee came out like the originals, the lightness is the photo's.
  The tests of the library check the colour maths against the numbers of OpenCV (the convention the model was trained with), the rule above, and the copy (name, Exif, dates, never over another
  file); the window tests open the real window, tick and untick, refuse the model, and run the real model on a few files. **Not tried:** real old scans, a real library, photos over the router.

## Refocusing photos

The depth model of the [parallax](#depth-parallax) lets a photo be **refocused after it was taken**, as a phone does in its portrait mode: what is at the depth of the focus stays as it is,
what is nearer or farther is blurred (the more the farther it is from the focus), and what is far can be lost in haze. A **bar over the photo** that is shown does it, and **no photo is changed**:
the result is saved next to its photo as `name (portrait).jpg`. The slideshow does the same to every photo with its **Portrait** effect (see [The Portrait effect](#the-portrait-effect)).

### The Refocus bar

![The Refocus bar at the top of the photo, with the focus where the depth model put it: the middle of the picture](docs/images/46-refocus-bar.png)

![The same photo with the focus put on the nearest hills by a click (the ring), the blur turned up and some haze added](docs/images/47-refocus-click.png)

(The pictures are of a drawn demo photo; the Refocus bar is at the top of the photo, the Colorize bar at the bottom.)

The **Refocus** button of the toolbar (after Colorize) opens a bar that floats over the photo in the viewer, as the Colorize bar does (at the **top**, in the middle, so that the two
can be there together; the dotted handle on the left moves it, and its place is kept until the program is closed). The depth of the photo is worked out once (about half a second, with "Working out how near
each part of the photo is" on the bar) and then the viewer shows the photo taken in portrait mode and every change is drawn in a fraction of a second: **click the photo where the focus should be** (a ring
marks the place; a click is a press and a release at about the same place, so a photo that is enlarged can still be pulled about), and the sliders **Blur** (how strong it is where it is strongest: up to 3% of
the long side of the photo), **Sharp zone** (how deep the zone round the focus is that stays sharp) and **Haze** (mist over what is far, in the colour of the far parts of the photo, lightened) change
the look; a double click on a slider brings it back to its usual value. **The values of the sliders are kept** (in `global-config.json`, with the strength and the warmth of Colorize), so the next photo
and the next run begin with them; the focus itself begins on the largest face of the photo, else on its middle. **The bar stays open and goes on to the next photos** (after a moment, so that going
through the photos with a key held down works out none), until its ✕ is pressed or the button is pressed again; a video has no bar and gets it back with the next photo. It never takes the keyboard.
The viewer shows a picture of its own, and the photo of the cache is never touched; closing the bar gives the photo back. Opening Colorize closes the Refocus bar and the other way round, since both change
the picture.

### Saving

**Save a copy** on the bar writes `name (portrait).jpg` next to the photo (numbered when the name is taken, never over anything), upright, with its Exif and its file dates, at the size of the
photo up to 4096 pixels on the long side (the blurred copies of the picture need memory in proportion to its size); the copy joins the list and the photo stays on the screen. It is refused while the folder is
being indexed, as the other tools that add files are. The **Save** button of the toolbar (**Save As**) saves the same picture where you say, as a JPEG unless you pick another type (see [Toolbar](#toolbar)). The picture on the screen
is at most 1600 pixels on the long side.

### The limits

The depth is a model's guess from one picture: a thin thing (a wire, a hair, the leaves of a tree) in front of the focus can be blurred with what is behind it, and the edge round a
sharp person is soft, not cut out. A photo whose middle is far (a landscape) begins with the far parts sharp and the near parts blurred: click what should be sharp.

## Progress on the taskbar

Whatever takes a while also shows its progress on the taskbar button of PhotoLiker, as a green bar that fills up under the icon, the way a browser
shows a download, so it can be followed with the window minimized or behind another one. A bar that runs to and fro means that
something is going on but its end is not known yet (listing the photos, loading the models).

It follows the progress bars the program already shows: the indexing of the photos (the strip above the photo), and the dialogs **Align dates**,
**Find duplicates**, **Remove empty folders** and **Generate Video**, saving all search results in a group, and the download of a new version in
the About box. When two run at once the one in front is shown: a dialog opened over the window wins over the indexing behind it, and the indexing
is back on the button when the dialog is closed. With nothing running the button shows nothing. (The code is in `TaskbarProgress`: each
progress bar registers itself with one line, and the main window asks them a few times a second.)

## Dark and light theme

The theme button of the toolbar switches between the two. A folder that is opened for the first time is **dark**; the choice is stored in the settings file of the folder.

![The light theme](docs/images/11-light-theme.png)

## Language

The program speaks **English** (built in, and the default) or any language that has a **language file**. The **Language** row of the settings grid
lists them; the change is made at once, without a restart: the toolbar and its tips, the search strip (including the lines of the model box), the
status line, every dialog (Generate Video, Align dates, Remove empty folders, Find duplicates, the confirmations and messages), the About box and the
help texts of the two grids are written again in the new language, and the dialogs that open later use it too. The choice goes to `global-config.json`
in `%LocalAppData%\PhotoLiker`, not to the settings file of a folder, so it is the same for every folder and does not travel with a folder that is
shared between computers.

**The files.** A language is a plain text file named `photo-liker-<code>.txt` (UTF-8): `photo-liker-ua.txt` is Ukrainian, `photo-liker-en.txt` English
(`ua` is the code of the file, not of the culture). The program looks for them in the folder `Languages` next to the program (the build, the zip and
the installer put `photo-liker-en.txt` and `photo-liker-ua.txt` there) and in `%LocalAppData%\PhotoLiker\Languages`, where a file wins over the one beside
the program and survives a new version being installed. Every file found is a choice in the Language row, named as the file's own `Name` line says;
with no file at all there is English only. The list is read again each time it is opened, so a file you just added is in it; to see an edit of a file
that is in use, pick another language and then this one again.

**The format.** One text per line, `Name = text`; empty lines and lines that begin with `#` are ignored. The name is the class that offers the text and
its member (`SearchStrings.IndexButton`) and is not to be changed; the text is what you translate. In a text, `\n` is a new line, `\t` a tab, `\\` a
backslash and `\s` a space (the spaces at the very start and end of a text are cut off, so write `\s` where one is meant there); any other backslash stays
(`Deleted\Duplicated`). `{0}`, `{1}` ... are filled in by the program: keep them (their order is yours). A text of the form `photo|photos` holds the forms
of a noun for a number; Ukrainian has three (`фото|фото|фото`: 1, 2-4, 5+). The first lines, without a dot in their name, describe the language:

```
Name = Українська        how the language is named in the list
Culture = uk-UA          the .NET culture: month names, and the language of what .NET itself says
Plural = east-slavic     one-other (1 | the rest: English, German ...) or east-slavic (1, 21 | 2-4, 22-24 | the rest: Ukrainian, Russian ...)
```

**A new language.** Copy `photo-liker-en.txt` to `photo-liker-<code>.txt` (in `%LocalAppData%\PhotoLiker\Languages`, or in the folder `languages` of the
repository, from where the build copies it), change the three lines above and translate the texts. A text that is left out, or that has other `{0}` than
English, is shown in English, and when the language is picked the status line says how many of those there are and names the first, so a language can be
translated in steps. `Plural = ...` has two rules for now (`PluralRule` in Core); another is a few lines in `Plural.Index`.

What is **not** translated, on purpose: the names of the rows of the two grids (`LikedFolder`, `Date Taken (Original)`, the categories), the names of the
folders (`Liked`, `Deleted`, `1 - Group`) and of the settings file, and the words of a search (descriptions and month names are English; see
[Photo search](#photo-search)). Windows' own dialogs (the folder picker, the file dialogs, the buttons of a message box) follow the language of
Windows. Dates and numbers follow the regional settings of Windows, not this setting, except for the month names of <kbd>PageDown</kbd> / <kbd>PageUp</kbd>.
The setup program is in English or Ukrainian too (it offers both when it starts); the program itself starts in English whatever language the setup used.

**For developers.** The English texts are `languages\photo-liker-en.txt`, built into `PhotoLiker.Core` (so there is a word for everything with no file),
and every other language is measured against it. A text is offered by a class of one of the three assemblies (`AboutStrings`, `SearchStrings`, `VideoStrings`,
`CoreStrings` ...) as one line, `public static string IndexButton => T();`, and the code uses it as it always did; a text whose name ends in `Format` is a format
string. A new text is one such line and one line in `photo-liker-en.txt` (and in the other files, or it is shown in English). `Loc` holds the language that is
on (`Loc.Language`, `Loc.Changed`; a test puts one on for itself with `Loc.Use`), `AppLanguage` finds and reads the files, `MainForm.ApplyLanguage` writes the
texts of the window again. The tests (`LanguageFilesOfTheRepositoryTests`) check that every file of `languages` has exactly the texts English has, with the same
placeholders and the right number of forms of each noun, and that the code asks for no text that is missing and no text goes unasked.

## Settings file

Each photo folder keeps its settings in `photo-liker-config.json` inside the folder, so every folder remembers its own
theme, window position, extensions and the photo you stopped at. The paths in it are stored relative
to that folder (`"CurrentFolder": "."`, `"LikedFolder": "Liked"`), so the folder opens the same from any machine, drive
letter or network share. Files written by older versions, which hold full paths such as `Y:\...`, are read the same way:
the paths below the stored `CurrentFolder` are taken to be below the folder you opened, and the file is converted the next
time it is saved. A liked folder outside the photo folder, for example on another drive, keeps its full path.

```json
{
  "CurrentFolder": ".",
  "LikedFolder": "Liked",
  "GoThroughtSubFolders": true,
  "Extensions": [ ".jpg", ".png" ],
  "SortOrder": "OldestFirst",
  "CacheSize": 20,
  "ThumbnailSize": 120,
  "SlideshowMode": "Random",
  "SlideshowMonitors": "Current",
  "SlideshowTimeout": 2,
  "SlideshowWatermark": "DateTime",
  "SlideshowEffect": "Fade",
  "SupportVideo": true,
  "VideoExtensions": [ ".avi", ".mp4", ".mov" ],
  "SupportModels": true,
  "ModelExtensions": [ ".stl" ],
  "IsDarkTheme": true,
  "WindowLeft": 30, "WindowTop": 20, "WindowWidth": 1500, "WindowHeight": 900,
  "ScreenIndex": 0,
  "WindowState": 0,
  "CurrentFilePath": "01-beach.jpg"
}
```

`GoThroughtSubFolders` is spelled like that in the file on purpose: it is the name the first versions wrote, and folders are
shared between machines that may run different versions. The spelling `GoThroughSubFolders` (used by the MAUI app) is read
as well. `WindowState` is the number of `FormWindowState`: 0 normal, 2 maximized. `SortOrder` is written by name
(`OldestFirst`, `NewestFirst`, `ByName`, `Random` or `None`); a name the app does not know (a typo, or one written by a newer version) reads
as `OldestFirst` and does not spoil the rest of the file. `SlideshowMode` (`Random`, `OneByOne`), `SlideshowMonitors` (`Current`, `All`), `SlideshowWatermark` (`None`, `Year`, `DateTime`) and
`SlideshowEffect` (`None`, `Fade`, `Slide`, `Zoom`, `KenBurns`, `Parallax`, `Portrait`, `Tilt`, `DollyZoom`, `PushUp`, `PushDown`, `CrossZoom`, `Wipe`, `Iris`, `Pixelate`, `Ripple`, `Cube`, `BlurDissolve`, `DipToBlack`, `DipToWhite`, `Random`), `SlideshowLook` (`None`, `Vintage`, `Film`, `Sepia`, `BlackAndWhite`, `Cinema`, `Vignette`, `Grain`, `OldPhoto`, `Season`, `Lut`, `Random`), `SlideshowBorder` (`None`, `Polaroid`, `Frame`, `Film`, `Stamp`, `Glow`, `Shadow`, `Random`) and `SlideshowCollage` (`None`, `Two`, `Three`, `Four`, `Mixed`, `Random`) are
written by name and read the same way (an unknown name gives `Random` / `Current` / `DateTime` / `Fade`); `SlideshowPeopleFaces` and `SlideshowPeopleNames` are `true` or `false`; `SlideshowTimeout` is in seconds. `SearchPrecision` (the slider) and `SearchModel` (the model box) are the
settings of the [photo search](#photo-search).

Besides that the app keeps small files in `%LocalAppData%\PhotoLiker`: `global-config.json` (the last folder that
was opened, and the [language](#language)), `people.json` (the people named in all folders, see above), `people-groups.json` (the groups of people), `crash.log` (the stack trace of an unexpected
error) and `slideshow-memory.log` (a line a minute while a slideshow runs: the memory of the program, its handles and the ffmpeg processes, to find out where the memory goes in a show that
runs for hours; at most 256 KB, and `slideshow-memory.old.log` is the one before; nothing is sent anywhere). Set the environment variable `PHOTOLIKER_DATA_DIR` to keep them somewhere else; the tests do that, so running them
leaves your own files alone.

## User manual

The user manual is two HTML pages for people who do not read READMEs: [docs/manual.en.html](docs/manual.en.html) in English and
[docs/manual.ua.html](docs/manual.ua.html) in Ukrainian, with [docs/manual.css](docs/manual.css) for the look (it follows the light or
dark setting of Windows) and the screenshots of `docs/images`. They are written from this README without the technical details (no
file formats, ids, ffmpeg workarounds, project layout or development), with the same sections in both languages.

- **In the package.** `PhotoLikerUI.csproj` copies the pages and the PNG files of `docs\images` to `Manual\` and `Manual\images\` next to the
  program, so a build, a publish, the zip and the installer (which packs the published folder) all have them, and the pages find their
  pictures at `images\` both there and in the repository.
- **From the program.** The [About box](#about-box) opens `Manual\manual.en.html` or `Manual\manual.ua.html` (`UserManual.Find` in Core) in the
  default browser, and so do <kbd>F3</kbd> (English) and <kbd>F2</kbd> (Ukrainian) in the main window.
- **File names.** The suffix of a page is the one `UserManual` uses (`en`, `ua`); the page itself says `lang="uk"`, which is the code of the
  Ukrainian language (`ua` is the country), so that browsers and screen readers know the language.
- **Keeping it up to date.** The manual is not generated: when a feature changes, change this README, the pages (both languages) and, for the
  keys, `AboutStrings.Shortcuts`. A new screenshot goes to `docs/images` (the file name decides where the pages show it).
- **Another language.** Copy `manual.en.html` to `manual.<code>.html`, translate it, add a button to the About box and `UserManual`. The
  manuals name the buttons as they are in English; the Ukrainian one has a table of the Ukrainian names (see [Language](#language)).

## Project layout

| Project | What it is |
|---|---|
| `PhotoLikerUI` | The Windows (WinForms) app. Everything that needs WinForms or GDI+: the window, decoding and caching of photos, the settings grid with its editors, themes, the context menu registration. |
| `PhotoLiker.Core` | The logic without a user interface: settings and their file, scanning folders and keeping the list of a folder between runs, finding empty ones and duplicates (and the rules that pick the copy to keep), the liked and group libraries, EXIF reading and GPS decoding, how dates are shown. Shared by all front ends. |
| `PhotoLiker.Shared` | The plumbing every library needs and none should copy, knowing nothing of photos and nothing but `System.*`: writing a file so that a failure half way leaves no broken one (`AtomicFile`) and trying again when Windows or the virus scanner holds it for a moment (`FileRetry`), a settings object kept as JSON (`SettingsFile`) and the JSON file that lives in a folder of photos (`FolderJsonFile`: the video, the book, the manuscript), the next free name of a file (`FileNames`), the size of a file as a person reads it (`FileSizes`), saving what a server sends with the count and the SHA-256 on the way (`FileDownload`), starting and stopping ffmpeg and telling why it stopped (`FfmpegProcess`), and the weights of the triangle filter that resizes pictures (`TriangleFilter`). The libraries that depend on no other project of the solution (stickers, trace bitmap, video to GIF) depend on this one only. |
| `PhotoLiker.Onnx` | How the models are opened with ONNX Runtime (`OnnxSessions`): every graph optimization, the waiting threads put to sleep, and no memory arena (a model that is kept open must not keep what its busiest run used; the models of the search still keep it, as they always did). Apart from `PhotoLiker.Shared` so that a project that opens no model takes no native library with it. |
| `PhotoLiker.Imaging` | Pictures as pixels, without a user interface: decoding a photo upright and at a size (`WicPhotoDecoder`, the Exif orientation applied), resizing it (`Resampler`), and **converting a photo to another format** (`PhotoConverter`: JPEG, PNG, BMP, GIF, TIFF, with the dates of the file and the Exif notes that the format has room for; used by the **Save** button). The picture layer that search, effects and videos share, so it depends on none of them (not even Core; only on `PhotoLiker.Shared`, whose triangle filter `Resampler` uses). Windows only (WPF's image decoder and encoders). |
| `PhotoLiker.GenerateVideo` | Making a video of photos, without a user interface: the pictures and the time of each (also cut on the beats of the audio), the ffmpeg run (also of frames that are drawn one by one: `VideoFrames`), the audio (its length, a WAV to listen to, its rhythm: tempo and beats), the sources of photos, and the `photo-liker-video.json` settings kept with a folder. Uses Core for the photos and the texts. |
| `PhotoLiker.PhotoBook` | Making a book of photos as a PDF, an EPUB or a Word document, without a user interface: the description above and below each photo (the RTF of a Rich Text Box read into paragraphs and runs: `RtfParser`), the setting of text in lines (`TextLayout`: wrapping, alignment, justification), the PDF writer (PDFsharp, embedded fonts found by `PdfFonts`), the EPUB 3 writer and the DOCX writer (WordprocessingML written by hand, no library), the order of the photos and its moves (`BookOrder`), and the `photo-liker-book.json` kept with a folder. Uses Core for the photos and the texts. |
| `PhotoLiker.TraceBitmap` | Trace Bitmap, without a user interface: cutting a picture into scans (a brightness cutoff, the edges, reduced colours; steps of brightness, colours or grays, stacked or side by side: `Binarizer`, `ColorQuantizer`), following the outlines of the black along the pixel edges (`ContourTracer`), fitting them with lines and Bezier curves (`CurveFitter`), and the **SVG** and **DXF** writers in millimetres (`SvgWriter`, `DxfWriter`), with the settings of Inkscape's window and the file the dialog keeps them in (`TraceSettings`, `TraceDialogSettings`). Its own tracer, not Potrace (GPL); it depends on no other project but `PhotoLiker.Shared`. |
| `PhotoLiker.VideoToGif` | Video to GIF, without a user interface: the settings of a GIF and the file the window keeps them in (`GifSettings`), the plan of what it will be (the part of the video, the frames, the size, the arguments of ffmpeg: `GifRange`, `GifPlan`), the two ffmpeg runs (the palette, then the frames) with progress and stopping, and nothing left behind when it fails (`GifMaker`), and a reader of the blocks of a GIF file (`GifInfo`: size, frames, length, repeats, palettes). It depends on no other project but `PhotoLiker.Shared`. |
| `PhotoLiker.VoiceOver` | Computer voice for a video, without a user interface: the sound of a video as 16 kHz mono (`SoundExtractor`), the words with their times (`WhisperWordRecognizer`, made true to the sound by `WordTimes`), who speaks when (`OnnxDiarizer`: the pyannote segmentation model and the WeSpeaker speaker model with the features made as Kaldi makes them in `Fbank`), the script (`ScriptBuilder`, `Script`) and the names of the glossary (`Glossary`, `CorrectionProposer`), the translation by any chat service (`Translator`), the voices (`PiperEngine` with its catalog and downloads, `WindowsVoiceEngine`, `CloudSpeechEngine`), the voice track and the subtitles (`VoiceTrack`, `Subtitles`), the finished video by FilmCraft over MCP (`McpClient`, `FilmCraftMaker`, `VideoConverter`), the voice that is recorded while the video plays (`Microphones` and the WASAPI microphone through NAudio, `VoiceRecording`: sound laid on the time of the video, made an MP3 by ffmpeg) and the work on one video (`VoiceOverWork`, `VoiceOverSettings`). It depends on `PhotoLiker.Shared` and `PhotoLiker.Onnx`; what needs a key is passed in as a function. |
| `PhotoLiker.VectorFiles` | 3D (and drawing) files that are not photos, read so that they can be looked at like photos, without a user interface: **STL**, binary or text (`StlReader`: the size of the file tells binary from text, a header that starts with `solid` does not; the triangles, their box, area and volume in `StlMesh`), and a **software renderer** (`MeshRenderer`: a depth buffer, flat shading with two lights, an orthographic camera that orbits the model, drawn in bands of rows on all the cores, optional smoothing and edges, a part of the triangles while the mouse moves) with the camera (`MeshView`, `CameraBasis`) and the colours (`RenderStyle`). No graphics card, no WPF and no package; it depends on no other project. |
| `PhotoLiker.Stickers` | Telegram stickers, without a user interface: the subject of a photo found by IS-Net with ONNX Runtime (`SubjectDetector`), the cutout (`Cutout`: the map enlarged, drawn to the photo's edges with a guided filter, cut at the sensitivity, small parts dropped, small holes filled), the sticker (`StickerRenderer`: scaled to 512 pixels on the longer side, the outline from an exact distance transform with the notches closed, the shadow), the files (`PngWriter`, the WebP run of ffmpeg in `StickerEncoder`, `StickerFile` that reads a file's own header and checks it against Telegram's limits) and the settings (`StickerSettings`); the cut line over a photo (`ContourOverlay`). It depends on no other project but `PhotoLiker.Shared` and `PhotoLiker.Onnx`. |
| `PhotoLiker.Drawing` | Drawing on a photo and reading its text, without a user interface: the pictures as pixels (`Bitmap32`), the strokes (`Painter`: anti-aliased, round ends, a stroke that crosses itself is not darker), the notes (a mask of the letters made by the window, which has the fonts), the steps with Undo and Redo (`DrawingSession`: the photo is never changed, the steps are drawn over it again), the crop frame (`CropFrame`) and Scan text (`TextScanner`: the PP-OCR models with ONNX Runtime, the lines found in the map of the first (`LineFinder`: shapes, the smallest turned rectangle, the unclip), straightened (`Sampler`) and read by the second (`CharacterSet`: CTC)). It depends on no other project but `PhotoLiker.Onnx`. |
| `PhotoLiker.Manuscripts` | Reading handwritten and printed pages, without a user interface: the PyTorch checkpoint of the handwriting models read without running anything of it (`TorchCheckpoint`), turned into an ONNX file (`CrnnConverter`, `OnnxWriter`), the reader and the scanner of handwriting (`HandwritingReader`, `HandwritingScanner`: the lines found by the finder of `PhotoLiker.Drawing`, cut out straight, read by a CNN with a bidirectional LSTM and CTC), the languages and what each keeps out (`ScanLanguages`), the sheet of a manuscript found in a photo and straightened with the model of the Telegram stickers (`PageOutline`, `PagePerspective`, `PageCutter`), the pictures on a page found with the same model after the text is painted over, and cut out along their contours (`PictureFinder`, `PictureOutline`, `PictureCutter`) and where each goes in the text (`PicturePlacement`), the text laid out like the page (`ManuscriptLayout`), the work kept with the folder (`ManuscriptFile`), and the joining of lines into paragraphs (`ManuscriptText`). It depends on `PhotoLiker.Core`, `PhotoLiker.Drawing`, `PhotoLiker.PhotoBook` and `PhotoLiker.Stickers`. |
| `PhotoLiker.Search` | Photo search: model download, the indexing pipeline, CLIP text search, face detection and recognition, the SQLite index and the people files (one per folder, one shared by all); the dates of photos (reading them, the rules, and writing them back for **Align dates** with its log and undo). Windows only; uses Imaging for decoding photos. |
| `PhotoLiker.Effects` | What is done to a photo apart from looking at it and searching it, without a user interface. The folders are the namespaces (`PhotoLiker.Effects.<folder>`): `Transitions` (the rules of the effects of the [slideshow](#slideshow): which one is used, how long a change takes, how two photos are drawn in the middle of it), `Motion` (the slow movements of one photo: Ken Burns and the [depth parallax](#depth-parallax)), `Compositing` (`FrameCompositor`, which puts the pictures of an effect together on the pixels, on all the cores, also moving a picture by its depth), `Gpu` (`GpuRenderer`, the same on the graphics chip with Direct3D 11, for the steps that are heavy for the processor, see [The graphics chip](#the-graphics-chip)), `Depth` (the depth of a picture, Depth Anything V2 Small) and `Colorize` (the colours of a black and white photo, DDColor; the copy that is saved next to the photo; how much colour a photo has) and `Models` (the list of the files of the two models, and `EffectModels`, which downloads them and makes the ONNX sessions). It uses Core for the settings (`SlideshowEffect`, the name of the effect, is a setting and stays there) Imaging for decoding a photo, and Search for what the two have in common: downloading model files, and the check that ONNX Runtime can start. |
| `PhotoLiker.Video` | Videos in the archive, without a user interface: what a video says about itself (ffmpeg's header, read as text), its poster picture, the dates (the one inside the video, else the file's), the rows for the metadata grid, the times typed to jump to, the catalog of the videos of a folder in an SQLite file of its own, and what is in the videos: the pictures taken out of them (ffmpeg, as raw pixels), their moments (CLIP vectors and faces, chosen by how much they change), the indexing job, the search of moments (words, people, dates) merged with the photos, what is said (Whisper, kept as text and searched in any word form, heard again in a language that is chosen), the table of it for the window and the Excel file (`.xlsx`, written with the zip and XML of the framework) of that table, and saving a picture of a video as a photo. Uses Core and Search (the models and the rules of the dates). Windows only. |
| `PhotoLiker.Maui` | An experimental cross-platform front end on top of the Core library. It is not built by CI and needs the .NET MAUI workloads. |
| `PhotoLiker.Tests` | xUnit tests of the Core library (and of the one WinForms-free converter of the app), and of the [language](#language) files. |
| `PhotoLiker.GenerateVideo.Tests` | xUnit tests of the video library: the order and the times of the photos, the sequence of a video (cover, repeats, audio), the ffmpeg arguments, the cuts on the beat, the rhythm analysis (on synthetic songs), the settings file. They need no ffmpeg. |
| `PhotoLiker.Video.Tests` | xUnit tests of the video library: ffmpeg's text of a Canon, a phone and a camera without a clock, the dates and places, the typed times, the catalog (read once, kept, read again when the file changes, a file that is no video, no ffmpeg), the pictures taken out of a real video and their times, the choice of moments, the faces, the search (words, people, dates, speech) and its merge with the photos, the word forms of the speech and the speech job with a stand-in for the model (also hearing chosen videos again), the table of the speech, the Excel writer (read back as XML), saving a picture. The tests that make a short video do so with the ffmpeg of the repository and do nothing without it; the one that runs the real CLIP model does nothing without it. |
| `PhotoLiker.Effects.Tests` | xUnit tests of the effects library, in folders that are the namespaces they test: the transitions and the movements, the compositor (also on a made-up depth, and mutation-checked: they fail if the direction of the movement or the lookup of the depth is broken), the depth (the numbers of the model made into bytes, the blur, the size the model is given), the colours (Lab against the numbers of OpenCV, the rule for black and white, the strength and the warmth put on the colours of the model without it running again, one photo coloured and saved by `ColorPreview`, the copy with its name, Exif and dates) and the downloading of the model files (from a local socket, with the SHA-256 check). The tests that run a real model do so only if its file is there (in the app's models folder, or in the one named by `PHOTOLIKER_TEST_MODELS`). |
| `PhotoLiker.Shared.Tests` | xUnit tests of the shared plumbing: the atomic write (the old file stays when the writer fails, nothing is left beside it, a folder is made only when asked), the retry (a failure that passes, one that stays, a file that is there already, a stop asked for), the settings file (a file that is missing or damaged gives the defaults, a value out of range is put right), the file of a folder (the paths relative in the file and full when read, a folder that is gone, the object given is not changed), the free name, the size of a file in words, the saving of a download (the bytes, the count, the hash, a stop, no hold on the thread), ffmpeg's last message and the start and stop of a process, and the weights of the filter. |
| `PhotoLiker.Onnx.Tests` | xUnit tests of the way a model is opened: a model of one operation, written byte by byte in the test, is opened with and without the arena and with any number of threads and run, and a file that is no model is an exception. |
| `PhotoLiker.Imaging.Tests` | xUnit tests of the picture layer: resizing, decoding (size, Exif orientation, fitting a screen), and the conversion of a photo to another format (the bytes of each format, the picture itself in the new format, turned upright, transparency made white, the Exif notes that go along, also for a date from 1925 that a two-digit year would turn into 2025, the dates of the file, a file that is no picture or a name that is no format; mutation-checked). They need no models. |
| `PhotoLiker.PhotoBook.Tests` | xUnit tests of the book library: the RTF reader and writer (pictures, indents and tab stops too; also on what a real Rich Text Box writes: Cyrillic as `\uN?` and as bytes of a code page), the setting of text in lines (on a measurer of fixed widths), the moves of the order, the file kept with a folder, the PDF (pages, paper, orientation, embedded fonts, long texts) and the EPUB (the first file stored, every part well formed, the package, the contents, the look of the text). |
| `PhotoLiker.TraceBitmap.Tests` | xUnit tests of the tracing library: the outlines of known shapes (areas that add up, holes, a chessboard corner), the fit of curves (few nodes for a circle, four sharp corners for a rectangle, no runaway handle, the traced shape filled back into pixels and compared with what was traced), every scan and option, the SVG (parsed as XML, millimetres, a point for the decimals in any language) and the DXF (group codes, closed polylines, the turned-over y, layers), the settings file. Mutation-checked. |
| `PhotoLiker.VideoToGif.Tests` | xUnit tests of the GIF library: the plan (ranges, frames, sizes, rounding, the arguments of both ffmpeg runs), the settings file, the reader of GIF blocks (on files built byte by byte, also cut off), and real GIFs made by the ffmpeg of the repository from videos made for the test (frames, size, repeat, colours, a video that is shown turned, progress, stopping, a GIF that is kept when the new one fails). |
| `PhotoLiker.VoiceOver.Tests` | xUnit tests of the Computer voice library: the WAV files, the sound of a video (real ffmpeg), the words and their times, the speakers (the real models on voices made by Windows), the script, the glossary, the translation, the voice track and the subtitles, the voices (a stand-in Piper, downloads from a stand-in server, the requests to the speech services), the MCP client and FilmCraft (in memory, and the real program where it is installed), and the whole work with all the real things. |
| `PhotoLiker.VectorFiles.Tests` | xUnit tests of the 3D library: binary and text STL files (built byte by byte: headers that start with `solid`, a cut-off text file, numbers that are not numbers, several solids, a file that is no STL), the box, area and volume (also of a model far from the origin and of one turned inside out), and the renderer on shapes whose pictures can be told exactly (a sphere that must be round and without gaps also at 640,000 triangles, the way the axes run, what is nearer hides what is behind, both sides of a triangle lit, zoom, move, smoothing, the part of the triangles, the edges, stopping). |
| `PhotoLiker.Stickers.Tests` | xUnit tests of the sticker library: the distance transform (against a brute-force search), the parts and holes of a mask, the guided filter, the cutout and its cuts, the sticker (the longer side exactly 512, the outline as wide as asked above, below and beside the subject, notches closed, the shadow, the moved edge, the straight alpha), the PNG writer (read back by another reader and by ffmpeg, every kind of filter), the file reader (WebP made by ffmpeg, hand-built headers) and the limits, the WebP that is written again until it fits, the settings file. The tests that need the model (`PHOTOLIKER_TEST_MODELS`) or ffmpeg do nothing where they are not there. Mutation-checked. |
| `PhotoLiker.Drawing.Tests` | xUnit tests of the drawing library: the strokes (the edge, the round end, a highlighter that is not darker where it crosses itself, a line that runs off the picture), the notes, the steps and Undo and Redo (a replay gives the same picture as drawing it once), the crop frame (hit tests, edges, corners, the minimum), the dictionary and the CTC reading, the finder of lines (a bar, a turned band, dust, the unclip), the straightening of a line, the reading order. The tests of `PhotoLikerUI.Tests` read real text with the real models where they are in the models folder. |
| `PhotoLiker.Manuscripts.Tests` | xUnit tests of the manuscript library: the converter against PyTorch itself (a small network of the same kind, saved by `torch.save` with its numbers for a picture, is in `Fixtures`: the ONNX file made from it must give the same numbers), the reader of the pickle, the CTC reading, the languages (all four for both kinds, the mask of English, the Latin look-alikes), the work file (round trip, relative paths, damaged files), the joining of lines, the layout of a scan (rows, indents, tabs, columns, blank lines) and where the pictures go among them, the corners of a sheet (tilted, rounded, a net of outlines, a pen beside it, no sheet, not a sheet) and its straightening, the pictures of a page (a solid blob or thin writing, a U, a diagonal bar, the border of the map, the text painted over, the cut along an outline), and the AI that corrects the text: the tokenizer of the language model (on a vocabulary small enough to see: the earliest merge first, bytes, special tokens, accents), the taking of its answer word by word (the limit on the change of a word, the marks, the numbers, the lines and tabs and picture marks that stay, a word that was added or lost, a word that was lost next to a like one) and the pieces a text is given in, with a corrector that is stood in for, mutation-checked. They need no models. |
| `PhotoLiker.Search.Tests` | xUnit tests of the search library: tokenizers, image and face geometry, index, people file, search. They need no models; the tests that run a real model do so only if its files are there (in the app's models folder, or in the one named by the environment variable `PHOTOLIKER_TEST_MODELS`) and otherwise pass without doing anything. |
| `PhotoLikerUI.Tests` | xUnit tests that open the real windows of the app (Windows only, one at a time, a short flash on the desktop): so far the Align dates window and its Use a date question, the Colorize window and the bar over a black and white photo (when it comes and goes, the colours in the viewer and the sliders, the original, the saved copy, the next photo, what is kept; mutation-checked), the Depth parallax box of Generate Video, the slideshow with the Parallax effect and a video made with it (with the real depth model where it is): which answers are on, what the lists and the status line say, that a text fits, and what a run started from the window does to photos and videos, with its Undo. The tests with a video make it with the ffmpeg of the repository and do nothing without it. The rules behind the windows are tested without one (`GivenDatesTests` in the search tests). The Scan manuscripts window is tried with a stand-in for the scanner and for the AI (the pages, the languages, the layout, the pictures, the AI button: what it is given, the selection, one Ctrl+Z, Stop, a failure, the answer "no" to the download), and `RealTextFixerTests` run the real language model where its files are (`PHOTOLIKER_MODELS`): its tokenizer against the numbers of the tokenizers library of Hugging Face, its answers against those of the Python runtime of ONNX Runtime, and a table of days put right. |
| `tools/SmokeTour` | Smoke test of the real window in dark mode that also takes the screenshots of this README, see below. |
| `installer` | Inno Setup script (setup in English or Ukrainian), `build-installer.ps1`, `publish-release.ps1` (tags and pushes a release, see [Releasing](#releasing)), `watch-release.ps1` (follows a release run on GitHub to its end), `remove-tag.ps1` (deletes a tag here and on GitHub) and `Get-ChangelogSection.ps1` (the sentences of one version out of `CHANGELOG.md`). |
| `CHANGELOG.md` | What each release changed, one sentence per feature or fix: the notes of the GitHub release, and what the About box lists as new. See [Releasing](#releasing). |
| `.github` | `workflows\build.yml` (builds every push and pull request to `master`, as artifacts, and runs every test suite in a job beside the build, so that a failing test shows on the push and not only at release time) and `workflows\release.yml` (makes a GitHub release from a tag, see [Releasing](#releasing)), with `release-intro.md`, the text that opens the notes of a release. |
| `languages` | The language files of the program, `photo-liker-en.txt` (the English texts, built into Core) and `photo-liker-ua.txt`; the build copies them to `Languages\` beside the app. See [Language](#language). |
| `docs` | Screenshots, the [user manual](#user-manual) pages, [a how-to for Generate Video](docs/how-to-generate-video.md) and a small sample folder of photos. |

## Development

You need the .NET 10 SDK (see `global.json`) on Windows.

```powershell
dotnet build PhotoLikerUI\PhotoLikerUI.csproj          # build the app
dotnet test  PhotoLiker.Tests\PhotoLiker.Tests.csproj  # run the tests of the Core library
dotnet test  PhotoLiker.Shared.Tests\PhotoLiker.Shared.Tests.csproj  # run the tests of the shared plumbing (files written whole, retries, settings, downloads, ffmpeg's process)
dotnet test  PhotoLiker.Onnx.Tests\PhotoLiker.Onnx.Tests.csproj  # run the tests of the way models are opened
dotnet test  PhotoLiker.GenerateVideo.Tests\PhotoLiker.GenerateVideo.Tests.csproj  # run the tests of the video library
dotnet test  PhotoLiker.PhotoBook.Tests\PhotoLiker.PhotoBook.Tests.csproj  # run the tests of the book library
dotnet test  PhotoLiker.TraceBitmap.Tests\PhotoLiker.TraceBitmap.Tests.csproj  # run the tests of the tracing library (the scans, the curves, the SVG and DXF files)
dotnet test  PhotoLiker.VideoToGif.Tests\PhotoLiker.VideoToGif.Tests.csproj  # run the tests of the GIF library (the plan, the settings, the GIF reader, real GIFs made by ffmpeg)
dotnet test  PhotoLiker.VoiceOver.Tests\PhotoLiker.VoiceOver.Tests.csproj  # run the tests of the Computer voice library (set PHOTOLIKER_TEST_MODELS to a folder with the models to run the real ones)
dotnet test  PhotoLiker.VectorFiles.Tests\PhotoLiker.VectorFiles.Tests.csproj  # run the tests of the 3D library (the STL reader and the renderer)
dotnet test  PhotoLiker.Stickers.Tests\PhotoLiker.Stickers.Tests.csproj  # run the tests of the sticker library (the cutout, the sticker, the PNG and WebP files, the limits of Telegram)
dotnet test  PhotoLiker.Drawing.Tests\PhotoLiker.Drawing.Tests.csproj  # run the tests of the drawing library (the strokes, the steps, the crop frame, Scan text)
dotnet test  PhotoLiker.Manuscripts.Tests\PhotoLiker.Manuscripts.Tests.csproj  # run the tests of the manuscript library (the converter against PyTorch, the reading, the work file, the sheet of a page)
$env:PHOTOLIKER_MANUSCRIPTS = 'D:\Manuscripts'; dotnet test PhotoLikerUI.Tests\PhotoLikerUI.Tests.csproj --filter RealManuscripts  # try the reading and the cutting on your own photos of manuscripts (the models must be on the computer: use the program once; PHOTOLIKER_MODELS names another models folder); without the folder these tests end at once
dotnet test  PhotoLiker.Imaging.Tests\PhotoLiker.Imaging.Tests.csproj  # run the tests of the picture layer (decoding, resizing, converting a photo to another format)
dotnet test  PhotoLiker.Search.Tests\PhotoLiker.Search.Tests.csproj  # run the tests of the search library
$env:PHOTOLIKER_MODELS = 'C:\path\to\models'; dotnet test PhotoLikerUI.Tests\PhotoLikerUI.Tests.csproj --filter RealTextFixer  # try the AI that corrects the text on its real model (1.8 GB: the folder `qwen2.5-1.5b-instruct` of the models folder, see the AI button of Scan manuscripts); without the files these tests end at once
dotnet test  PhotoLiker.Effects.Tests\PhotoLiker.Effects.Tests.csproj  # run the tests of the effects library (the depth, the colours, the compositor, the slideshow effects)
dotnet test  PhotoLiker.Video.Tests\PhotoLiker.Video.Tests.csproj  # run the tests of the video library (videos in the archive)
dotnet test  PhotoLikerUI.Tests\PhotoLikerUI.Tests.csproj  # run the tests that open the real windows (they flash on your desktop for a few seconds)
installer\build-installer.ps1                           # publish and pack the installer (needs Inno Setup 6)
```

The installer is written to `publish\installer\PhotoLiker-Setup-<version>.exe`. Inno Setup is available with
`winget install JRSoftware.InnoSetup`. `installer\build-installer.ps1 -Version 2.1.0` names the installer after that version and stamps it on
the program too, as a release does (see below).

### Releasing

A release is made by pushing a tag of the form `v<major>.<minor>.<patch>` on the commit that is to be released (normally on `master`, pushed to
GitHub first). Pushing the tag is the only manual step; `release.yml` starts by itself when GitHub receives it, and nothing else starts it (a push to a
branch does not). The task does the tagging with its checks:

```powershell
installer\publish-release.ps1 -Version 2.1.0 -DryRun   # every check, nothing tagged or pushed
installer\publish-release.ps1 -Version 2.1.0 -Watch    # tag v2.1.0, push it, follow the workflow run (needs gh)
```

In VS Code: *Terminal > Run Task > **publish-release-check** / **publish-release***, which ask for the version. The script refuses when the version
is not `major.minor.patch` or not newer than the existing `v*` tags, when something is uncommitted, when `CHANGELOG.md` has no sentence for the version (under its own heading or
under `## Unreleased`, see [the changelog](#the-changelog), which also says what the script then does with the heading), when the commit is not on GitHub yet or has no `release.yml`, or when the tag exists (here or on GitHub). It shows the commit, asks you to type the version again (and asks once more if the
branch is not `master`), and removes the local tag again if the push fails. `-Yes` skips the questions. By hand it is
`git tag -a v2.1.0 -m "Photo Liker 2.1.0"` and `git push origin v2.1.0`.

To follow a run that is going already (the window of `-Watch` was closed, or its watching broke), run the VS Code task *Terminal > Run Task > **watch-release*** or
`installer\watch-release.ps1` (`-Version 2.1.0` for the run of that tag; without it, the latest run). It ends with `Published: ...` or throws; it does not take the exit code of `gh run watch`
for the answer (a dropped connection stops the watch while the run goes on), it asks GitHub what the run is after every watch, and only a conclusion of `success` counts as published.

`.github\workflows\release.yml` then runs the tests of the test projects (except the long tests of the Computer voice window, `VoiceOverDialogTests`, which `build.yml` runs on every push), builds the installer with `build-installer.ps1 -Version 2.1.0`,
zips the same published folder and creates the GitHub release **Photo Liker 2.1.0** with `PhotoLiker-Setup-2.1.0.exe`,
`PhotoLiker-2.1.0-win-x64.zip` and `CHANGELOG.md`. Its notes are the sentences of version 2.1.0 from `CHANGELOG.md`, then `.github\release-intro.md` (how to install and update,
the SmartScreen warning, the ffmpeg licence); GitHub's own list of merged pull requests is not used any more. The workflow fails, and publishes nothing, if a test fails,
the tag is not of that form, or `CHANGELOG.md` has no sentence for the version (that is checked first, before anything is built). A release that turns out wrong is deleted on GitHub (*Releases > the release > Delete*) and made again with a new tag; a version number is not used twice.

A run that fails before it publishes anything (a test fails, say) leaves only the tag behind, and `publish-release.ps1` will not tag the same version again while it exists. Remove it with the
VS Code task *Terminal > Run Task > **remove-tag*** (`installer\remove-tag.ps1`): it lists the 5 newest versions among the tags and asks which one (a number, or the name of any tag), shows the commit it is on, and asks for the tag to be
typed again. It deletes the tag on GitHub first and then here (a tag that is only in one of the two places is deleted from that one; if GitHub refuses, nothing is deleted here). It refuses when GitHub has a release for the
tag (published, draft or pre-release; a run that died while it uploaded the files leaves a draft: delete the release first, in *Releases* on GitHub) or a run of the release workflow for it is still going, and when `gh` cannot be asked (not installed or not signed in) it
does not go on with `-Yes`. `-Tag v2.1.0` skips the list, `-DryRun` only says what it would do. By hand it is `git push origin --delete v2.1.0` and `git tag -d v2.1.0`.

What the [update button](#updating) of the About box relies on:

- The version of the tag is put on the program (`-p:Version=2.1.0`, which the project turns into the informational version): that is how the
  running program knows which release it is (`AppVersionInfo.ReleaseVersion`). Without the property the version is `0.0.0-dev`, a build that is
  no release (a plain `dotnet build`, the artifacts of `build.yml`), which is shown as such and is never offered a setup.
- The release has a file named `PhotoLiker-Setup-*.exe` (`UpdateChecker.InstallerPrefix`) among its files; GitHub's SHA-256 of it is checked
  after the download. Only a setup at `github.com/YBalan/PhotoLiker/releases/download/` is accepted.
- The latest release is the newest one that is neither a draft nor a pre-release (what the API's `releases/latest` returns), so a pre-release
  does not reach anyone through the button. GitHub allows 60 anonymous requests an hour from one address, plenty for a button that is pressed by hand.
- The setup is started as `PhotoLiker-Setup-x.exe /SILENT /SP- /NORESTARTAPPLICATIONS /Relaunch=1` (`UpdateLauncher.SetupArguments`); `/Relaunch=1` is read by
  `installer\PhotoLiker.iss`, which starts the program again at the end of a silent setup. A copy that has `unins000.exe` beside it (the setup
  puts it there) is replaced without a question; any other copy is asked first (see [Updating](#updating)). The window is closed by the program itself before
  the setup starts, so the setup does not have to close it (if it still finds it running, Windows' Restart Manager closes it, which the tests of the
  setup showed to work).
- The release has a file named `CHANGELOG.md` among its files, which is where the list **What's new** comes from (see [the changelog](#the-changelog)). It is asked for
  only when the release is newer than the program (or the program is no release), after the answer about the release and before anything is shown, so that both appear
  together; it is read by `UpdateChecker.GetChangelogAsync` (not more than 1 MB, from the same `releases/download/` address as the setup, waited for 8 seconds at most). If
  it is missing or does not come, the version is offered without the list and without an error.
- The logic is `UpdateChecker` and `Changelog` in Core (tested in `UpdateCheckerTests` and `ChangelogTests`, with a stand-in for GitHub); the button, the question, the
  list and the download are in `AboutDialog` (its list is tested in `PhotoLikerUI.Tests`, `AboutDialogChangesTests`, in the real box, also on small monitors), and the smoke
  tour presses them with a stand-in for GitHub (below).

### The changelog

`CHANGELOG.md` at the root says what each release changed, **one sentence per feature or fix**, newest release first. It is written for the person who is about to update, not for
the next developer: what they can do now or what no longer goes wrong, not which class changed. The same sentences are used in three places: the notes of the GitHub release
(`installer\Get-ChangelogSection.ps1 -Version 2.1.0` writes them out), the file `CHANGELOG.md` that the release carries, and the **What's new** list of the About box.

```markdown
## Unreleased

- Added Make a book: the photos become a PDF or EPUB book, with your text above and below each photo.

## 2.1.0 - 2026-11-30

- Fixed a crash when the folder of the photos is on a share that goes away.
```

- While you work, add sentences under `## Unreleased` (a heading at the top of the file). `publish-release.ps1 -Version 2.1.0` renames it to `## 2.1.0 - <today>` for you: after
  the confirmation it commits that one change (*Changelog for 2.1.0*), pushes the branch and only then tags, so the tag is on a commit GitHub has. `-DryRun` says so and changes nothing;
  if the push is rejected (GitHub has newer commits on the branch) the commit and the file are put back as they were. It needs a branch that is on GitHub (not a detached HEAD). If the
  section `## 2.1.0` is there already, nothing is renamed. `publish-release.ps1` and `release.yml` refuse a version that has no section with at least one sentence.
- A sentence is one line that starts with `- `, begins with a verb (*Added*, *Fixed*, *Changed*), ends with a full stop, and has no more than 160 characters. It is plain text,
  because the About box shows it as it is (no bold, backticks or links). A release that changes nothing you can see still gets one line that says so.
- `ChangelogFileTests` (in `PhotoLiker.Tests`) reads the real file and fails for a heading that is not `## Unreleased` or `## x.y.z - yyyy-mm-dd`, versions that are not newest first
  and once each, a section without a sentence, a line in a section that is not a sentence (the program would skip it without a word), and a sentence that breaks the rules above.
- The sentences are English only. The headings of the box (*What's new*, *Version x.y.z*) are in the language of the program.
- Releases before 4.0.1 are not in the file, nor are the ones since then that only changed tests; their GitHub releases have no list in the About box (it is made from
  the file the release carries, and the first releases carry none).

### Smoke tour

The unit tests cannot open a window, so `tools/SmokeTour` does: it generates a demo folder of photos (with EXIF and GPS
data), opens the real PhotoLiker window in **dark mode** and uses it the way a person would, checking what happens at
every step:

- the folder opens with the dark theme read from its settings file, and the window really is dark on screen;
- the arrow keys, <kbd>Home</kbd>, <kbd>End</kbd>, <kbd>PageUp</kbd>, <kbd>PageDown</kbd> (by the months of the files' dates),
  <kbd>Space</kbd> and the group keys move through the photos and copy and remove files in the Liked and group folders, a new
  photo brings the settings grid back to its top, and a number typed into **CurrentIndex** jumps to that photo;
- the strip above the viewer starts with the **I/E** button and has icons for Search and Faces;
- with real mouse clicks and key presses: after a value was typed into the settings grid, picked from a drop-down list or
  turned over by a double click, and after a click on the photo or a thumbnail while a value is still being edited, the
  arrow keys and <kbd>End</kbd> work on the photo again;
- the settings grid lists what it should, **LikedFolder** has the folder picker, and cancelling the dialog keeps the value;
- changing **GoThroughSubFolders** and **Extensions** reloads the folder with the right number of photos, and changing
  **SortOrder** lists the same photos oldest first, newest first or as the disk gives them, keeping the shown photo;
- <kbd>Delete</kbd> moves the photo (keeping its subfolder) to `Deleted`, shows the next one, and the folder is not listed
  again, also with the subfolders on; with the list emptied nothing is shown and the keys do nothing;
- **Rotate**, the two buttons in the right corner of the status bar (counterclockwise first, each showing its key, with a tooltip) and <kbd>Ctrl</kbd>+<kbd>+</kbd> /
  <kbd>Ctrl</kbd>+<kbd>-</kbd> (also with <kbd>Shift</kbd>, and the numpad keys), turn a photo that has an orientation by two bytes,
  four clicks give the file back byte for byte, the dates of the file become the date taken (and its Liked copy is renamed to the new
  id and still found); a JPEG without any EXIF gets the flag and the date of its file written into it as its Date Taken, and its
  copy in the Liked folder is renamed and still found (Space takes it away); a PNG is left alone;
- **the date rows of the metadata grid** can be edited: a typed date becomes the Date Taken (Original) of the photo and the dates of
  its file, in place; the File Date row changes the file only; a text that is no date is refused; a JPEG without a date taken shows
  `(none)` and gets one added (its Liked copy is renamed to the new id); the rows of a PNG are read-only;
- the EXIF and GPS rows are there, the map link is offered, every row of both grids has a description, and the **File Date**
  row says the file date is not the date taken;
- a folder opens from its saved list (one photo is taken out of the file to tell), <kbd>F5</kbd> lists it again, and a folder
  with two photos that comes and goes outside the app is found by the check that follows the opening, keeping the shown photo;
- **Align dates** opens its dialog, lists what would change without touching anything, sets the dates of the files (and of the
  copies in the Liked folders), leaves a log, sorts the list by the date taken, and finds nothing left to do the second time;
- photos that have no usable EXIF date can be given one (from their folder name, or typed): they move from **No usable EXIF
  date** to **Will change**, are marked "(given)", and get their file dates and, by default, the date as their Date Taken (Original),
  added to the photo although it had no place for it;
- **Remove empty folders** also lists photos that can not be read (here empty files), unticked, moves the ticked ones to
  `Deleted\Unreadable` and leaves a real photo and an empty note alone; looking again then finds the folder that is empty now;
- a double click with the real mouse on a row of the three dialogs reaches the right photo or folder (it is deleted first, so that
  nothing is launched, and what the dialog says about it names it), and a double click on the list with ticks leaves the tick alone;
- **Remove empty folders** lists the empty folders (one with only a hidden `Thumbs.db` too), the ticks follow the folder tree,
  and the button removes what is ticked and nothing else: a folder with another file, the group and Deleted folders and every photo stay;
- **Find duplicates** is shown real small photos in a camera folder, a date-named folder and a Deleted folder under other
  names: the date-named copy stays, a folder with a name of its own beats a camera folder, a group the folders can not decide waits
  for a choice (*Keep this one*) and a group can be left alone; the copy in a folder called Liked is not touched; the move
  goes to `Deleted\Duplicated` with the folder path and a log, and **Undo** (answered with the key of its Yes button) puts the copies back;
- the theme button switches to light and back;
- <kbd>0</kbd> fits the image to the viewer, and <kbd>O</kbd> saves into a group like any other letter;
- the settings file written on exit has relative paths, the legacy `GoThroughtSubFolders` key, the sort order and the dark theme.

```powershell
dotnet run -c Release --project tools\SmokeTour                              # the checks only
dotnet run -c Release --project tools\SmokeTour -- --screenshots docs\images # and the screenshots of this README
```

`--only-dialogs` runs another, shorter tour instead (on a fresh demo folder, about a minute): it likes four photos, takes a picture of the
toolbar (with the names of its buttons shown, a red ring round the Generate Video button), makes a video in the real Generate Video dialog with a cover (a title card it draws) and a song (a tone that ffmpeg makes)
and photographs the dialog empty, filled in and done, then opens the About box and checks that it lists the keys and that both pages of the
[user manual](#user-manual) are beside the program, and that <kbd>F1</kbd> opens the box and <kbd>F2</kbd> / <kbd>F3</kbd> hand the Ukrainian / English page
to the browser (the tour takes that call instead, so no browser is launched). It ends with the [update button](#updating) of the About box, pressed
for real with a stand-in for GitHub (nothing goes to the network): the same version, an error, a newer version (photographed), a copy that is not installed (asked first, answered No), a release without a setup file,
a build that is no release, Install answered No and then Yes (the setup is downloaded and checked, the window closes and hands the setup to the tour
instead of running it). Its pictures are `12-generate-video-button` to `16-about` and `27-about-update` of `docs\images`:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-dialogs --screenshots docs\images
```

`--only-search` is another: it indexes the demo folder **for real**, with the models the app has already downloaded (they are linked, read only, into
the tour's own data folder with a junction, which is taken out again; nothing is written to `%LocalAppData%\PhotoLiker`), presses **More like
this** on the first photo and photographs the search strip: `17-search-bar`, `18-search-wide` and `19-search-precise` of `docs\images`, and, with the
side panel narrowed so that the model box is on the strip, `20-search-model`, the box with its list open. It needs
those models (it says so and stops if they are not there), and takes a minute or two:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-search --screenshots docs\images
```

`--only-video` is a fourth: it makes two clips of 12 seconds with the ffmpeg of the app (a harbour, a drawn boat and a sunset; a drawn Christmas tree, a
drawn birthday cake and mountains), turns **SupportVideo** on and photographs a video's poster in the window and the player at 0:08 (`34-video-poster`,
`35-video-playing`), then indexes the photos **and the videos for real** (the models are linked as for `--only-search`), photographs the search strip
(`38-search-strip-video`), searches for `birthday cake` and photographs the strip of the moments under the video and the video playing from the moment that fits best
(`36-video-search`, `37-video-search-playing`), and ends with the slideshow on the whole screen, with a photo and with a video (`39-slideshow`, `40-slideshow-video`).
It takes about a minute:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-video --screenshots docs\images
```

`--only-people` opens the People window with 28 made-up people sorted into three groups (written to the tour's own data folder, no model is needed), selects
two of them and photographs it: `28-people-groups`. It takes a few seconds:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-people --screenshots docs\images
```

`--only-layout` does the frame of the window: it presses the three bars of the toolbar (`41-toolbar-names`), docks the panel with the grids at the bottom
(`42-panel-bottom`), floats it over the main window (`43-panel-float`; only the area of the main window is photographed, so nothing of the desktop is in the picture), and
checks the places of the toolbar, the panel, its splitter and its window as it goes, then lets the close button of the floating window dock the panel back. No model is needed, a few seconds:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-layout --screenshots docs\images
```

`--only-effects` makes the pictures of the two bars that float over the photo: a demo photo made grey (`11-forest-1950.jpg`, the forest scene) gets the Colorize bar (`44-colorize-bar`), the model
colours it, and the two sliders are moved (`45-colorized`); then the colour forest gets the Refocus bar with the focus where the depth model put it (`46-refocus-bar`), and a real click on the
nearest hills, with the blur and the haze turned up, makes `47-refocus-click`. The real colorizing and depth models do the work (the models folder of the app is linked into the tour's own
data folder, as for `--only-search`), so they must be there; it takes a minute or less:

```powershell
dotnet run -c Release --project tools\SmokeTour -- --only-effects --screenshots docs\images
```

The mouse pointer is parked in the corner of the screen before each picture, so that no tip of a button it rests on is in it. Run the modes one at a time, each as its own command: when one is started right
after another, Windows 11 can leave the title bar of the new window grey (as if it were not the active window), and then every picture of the window has a grey title bar. The tour without a flag makes the pictures `01-home` to
`11-light-theme` and `30-align-dates` to `33-find-duplicates` (it also leaves `30b-aligned` and `32b-unreadable-photos`, which no page uses). Only `29-face-menu-groups` is made by hand
(a menu of a face cut from the window, with made-up people).

`--only-language` is a third, short one: it changes the **Language** row of the settings grid to Ukrainian, checks that the buttons of the toolbar and
the search strip, the status bar, the help of the grid and the lines of the model box are Ukrainian at once and that the language went to
`global-config.json` and not to the settings file of the folder, opens the About box and the Align dates, Remove empty folders, Find duplicates and
Generate Video dialogs to check that their texts are Ukrainian (and no label is cut off), photographs them, puts a German language file in the folder
of the user's files to see that it joins the list, and changes the row back. Pass
`--screenshots <folder>` to keep the pictures (`20-language-english` ... `26-uk-generate-video`, not part of `docs\images`).

The exit code is 0 when every check passed. The window is photographed as it is on screen, and the last step clicks and
presses keys for real, so leave the mouse and the keyboard alone for the minute it takes. The demo photos go to `PhotoLikerDemo\Holiday` on the drive of the repository (change it with
`--demo-folder <path>`; `--keep` leaves it there afterwards); the tool only ever deletes a folder it made itself. Your own
settings and last folder are not touched.

## License

MIT, see [LICENSE.txt](LICENSE.txt). The program also ships with `ffmpeg.exe`, which is GPL v3 and not covered by it: see [Install](#install). It uses Vortice.Windows (MIT) for Direct3D 11.
The models that are downloaded on first use have their own licences (see [Photo search](#photo-search)); those of InsightFace are for
non-commercial use only.
