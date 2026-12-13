# PPEB File Transfer Interface

A portable Windows front end for moving files between your PC and the PicoPEB SD card over Wi-Fi, so you don't have to remove the card. It is based on the XFER file transfer tool by [JasonACT](https://forums.atariage.com/profile/82586-jasonact/) and released with his permission.

<p align="center"><img src="https://stridertr.github.io/ClassicGeekSoftware/ppeb-transfer.jpg" alt="PicoPEB Windows File Transfer GUI screenshot"></p>

## Download

**[Get the latest release](https://github.com/StriderTR/PPEBTransfer/releases/latest)**

Please see the PDF manual for detailed instructions.

## Features

- PC files and SD card files shown side by side
- Send and Get buttons, double-click and drag and drop
- A transfer queue with a progress bar and a log
- The settings line for the PPEB, ready to copy
- A warning for some cartridge files that may not load

## Requirements

- Windows 10 or 11 with .NET Framework 4.5 or later
- A TI-99/4A with a PicoPEB that has Wi-Fi (Pico W) and an SD card
- PicoPEB firmware dated 2025-12-16 or newer
- PC and PicoPEB on the same local network, with TCP port 10000 available on the PC

No installation is needed. It is a single portable `.exe`.

## Setup

1. Put `PPEBTransfer.exe` in a folder of its own.
2. Start it and click **Copy** next to **Line for autoload.cfg**.
3. Add that line to `autoload.cfg` in the top folder of the PicoPEB SD card, replacing any older `XFER` line.
4. Cold boot the TI. If Windows Firewall asks, allow the program.

## Use

1. Close `PPEB2_XFER` if it is running.
2. Click **Connect**.
3. On the TI, type `CALL PPEB`, press FCTN+7, then press T.
4. Send or get files.
5. Click **Disconnect** when finished.

The PicoPEB is unresponsive while connected. Click Disconnect to regain control of it.

## Limitations

- No deleting or renaming files, and no creating folders
- Whole folders cannot be transferred
- File contents are not verified after sending, so keep your own copies of important files
- Nothing is encrypted, including the Wi-Fi transfer

## A Windows warning

The program is not digitally signed, so Windows may warn you about it. Run only a copy you built yourself or got from a source you trust.

## Building from source

Put all the source files in one folder and double-click `Build.bat`. It uses the C# compiler included with the .NET Framework, so no development tools are needed.

## Credits

- **JasonACT:** PicoPEB (PPEB) and the XFER file transfer tool
- **The Classic Geek:** the idea, direction and testing
- **Claude** (Claude Sonnet 5.5): the interface, icon and manual

PicoPEB on GitHub: <https://github.com/hexbus/ppebcr-docs>

Visit [The Classic Geek blog](https://theclassicgeek.blogspot.com) and the [Software Repository](https://stridertr.github.io/ClassicGeekSoftware/).

## License

This front-end program is 100% open source and free for anyone to use or alter. It is provided as is, without any warranty. The PicoPEB hardware, its firmware and the original XFER tool are separate works with their own terms.
