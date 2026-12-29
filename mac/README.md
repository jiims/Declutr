# Declutr for the Mac

The same app as the Windows one, made for macOS 14 and later on Apple chips (M1 and newer). It has an Intel part too, but that is untested on a real Intel Mac. It is written in Swift and uses nothing from outside.

Choose one or more folders, and swipe through the photos, videos, PDF, Word and PowerPoint files in them: bin, keep or save for later. It also finds exact copies, similar photos, and photos that came out blurry or very dark, trims and shrinks videos, and shows what you cleared. What you bin waits in the app's own Bin. When you empty that, it goes to the Mac Trash.

## Open it the first time

Unzip `Declutr-Mac.zip` and move Declutr to Applications. It isn't signed with a paid Apple account, so macOS stops it the first time:

1. Open Declutr, and click Done in the message.
2. Open System Settings, then Privacy & Security, and scroll down.
3. Click Open Anyway beside Declutr, and confirm.

After that it opens like any other app. macOS also asks once before it may look in folders such as Downloads.

## Build it

You need Xcode, or its command line tools.

    ./build.sh

This makes `dist/Declutr.app` and `dist/Declutr-Mac.zip`.

## Test it

    swift test
    ./build.sh --tour

The tests make their own dummy files. A few of those end up in the Trash, because that is one of the things tested. The second line builds a version that walks through every page on a folder of dummy files. It needs `DECLUTR_DATA` and `DECLUTR_TOUR`, two folders to write in, so it never touches your own choices.

## How it is put together

- `Sources/DeclutrCore`: everything that isn't on screen. Files that move, go to the Trash or get compared are all handled here.
- `Sources/Declutr`: the window and its pages.
- `Tests`: the tests, and the maker of the dummy files.

## What it never does

- It never erases a file of yours. The Bin only uses the Mac's own Trash. On a disk without one, the file stays and the Bin says so.
- It looks at the size and date of a file again before it moves it. A file that changed stays.
- It doesn't go into libraries such as Photos, or into hidden files and links, and it doesn't download files that are only in iCloud.
- It doesn't use the internet.

Your choices are in `~/Library/Application Support/Declutr`.
