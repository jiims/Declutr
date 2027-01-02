# Declutr

A free photo, video and document cleaner for Windows and Mac. Choose any folder, and Declutr shows what is in it one at a time, the biggest first: **left to bin, right to keep, up to save for later**. Use the arrow keys, your own keys, the mouse or a touch screen.

Binning a file doesn't move it yet. When you empty the Bin, your files go to the Windows Recycle Bin, or the Trash on a Mac, where you can still get them back.

![Swiping through photos in Declutr: right to keep, left to bin, up for later](docs/swipe.gif)

**[Download Declutr.exe](https://github.com/jiims/Declutr/releases/latest/download/Declutr.exe)** for Windows 10 and 11, or **[Declutr for Mac](https://github.com/jiims/Declutr/releases/latest/download/Declutr-Mac.zip)** for Macs with an Apple chip (M1 or newer) and macOS 14 or later. It is free, and your files never leave your computer.

| | |
|---|---|
| ![The start page](docs/start.jpg)<br>**See what takes up space.** Start with the biggest files, or pick videos, photos, screenshots or documents. | ![A video playing on the card](docs/video.jpg)<br>**Watch before you decide.** Videos play on the card, and you can trim them. |
| ![Groups of similar photos](docs/similar.jpg)<br>**Similar photos.** Keep the best shot and bin the rest. | ![Sets of exact copies](docs/copies.jpg)<br>**Exact copies.** Find the same file saved twice. |
| ![A Word file on the card](docs/document.jpg)<br>**Documents too.** Read the pages of PDF, Word and PowerPoint files, without Office. | ![A page of blurry and dark photos](docs/blurry.jpg)<br>**Blurry or dark.** Bin the bad shots in one go. |
| ![A folder as a grid](docs/grid.jpg)<br>**See a whole folder** as a grid, with what you chose for each file. | ![Charts of what was binned and kept](docs/stats.jpg)<br>**Stats.** See how much you swiped and how much space you cleared. |

The pictures, files and numbers in these screenshots are made up.

## Start

Double-click `Declutr.exe`. There is nothing to install. It works on 64-bit Windows 10 and 11.

If there is no `Declutr.exe` here yet, double-click `build.bat`. It takes a few seconds and uses the compiler that is already part of Windows. If Windows says "Windows protected your PC", that is because the app isn't signed.

## On a Mac

The Mac app is made for Apple chips (M1 and newer) and needs macOS 14 or later. It was tested on an Apple M1 with macOS 27. It may open on an Intel Mac too, but that is untested.

Unzip `Declutr-Mac.zip` and open Declutr. The first time, macOS stops it because the app isn't signed by Apple: click **Done**, then go to System Settings > Privacy & Security and click **Open Anyway**.

It does the same as the Windows app, except that:

- files go to the Mac Trash
- it doesn't update itself, but Settings has a button that opens the releases page
- Word and PowerPoint previews look the way the Mac shows them
- Photos libraries, and files that are only in iCloud, are skipped
- undo is Cmd+Z, and sizes are counted the way Finder does

The code is in the `mac` folder. The rest of this page is about the Windows app.

## What it does

- Biggest first, newest, oldest or shuffled
- Videos, photos, screenshots, months or a single folder. What you swiped in one folder stays swiped when you open the folder above it
- See everything in a folder as a grid that fits the window, with a slider for the picture size
- PDF, Word and PowerPoint files, with a preview of their pages. Turn pages with the wheel or the buttons, and press Space to read one large
- Several folders at once, also on different drives. Copies and similar photos are found across all of them
- Exact copies: finds files that are the same byte for byte, and always leaves one. This and similar photos are looked for in the background as soon as you open a folder
- Similar photos: groups shots of the same moment, also when people change their pose, so you can keep the best one, or a few that differ. Seen large, ↓ puts a photo in the Bin and ↑ takes it back or keeps it
- Blurry or dark: gathers photos that look out of focus or almost black, so you can bin them in one go. It is a guess, so have a look first
- Shrink videos: makes big MP4 and MOV videos smaller with the converter in Windows, at 1080p or in their own size
- Move: one key sends a file to a folder you choose, and undo brings it back
- Saved for later, undo for every swipe, and choices that are remembered when you come back
- Videos and GIFs play right on the card, with a timeline and a volume slider that remembers its level
- Trim MP4 and MOV videos without losing quality, as a new clip or in the original's place (the original then goes to the Windows Recycle Bin)
- One Bin for every folder you open. You can empty all of it, or only the open folder's part
- Stats: charts and numbers for what you binned, kept and cleared, by day, month, time of day, kind and folder, and a CSV file for a spreadsheet
- Light, dark or the same as Windows

| Key | Does | |
|---|---|---|
| ← | Bin | All of these can be changed in Settings. |
| → | Keep | |
| ↑ | Save for later | |
| ↓ or Ctrl+Z | Undo | Ctrl+Z always works. |
| Space, M | Play or pause, sound | On a document, Space makes the page large. |
| Page Up, Page Down | Turn the page of a document | |
| Enter, E | Open in another app, show in its folder | |
| F | Move to your folder | Shift+F chooses another folder first. |
| Esc | Back | |

## How it keeps your files safe

- It has no way to erase a file for good. If Windows would erase a file instead of recycling it (a USB stick, a file too big for the Recycle Bin, a very long path), the file stays where it is and the Bin says why. Some of those can go to a folder called `_Swiped to delete` instead.
- Moving a file never overwrites another one.
- A shrunk video is a new file with "(small)" in its name. The original goes to the Recycle Bin only after the new one has been checked for length, picture and sound. If the original can't go there, it stays and the new one is removed. The filming date is kept. The place it was filmed isn't. HDR, 360 degree and multi-track videos are left alone.
- It stops when the Recycle Bin is full, because Windows would otherwise erase the oldest things in it.
- A file that changed after you swiped it is left alone.
- Your files never leave your PC. Files that are only in the cloud (OneDrive) are skipped, so nothing is downloaded either.
- It skips hidden files, shortcuts and linked folders.

## Updates

When it opens, Declutr asks GitHub whether there is a new version, downloads it, and uses it the next time you open it. That is the only time it goes online, apart from the **Search for updates** button in Settings, and you can turn it off there. Your choices and settings stay as they are.

Every update is signed with a key that isn't on GitHub, and Declutr refuses one that isn't genuine. The version before it stays in the `data` folder.

Your choices and settings are in the `data` folder next to the app.

## Which files it can show

JPG, PNG, GIF, BMP, WebP, TIFF, HEIC, AVIF and camera raw, and MP4, MOV, MKV, AVI, WMV, WebM and more. Some, such as HEIC and HEVC, need Microsoft's free or paid extension from the Microsoft Store. A file that Windows can't show can still be swiped or opened in another app.

PDF, DOC, DOCX, PPT and PPTX too, and Office isn't needed. PDF pages look exactly as they are. Word and PowerPoint previews are drawn by Declutr, so the layout can differ a little from Office, and a chart is only a box with its title. Of older Word files (DOC) you see only the text, and of older PowerPoint files (PPT) the text and pictures. A file with a password can't be shown.

## Tests

`tests\test.bat <new work folder>` makes dummy photos, videos and documents and tests the app on them. It needs Python with Pillow, and ffmpeg. A few dummy files end up in your Recycle Bin.

## Making a new version

Raise `Version` in `src\Info.cs`, write what changed in `release\notes.md`, commit and push, then run `tools\release.ps1 -Publish`. It needs the private signing key. If you make your own version of Declutr, put your own public key and address in `src\Update.cs`.

## Licence

MIT. See `LICENSE`. The font is [Host Grotesk](https://github.com/Element-Type/HostGrotesk), under the SIL Open Font License in `fonts/OFL.txt`.
