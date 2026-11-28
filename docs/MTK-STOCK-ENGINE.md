# MediaTek live GPT / Read Back — external stock service engine

## Scope and limitations

Alalmie Tool Pro has an **optional integration** with a separately installed Python **MTKClient** engine. Alalmie does not bundle or implement MTKClient's proprietary/undocumented device protocol stack. MTKClient is GPLv3; review license/distribution requirements before any commercial packaging. See https://github.com/bkerler/mtkclient

The integration exposes ONLY these MTKClient subcommands:

- `gpt <output-directory> --stock --loader <DA.bin> [--preloader <preloader.bin>]` to connect/submit the standard DA (if accepted), fetch actual device GPT into a fresh directory, and validate the *primary GPT header and partition array CRC32*, LBA bounds, no overlap, and safe names;
- `r <partition-name> <output.bin.partial> --stock --loader <DA.bin> [--preloader <preloader.bin>]` to read one GPT-selected partition; rename to `.bin` only when the file matches expected byte count.

No authentication bypass, exploit, root, erase, flash, format, FRP removal, or password recovery is implemented. The adapter does not decrypt userdata. A DA file's chipset metadata is NOT proof the phone will accept it. If the phone requires authorized signing/certificates, stop and use a manufacturer-approved service workflow.

## Windows preparation (once)

1. Install a supported Python 3 distribution and confirm `python --version` in PowerShell.
2. Obtain **MTKClient** from its official repository, then install its documented dependencies / USB drivers in that environment. **Do not point the app to an arbitrary untrusted Python script.**
3. Open Alalmie Tool Pro > MediaTek / Infinix BROM. Select your **Local DA** (e.g., MT6761.bin), optionally a matching **Preloader / EMI** file, and the actual **MTKClient mtk.py** script.
4. Connect one device only, with the correct manufacturer-authorized access. Press **DA Upload + GPT** or **Read GPT (device)**. Both commands necessarily upload/initialize the DA as part of a new external session; "DA Upload" is NOT a persistent upload-only session.
5. When device GPT is verified, press **Read Back (device)**, select a GPT-listed partition, and choose an output `.bin` filename. The engine reconnects in stock mode. Make sure the **same device** is connected.
6. Watch Operation Log and progress; **Stop** cancels and kills the external process tree. Incomplete `.partial` files are deleted if possible.

The original **DA Preflight (Read Info)** button is deliberately **offline DA validation plus BROM identification only** and is not a live DA uploader.

## Reliability and safety

- The GPT capture is saved to `%LOCALAPPDATA%\AlalmieTool\MtkGpt\...`; its SHA-256 appears in the log.
- The readback destination must be a fresh `.bin` file, with space for the expected partition length. A partial or incorrect-size result is never presented as a success.
- Raw GPT names are validated to avoid unsafe file/CLI names. In this release, the app can choose **one** partition for each Read Back.
- MTKClient runs in a separate Python process. Actual device I/O is performed by the external engine and is **not** implemented by Alalmie's native C# COM reader.
- Hardware support depends on DA acceptance, device security settings, appropriate drivers, EMI/preloader, MTKClient version, and device reconnection. No MT6761 physical-device test has been performed by this development session.
- Neither the standalone Windows build nor the smoke test can prove DA hardware compatibility: synthetic smoke tests cover only local DA/GPT parsers.

## Test expectation

Successful **Read GPT** must produce `gpt.bin` with validated header and entry CRCs and at least one partition entry. Successful **Read Back** must produce a full-size `.bin` from a named GPT partition. For issues, copy only sanitized Operation Log text—remove personal IDs/IMEI before sharing.
