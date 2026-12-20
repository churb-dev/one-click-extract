<img src="docs/icon.png" width="96" alt="">

# Zipwell

One-click zip, rar and 7z extraction for Windows. Right-click a `.zip`, `.rar` or `.7z`, choose **Extract**, and its contents appear in a new folder next to it. The original file is never changed.

![The Zipwell installer](docs/setup.png)

## Install

1. Download **ZipwellSetup.exe** from the newest Zipwell version on the [releases page](../../releases).
2. Run it and click **Install**, then **Finish**.

It installs only for you and doesn't need administrator rights.

**"Windows protected your PC"?** Windows shows this for new apps that aren't signed with a paid certificate, and this one isn't. If you trust where you got the file, click **More info → Run anyway**. The full source code is here if you'd rather check it or build it yourself.

### VirusTotal scan

<!-- scan -->
[![VirusTotal result for v1.01](docs/virustotal/v1.01.png)](https://www.virustotal.com/gui/file/5c25c01dab0be055aa4f5b95bdf783a754044e7a5692039aef026706e947064c)

v1.01, [live report](https://www.virustotal.com/gui/file/5c25c01dab0be055aa4f5b95bdf783a754044e7a5692039aef026706e947064c)
<!-- /scan -->

A few engines may flag it. Open the live report to see which ones and why, and check the source code here if you're unsure.

### Open archives with a double-click

Windows only lets you choose a default app yourself. Click **Set up double-click...** at the end of setup, or go to **Settings → Apps → Default apps → Zipwell**, and choose Zipwell for each file type.

## What it does

- Extracts zip, rar, 7z, tar, gz, bz2, xz and split archives (`.part1.rar`, `.7z.001`).
- Extracts archives by itself when they finish downloading, if you want it to.
- Asks for a password only when there is one, and asks again if it's wrong. The question appears on top, over the folder you're extracting from.
- Never overwrites: if `Games` exists, you get `Games (2)`.
- Cleans up after itself if an archive is damaged or you cancel.
- Tells you when there's a new version and updates with one click. It can clear out old installers too.
- Works offline and collects nothing. The only site it contacts is GitHub, once a day, to look for a new version.

It only extracts. It doesn't create archives.

### Automatic extraction

With **Automatically extract archives I download** on, a small part of Zipwell starts with Windows and watches your Downloads folder.

- It only acts on files your browser marks as downloaded. Archives you make or copy there yourself are left alone.
- It waits while a full-screen game or film is in front.
- It never opens or runs what's inside, and the original archive stays where it is.
- Split archives (`.part1.rar`, `.7z.001`) aren't automatic. Right-click one when all the parts are there.

## What setup changes

You can turn each of these off in the setup window. To change your mind later, run setup again:

- **Automatically extract archives I download**: runs in the background, as described above.
- **Show the Zipwell icon on archives**
- **Tell me when there's a new version**
- **Always show the full right-click menu** (Windows 11): brings back the classic menu for all files, so Extract isn't hidden under "Show more options".
- **Hide other extract tools from the right-click menu**: hides Windows' "Extract All" and the menus of WinRAR, 7-Zip, NanaZip, Bandizip, PeaZip and WinZip, so **Extract** is the only one. Their "Add to archive" items are part of the same menus, so those are hidden too. The programs stay installed and still work when you open them.

Uninstalling from **Settings → Apps** puts your previous settings back. Restart afterwards to see the old menu.

## Coming from Extract?

Zipwell used to be called Extract. If you have Extract 1.4, download and run **ZipwellSetup.exe** once. It replaces the old version, keeps your settings, and updates itself from then on.

## Requirements

64-bit Windows 11, or Windows 10 version 1903 or later.

## Build it yourself

No developer tools needed, because Windows includes the compiler:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`test.ps1` runs the extraction tests (it needs WinRAR to create sample `.rar` files). `tests\install-check.ps1` and `tests\update-check.ps1` test setup and updating, and change your real settings while they run.

To publish a new version, follow the steps at the top of `publish.ps1`.

## Credits

Extraction is done by [7-Zip](https://www.7-zip.org) 26.06 by Igor Pavlov, included unmodified in `engine`. 7-Zip is licensed under the GNU LGPL, with the unRAR restriction and BSD licenses for some parts: see [engine/License.txt](engine/License.txt). Its source code is at [github.com/ip7z/7zip](https://github.com/ip7z/7zip).

Not affiliated with 7-Zip or WinRAR.
