# UGREEN Mouse Fix

Small Windows tray app that slows only one selected mouse. It is meant for a high-DPI UGREEN vertical mouse while leaving another older mouse alone.

## Run it

Double-click `Run UGREEN Mouse Fix.bat`.

If `UgreenMouseFix.exe` has not been built yet, the launcher will build it with Windows' built-in C# compiler first.

The first time it runs, it will show a selector window with the mouse devices Windows reports. Select the mouse to slow and press `Apply to selected`.

If the device names are hard to tell apart, press `Detect by movement`, then move only the UGREEN mouse.

## Adjust speed

Right-click the tray icon named `UGREEN Mouse Fix`, then choose `Speed`.

The default is `45%`, which usually makes a fast mouse feel much closer to a normal office mouse.

## Match another mouse

Right-click the tray icon and choose `Match another mouse...`.

Choose the mouse to adjust and the mouse to match. Enter a measured distance, such as `10 cm`, then record that same physical movement with each mouse. The app estimates each mouse's DPI and saves the scale needed to match them.

You can also measure only the UGREEN mouse, type a manual target DPI such as `800`, and press `Apply target DPI`.

## Choose the mouse again

Open `UGREEN Mouse Fix` from the Start Menu, or right-click the tray icon and choose `Select mouse...`.

## Start with Windows

Press `Win + R`, type `shell:startup`, and press Enter. Put a shortcut to `Run UGREEN Mouse Fix.bat` in that folder.

## How it works

Windows normally has one pointer speed for all mice. This app listens to Windows Raw Input so it can tell which physical mouse moved. When the selected mouse moves, it sends a small corrective movement in the opposite direction, making that device feel slower without changing the other mouse.
