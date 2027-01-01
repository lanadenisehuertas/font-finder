<img src="site/icon.svg" width="72" alt="">

# Font Finder

A small Windows app for the fonts already on your PC. Type a line, set the width you have, and see the line in each of your fonts. It marks the ones that are too wide or missing a character.

Everything happens on your PC. The app comes with no fonts of its own, has no account and makes no network connections.

<p>
<img src="site/img/list.png" width="300" alt="A list of font families, each showing the line Café Luna, from ₱250. One is marked as 73 pixels too wide and missing the ₱ sign.">
<img src="site/img/inspector.png" width="300" alt="A variable font opened, with width and weight sliders and nine named styles.">
</p>

[See the landing page](https://font-finder-tan.vercel.app/)

## Download

Get `FontFinder.exe` from the [releases page](https://github.com/lanadenisehuertas/font-finder/releases) and open it. It is one 156 MB file, and there is nothing to install.

It has been tested on Windows 11. It should run on 64-bit Windows 10 from version 2004. The app is not code-signed, so Windows asks you to confirm the first time.

## What it does

- Lists the fonts installed in Windows and any font folders you add, and leaves the files where they are.
- Shows your text in each font at its real size, and says how many pixels too wide it is.
- Names any character a font does not have. It does not swap in another font without telling you.
- Filters by form, weight, width, mood, script, OpenType feature, and whether the font supports your text.
- Opens variable fonts with their real sliders, and saves the exact values to a project.
- Compares shortlisted fonts side by side, including two settings of the same family.
- Lists new fonts by itself when you install them or drop them into a folder it watches.
- Deletes fonts to the Recycle Bin after showing you each file.
- Comes up with Ctrl Alt Shift F and leaves the cursor where you were typing.

The [user guide](docs/USER-GUIDE.md) covers everyday use and the known limitations. The [test report](docs/TEST-REPORT.md) lists what was tested, what missed its target and what has not been tested.

## Build it

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/lanadenisehuertas/font-finder
cd font-finder
dotnet test tests\FontFinder.Tests     # unit tests
tools\package.ps1                      # makes dist\Font Finder\FontFinder.exe, the download
```

If PowerShell blocks the script, run `powershell -ExecutionPolicy Bypass -File tools\package.ps1`.

| Folder | Contents |
| --- | --- |
| `src/FontFinder.Core` | Reading fonts, drawing, search, the index and your library |
| `src/FontFinder.App` | The window |
| `src/FontFinder.Worker` | The font reader on its own, for the unit tests. The app starts a second copy of itself to read font files, with a time and memory limit, so a damaged font cannot take the window down |
| `tests` | Unit tests, with fonts generated for this project |
| `tools` | Packaging, benchmark and scripts that test the running app |
| `site` | The landing page |

The landing page is plain HTML, CSS and JavaScript with no build step. Its cut-down fonts come from `tools/make_web_fonts.py`, and its pictures of the app from `tools/web-shots.ps1`. The app window on the page is a working sample written in `site/window.js`. Vercel publishes `site/` each time `main` changes, and builds a preview for each pull request.

Set `FONTFINDER_DATA` to a folder to run the app without touching your own library.

## Licence

[MIT](LICENSE). Other people's work is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
