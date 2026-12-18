# Codex Backup Assistant · Codex 备份助手

[简体中文](README.md) · **English**　｜　Windows x64 · v1.1.1 · MIT

Back up local Codex chats, archived conversations, memory files, skills and selected projects. The portable Windows app supports offline backups, English and Simplified Chinese.

**[Download for Windows / 下载免安装版](https://github.com/0399199-stack/EVEING-CodexBackup/releases/download/v1.1.1/CodexBackup-1.1.1-win-x64.zip)** · [Release notes and checksums](https://github.com/0399199-stack/EVEING-CodexBackup/releases/tag/v1.1.1) · [User guide](说明/English%20Guide.txt)

## Your first backup

1. Extract the whole ZIP. Run `Codex备份助手.exe` with the Windows account you use for Codex. No separate .NET installation is needed. Close the guide, select **简体中文** at the top right and switch to **English**. You can also use **设置 → English**.
2. Review the source and choose a local backup folder. **Projects are listed by path until you select their files.** Select the project folders you need and review the skipped items.
3. Select **Create my backup**. Open **Recovery Key** and save a copy of the key separately from your archive. Reuse the same archive for incremental backups.
4. Before changing computers, run **Verify archive** under **Restore & Migrate** and try extracting a sample. Transfer the entire folder containing `Vault`. Keep your key separate and retain the originals until you have checked the new PC.

## Common tasks

| Goal | Where to go |
| --- | --- |
| Check your backups | Review archive health and verification reports on the overview. |
| Read old or archived conversations | Extract chats in Restore & Migrate and open `聊天索引.txt`, the chat index. |
| Switch Codex accounts | Review your handoff in AI Memory. Copy the text into a new conversation on the other account. |
| Share skills | Select one or more skills, review the file list, then export a ZIP. |
| Restore onto a PC already running Codex | Extract to a new folder for comparison. Automatic import requires that the default Codex data and personal skills directories do not yet exist. |

## Data and privacy

Backups are encrypted locally. Exported documents, extracted data and shared skill ZIPs are readable files. Review them before sharing. Never post backups, recovery keys, credentials or private conversations in an issue.

The app reads local files available to the current Windows user. One Windows profile can contain records from multiple sign-ins. A handoff gives context to a new conversation. It cannot merge accounts, sign-ins or cloud memories. Fetching a skill from GitHub uses the network.

## Download and verification

Version 1.1.1 has no built-in updater. Download later versions manually from [Releases](https://github.com/0399199-stack/EVEING-CodexBackup/releases). Use the Windows ZIP to run the app. GitHub’s source archives are for developers.

Download `SHA256SUMS.txt` from the same release. Run the following command in PowerShell and compare the ZIP digest.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\CodexBackup-1.1.1-win-x64.zip
```

The [release public key](release-public.pem) verifies the RSA-PSS / SHA-256 signature in `release-manifest.sig` over the exact bytes of `release-manifest.json`. The manifest contains the hashes of both the ZIP and the executable. The Windows executable has no Authenticode signature. Check the following SHA-256 fingerprint of the DER SubjectPublicKeyInfo independently before trusting the key.

```text
3F48EFD75B70C3D8BCA6A536954229E7992DF6E887451AC5925AB9EC5AF920DA
```

## Build and license

Run these commands from the repository root using PowerShell on Windows x64 with the .NET 10 SDK. The first build restores dependencies from NuGet.

```powershell
dotnet publish src/CodexVault.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:VerifyUI=false -p:IncludeSourceRevisionInInformationalVersion=false -o dist/publish
dotnet run --project qa -c Release
```

The executable is `dist/publish/CodexVault.exe`. The QA project creates synthetic data in its working directory. See the [Chinese build notes](构建说明.txt) for additional tests.

© 2026 EVEING · 0399199@gmail.com

Application source is available under the [MIT License](LICENSE). Dependencies retain their own [third-party licenses](第三方许可.txt). EVEING develops this project independently and is unaffiliated with OpenAI.
