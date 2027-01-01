# Font Finder user guide

Font Finder shows the fonts that are on your PC: the ones installed in Windows and any in folders you add. It comes with no fonts of its own and does not download any.

## Start

Put `FontFinder.exe` anywhere and open it. It is one file and nothing is installed. The app is not code-signed, so Windows may say it protected your PC. Choose **More info**, then **Run anyway**, only if you got the file from this project's releases page.

The first start reads every font once. You can use the list while it does that.

## Find a font

1. Type or paste the line you are setting under **Preview text**.
2. Set the size you will use, in pixels.
3. Drag the marker on the ruler to the width you have. Letters past the marker turn red, and each font says how many pixels too wide it is.
4. Open **Filters** for form, weight, width, mood and more. **Supports my text** hides every font that lacks one of your characters.

A character that a font does not have is left as a gap and named. Font Finder never swaps in another font without saying so.

| Key | What it does |
| --- | --- |
| Ctrl Alt Shift F | Show or hide the window from any app |
| Esc | Go back, or hide the window |
| Up and Down | Move through the list |
| Enter | Open the font |
| Delete | Delete the font, after you confirm |

You can change the shortcut in **Settings**. If another app already uses it, Font Finder tells you.

## Compare and keep

- Press **+** on a font to shortlist it, then choose **Compare**.
- Open a variable font to move its real sliders. You can shortlist two settings of the same family.
- **Save to a project** keeps the font, size, tracking and axis values under a name such as "Headline" or "Price".
- **Copy specification** puts the same details on the clipboard for a designer or developer.

## Add fonts

New fonts show up by themselves. Font Finder watches the Windows fonts, your Downloads folder and any folder you add in **Fonts and folders**. If a ZIP with fonts arrives in a watched folder, it offers to extract it next to the ZIP.

Folders are read in place. A font marked **Preview only** is not installed, so other apps cannot see it yet. **How to install this font** explains what to do.

## Delete fonts

Open a font and choose **More actions**, then **Delete this font**. You can also right-click it in the list or press Delete.

You see each file first, and whether a project uses it. Ticked files go to the Recycle Bin. If Windows would delete a file for good instead, for example because the bin is off for that drive, Font Finder leaves the file alone. To bring an installed font back, restore the file, then right-click it in File Explorer and choose **Install**.

Fonts in the Windows fonts folder belong to Windows or to all users, so Font Finder does not delete them. It opens the Windows font settings instead.

## Back up

**Settings** has **Save a backup** and **Restore a backup**. A backup holds your tags, projects, saved filters and settings. It does not hold font files.

## Your data

Everything stays in `%LOCALAPPDATA%\Font Finder`. The app has no account and no network code. Your sample text is written to disk only if you tick **Save the sample text too** when you save a choice.

To remove the app, delete its folder and that data folder.

## Known limitations

- The window cannot float over a game or video in exclusive full screen, or over the Windows sign-in and permission screens.
- Another always-on-top window can cover it.
- "Installed" means Windows lists the font. A design app may still need a restart before it shows it.
- Shape, mood and use are partly guesses. Open the font to see the reason, and correct it there.
- The glyph browser draws colour glyphs in one colour. The list draws them in full colour.
- Font Finder shows no opinion on licences. It shows only the note you write.
- Old Type 1 fonts (`.pfb`) are listed as unavailable, because current Windows text tools do not draw them.
