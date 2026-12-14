# Security Policy

## Safe User-Mode Architecture

Windows 11 MD3 is designed strictly as a **reversible, user-mode Windows desktop companion**:
- Requires **zero Administrator / UAC elevation** to build, install, run, or uninstall.
- Performs **zero Explorer DLL injection**, **zero system binary patching**, and **zero HKLM registry writes**.
- All settings are stored locally in `%LOCALAPPDATA%\Windows11MD3\`.
- Native taskbar hiding uses standard Win32 `ShowWindow` and `SHAppBarMessage` APIs and automatically restores your exact original taskbar state on exit, crash recovery, sign-out, or **Restore Windows Defaults**.

## Reporting a Vulnerability

If you discover a security issue or unsafe system behavior, please open a private security advisory via GitHub Security Advisories on [oliver-lebaigue-bright-bench/win11-MD3](https://github.com/oliver-lebaigue-bright-bench/win11-MD3/security/advisories/new) instead of posting exploit details publicly.
