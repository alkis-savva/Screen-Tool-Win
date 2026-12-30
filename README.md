# Screen Tool Win

Screen Tool Win is a portable Windows 11 screenshot tool and screen recorder. Annotate screenshots, copy text with OCR, or record MP4 video with system audio and microphone input.

**[Download ScreenToolWin.exe](https://github.com/Alkouras/Screen-Tool-Win/releases/latest/download/ScreenToolWin.exe)** · No installation required. Save it in a writable folder.

Upgrading from ScreenshotTool.exe? Exit the old app and copy ScreenshotTool.ini to ScreenToolWin.ini to keep your settings.

## Use

Double-click `ScreenToolWin.exe`. It sits next to the clock and takes over PRT SC while it runs.

1. Press **PRT SC** or **Ctrl+Shift+X** and drag to select an area. Drag its edges to resize it, or drag inside to move it.
2. Draw on it if you like: pen, line, arrow, rectangle, highlighter, text, hide. Click the active tool again to go back to moving the area.
3. Leave **Screenshot** chosen to copy the picture, copy the text in it, or save, with the buttons, the keys below, or by right-clicking.

## Record

1. Select an area and choose **Record** (or Ctrl+R).
2. Pick Low, Medium or High quality. The largest expected file size for an hour is shown.
3. Switch **PC sound** and **Microphone** on or off, then **Start recording**. It begins after 3 seconds.
4. **Pause** or **Stop** on the bar, or stop with Ctrl+Shift+R.

Videos are MP4, 30 pictures a second, up to 1 hour, in the `Recordings` folder next to the exe. They are never deleted for you.
A red border shows the area while you record. The border and the bar are not in the video. Drawings and Hide are for screenshots only.
If the PC goes off while recording, start the tool again: it repairs the video and adds (recovered) to its name.

**How to use** (F1, the ? button or the tray icon) explains all of this in the tool.

## Screenshots

**Hide** covers names, emails or passwords with solid black. Nothing under it can be recovered from the copied or saved picture.

| Key | Does |
|---|---|
| Ctrl+R | Switch between Screenshot and Record |
| Tab, Space | Move between the buttons, press one |
| Ctrl+C or Enter | Copy and close |
| Ctrl+T | Copy the text in the picture and close |
| Ctrl+S | Save as PNG, JPG or BMP |
| Ctrl+H | History: open the folder with recent screenshots and close |
| Ctrl+Z | Undo the last drawing |
| Ctrl+A | Select everything, on all monitors |
| Mouse wheel | Thicker or thinner lines, larger or smaller text |
| Esc | Cancel the text being typed, or close |

**Copy text** reads the picture with the text recognition inside Windows; nothing is uploaded. Greek needs its Windows language
feature (`Language.OCR~~~el-GR~0.0.1.0`). It can misread or skip things, so check numbers, code and file paths.

Every picture you copy is also kept in the `Recent screenshots` folder next to the exe, the newest 50. Open it with the
**History** button, or right-click the tray icon for **Open recent screenshots**. There you can also switch **Keep recent screenshots** off. Switching it off does not delete the ones already there.

Right-click the tray icon for **Start with Windows** and **Exit**. After Exit, PRT SC does what Windows does with it again.
Alt, Ctrl, Shift or Win together with PRT SC are left to Windows.

Color, size, last save folder and whether to keep recent screenshots, recording quality and sound are remembered in `ScreenToolWin.ini` next to the exe.
`ScreenToolWin.log` notes each PRT SC or Ctrl+Shift+X press and what the tool did, to help find problems. No other keys are noted.
If you move the folder, switch **Start with Windows** on again.

## Change

`build.cmd` builds the exe with the C# 5 compiler that is part of Windows (so no newer C# syntax). Exit the tool first.
`test.cmd` runs the quick tests, on a made-up screen. `test.cmd hour` records a full hour on a sped-up clock (about 90 seconds).
`test.cmd live` records a small test window and one soft beep with the real screen and sound.

- `src/Program.cs`: tray icon, PRT SC key, settings, taking the picture
- `src/Overlay.cs`: selecting, buttons, keys, copy and save
- `src/Shapes.cs`: the drawing tools
- `src/Recent.cs`: the recent screenshots folder
- `src/Ocr.cs`: reading text in pictures
- `src/Ui.cs`, `src/Guide.cs`: colors and buttons, the How to use window
- `src/RecordingBar.cs`: the bar with the time, Pause and Stop
- `src/Recorder.cs`, `src/Sound.cs`, `src/Media.cs`: recording picture and sound with the video encoder in Windows
- `src/Mp4.cs`: turns the crash-safe file into a normal MP4 when a recording ends
