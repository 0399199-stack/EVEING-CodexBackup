# Codex Backup Assistant

[简体中文](README.md) · [Download the latest stable release](https://github.com/eveing-stack/EVEING-CodexBackup/releases/latest)

**Already using 1.2.0?** Open About. If the repository address does not show `eveing-stack/EVEING-CodexBackup`, [download the revised Windows ZIP](https://github.com/eveing-stack/EVEING-CodexBackup/releases/download/v1.2.0/CodexBackup-1.2.0-win-x64.zip) and extract it into a new folder. The version number is unchanged, so older builds cannot detect this replacement. Run it as the same Windows user to keep your preferences. Keep the old app, backup archive and recovery key.

Codex Backup Assistant is an independent, portable Windows x64 utility by EVEING. Extract the Windows ZIP and run `Codex备份助手.exe` as your usual Windows user. Switch to English in Settings. Review your local Codex data, select any project files you need, then back up to a separate location. Save the recovery key separately and verify that exact copy before moving to another PC.

Use Chat history to browse or export conversations. Review personal preferences before sharing a handoff with a new Codex account. Exports are readable files. The utility cannot move login sessions or write to cloud memory.

## Check before moving

- Backups are encrypted locally. Explicitly select project folders to include their contents. Repeat backups reread files and store changed blocks, even when an edit preserves the file size and timestamp. Budget extra time for large archives.
- Save the recovery key on a separate device. Test the saved copy under Recovery Key and verify the full archive. Check the latest extraction before retiring the old PC.
- Extract a full version into a new folder. Keep that folder intact until import. After editing files or upgrading from a build without content checks, extract again. Automatic import requires an empty default Codex profile.
- Chat logs and indexes can differ. A readable transcript shows one sequence. The memory review can include feedback unique to either source. Oversized individual text records can appear as partial. Keep the original archive.
- Chat, skill and memory exports can contain private information. Review each one before sharing. The tool does not run imported skill scripts. Only install skills you trust.

## Updates and build

Use Settings or About → Updates → Check for updates. Optional launch checks run in the background. A new version with all required files gets one notification. Backup progress takes priority. Retry after reconnecting or after the local time shown for a GitHub rate limit. Choose Releases to open the official download page.

Version 1.2.0 checks [official stable releases](https://github.com/eveing-stack/EVEING-CodexBackup/releases) on request. See the [latest public release](https://github.com/eveing-stack/EVEING-CodexBackup/releases/latest) for downloads. Newer local builds do not downgrade. Select the blue GitHub link in About or the update panel to open the repository in your default browser. Update manifests require a signature matching the embedded release key. The portable executable does not have a Windows Authenticode signature. Scheduled backups, launch checks and automatic full verification are off by default.

[English guide](说明/English%20Guide.txt) · [MIT license](LICENSE) · [Third-party notices](第三方许可.txt). Build and test on Windows with the pinned .NET SDK and PowerShell 7.4 or later using `./tools/Test-Local.ps1` and `./tools/Build-Release.ps1`. Keep personal data and signing secrets out of the repository.

[Release procedure](RELEASING.md) · [Change log](CHANGELOG.md) · [Public verification key](release-public.pem)

© 2026 EVEING · 0399199@gmail.com
