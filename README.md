<img src="docs/icon.png" alt="" width="96" align="right">

# Screen Ruler

[![build](https://github.com/finn-1o8/screen-ruler/actions/workflows/build.yml/badge.svg)](https://github.com/finn-1o8/screen-ruler/actions/workflows/build.yml)

A real ruler for your Windows screen. A centimetre on the ruler is a centimetre in real life, and you can prove it with a bank card.

![The ruler, with centimetres on top, inches below and a live reading in the middle](docs/ruler.png)

Most on-screen rulers count pixels, or guess your screen size and come out wrong. This one reads the physical size your monitor reports, then lets you check it against something you own.

**[Download ScreenRuler.exe](https://github.com/finn-1o8/screen-ruler/releases/latest/download/ScreenRuler.exe)** for Windows 10 or 11. It's one small file, with nothing to install.

## What it does

- Centimetres and millimetres on one side, inches on the other
- Live reading in mm and inches as you move the mouse
- Horizontal or vertical, any length up to the full screen
- Stays on top of other windows, and can be made see-through
- Ignores Windows display scaling and browser zoom
- Remembers a separate calibration for each monitor

## Getting started

1. Download `ScreenRuler.exe`, put it wherever you like and open it.
2. The first time, it shows a white box the size of a bank card. Hold a card up to it.
3. If the card fits, click **Save**. If not, move the red line to the card's right edge, then click **Save**.

![The calibration screen, with a box the size of a bank card](docs/calibrate.png)

For a finer calibration, use a longer object. A4 paper and a real 20 cm ruler are built in.

Windows may say it "protected your PC", because the app isn't code-signed. Click **More info**, then **Run anyway**. If Smart App Control is on, Windows may block it completely.

## Controls

| To | Do this |
|---|---|
| Measure | Put the 0 end on one edge and point the mouse at the other |
| Move | Drag, or use the arrow keys (hold Shift for 10 pixels) |
| Change length | Drag the far end, or press `F` for full screen / 30 cm |
| Rotate | The **Rotate** button, or `R` |
| Calibrate | The **Calibrate** button, or `C` |
| Minimise | The **–** button, or `M` |
| Close | The **×** button, or `Esc` |
| Make see-through, and more | The **☰** button, or right-click |

## Accuracy

Every mark is drawn within half a pixel of its true position, and errors don't add up along the ruler. Monitors report their size in whole millimetres, and some report it wrongly, so check with a card before you rely on it. Calibrate again if you change to a resolution with a different shape.

It's made for everyday measuring, not engineering tolerances.

## Privacy and security

- **No network access.** There's no telemetry, account or update check.
- **No administrator rights.**
- **What it reads:** your monitor's size and ID, from Windows.
- **What it saves:** ruler length, direction and calibration, in `%LOCALAPPDATA%\ScreenRuler\settings.txt`. Delete that folder to remove every trace.
- **Verifiable download:** GitHub builds the release from the code in this repo. With the [GitHub CLI](https://cli.github.com) you can check your copy:

```
gh attestation verify ScreenRuler.exe --repo finn-1o8/screen-ruler
```

## Build it yourself

You don't need to install anything. Run `src\build.bat`, which uses the C# compiler included with Windows. All the code is in [one file](src/ScreenRuler.cs).

To add desktop and Start menu shortcuts and an Installed apps entry, run this after building:

```
powershell -ExecutionPolicy Bypass -File src\install.ps1
```

## Licence

[MIT](LICENSE)
