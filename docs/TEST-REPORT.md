# Test report

Version 0.1.0, 30 December 2026.

Test computer: Ryzen 7 4800H (8 cores, 16 threads), 23.4 GB of memory, Windows 11 Home build 26300, one 1920 × 1080 display. The benchmark ran on the packaged release build.

## Speed

The benchmark library has 11,672 faces in 3,361 families.

| Measure | Target | Computer in normal use | Processor above 95% from other programs |
| --- | --- | --- | --- |
| Open to a filled list, fonts already indexed | under 2 s | **3.8 to 4.4 s, missed** | **6.8 to 8.9 s, missed** |
| Bring back the hidden window, median | under 200 ms | 25 ms | 32 to 33 ms |
| Bring back the hidden window, slowest | under 200 ms | 61 ms | 50 ms |
| Redraw the list after an edit, median | none set | 34 ms | 82 to 151 ms |
| Redraw the list after an edit, 95th percentile | under 100 ms | 52 ms | **540 to 1,380 ms, missed** |
| Processor use over 60 idle seconds | under 1% | 0.13% of one core | 2.84% of one core, or 0.18% of the processor |
| Private working set, settled | under 150 MB | 147 MB | 150.06 MB |

The first scan of the whole library took 75 s in normal use and 237 s with the processor busy. No font failed and the longest pause between two fonts was 0.5 s. The first specimens appeared after 14 s in both cases. Peak working set during that scan was 312 to 324 MB.

Starting is slower than the target even with a small library (3.1 to 3.3 s with 22 faces). Most of that time goes to building and drawing the window. The first start after unpacking can take 8 to 14 s, while Windows scans the new files. The palette stays open in the background, and the shortcut brings it back in the times above.

Earlier versions were changed after this benchmark found idle work (20% of one core) and high memory use (218 MB).

## Unit tests

66 of 66 passed in the last full run. They use fonts generated for this project (`tools/make_fixtures.py`) and cover:

- exact faces, collections, variable axes, OpenType features and two fonts with the same name
- missing characters, combining accents, Arabic, Devanagari, Japanese, emoji sequences and empty text
- damaged fonts, a font reader that crashes and one that hangs
- moved, replaced and unplugged fonts, with tags and projects kept
- a damaged index, a damaged library, backup and restore
- new fonts, deleted fonts and unsafe ZIP files
- a deletion that Windows would make permanent, which is refused

`Worker_crash_and_hang_are_contained` failed in one earlier full run. The font reader had started slowly on a busy computer and the test timed out. The app now allows a new reader 30 more seconds before it blames a font.

## Tests on the running app

These scripts drive the packaged app through Windows UI Automation. They use the mouse and the active window, so leave the computer alone while they run.

| Script | What it checks | Release build |
| --- | --- | --- |
| `tools/acceptance.ps1` | The café menu scenario: a missing ₱, a line wider than 320 px, two saved variations that survive a restart | Not completed, see below |
| `tools/delete-check.ps1` | A new font appears by itself (4 to 20 s). Deleting it removes the file and its registry entry, updates the list (0.4 to 2.1 s) and leaves it in the Recycle Bin | Passed, see below |
| `tools/robust-check.ps1` | A shortcut already in use, focus staying in the other program, staying on top, a 10,000-character paste, no network sockets, a damaged index, font files unchanged byte for byte | Passed |

`acceptance.ps1` passed in full on an earlier build. On the release build its first 10 checks passed, then somebody typed on the computer while the script was entering a project name. The script could not find the project under the expected name and stopped. The library file held both variations with the right axis values, but the last two checks did not run.

`delete-check.ps1` reported the registry entry as still present on the release build, because it looked before the app had finished. The entry was gone when checked by hand. The script now waits up to 5 seconds and has not been run again since.

## Not tested

- Figma or another design app as the program underneath. Only Character Map was used.
- Two monitors, mixed display scaling, and a window coming back from an unplugged monitor
- Windows 10
- High contrast, and a screen reader used by a person
- Deleting a font on a drive whose Recycle Bin is turned off in Windows. The refusal was tested by asking Windows for a permanent deletion.
- Fast scrolling and filter changes during a scan. The parts were tested separately.

Known limitations are in the [user guide](USER-GUIDE.md#known-limitations).
