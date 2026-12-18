# Codex 备份助手 · Codex Backup Assistant

**简体中文** · [English](README.en.md)　｜　Windows x64 · v1.1.1 · MIT

在 Windows 上备份 Codex 本机聊天、归档、记忆、技能和选中的项目。可离线备份，支持简体中文和 English。

**[下载免安装版 / Download for Windows](https://github.com/0399199-stack/EVEING-CodexBackup/releases/download/v1.1.1/CodexBackup-1.1.1-win-x64.zip)** · [发行说明与校验文件](https://github.com/0399199-stack/EVEING-CodexBackup/releases/tag/v1.1.1) · [快速入门](说明/先读我.txt)

## 第一次使用

1. 完整解压下载的 ZIP，双击 `Codex备份助手.exe`。请使用平时运行 Codex 的 Windows 用户。无需安装 .NET SDK。
2. 在首页核对当前用户的 Codex 资料，选择备份位置。**项目默认只保存路径**。需要源文件和素材时，先到「项目工程」勾选目录，检查跳过的项目。
3. 点「创建我的备份」。完成后进入「备份钥匙」另存恢复钥匙，放在备份库以外的安全位置。下次使用同一个库即可增量保存。
4. 换机前打开「恢复与迁移」做完整校验，再试着提取一份资料。把含 `Vault` 的整个备份文件夹带到新电脑，恢复钥匙分开保管。确认资料可用后再处理旧电脑。

## 适用场景

| 你想做什么 | 从这里开始 |
| --- | --- |
| 确认历史版本能否读取 | 「备份概览」查看备份健康和完整校验报告 |
| 查找旧对话或归档 | 「恢复与迁移」提取聊天资料，打开「聊天索引.txt」 |
| 换 Codex 账号 | 在「个人 AI 记忆库」核对并复制交接说明，发到新账号的新对话 |
| 分享自己的技能 | 在「技能管理」中选一个或多个技能，检查文件清单后再导出 |
| 新电脑已有 Codex 资料 | 提取到独立文件夹逐项核对。只有尚未创建默认 Codex 资料和个人技能目录时，才可自动导入 |

## 数据与隐私

备份在本地加密保存。导出的聊天、记忆文档、技能包和恢复文件是明文。分享前请复查敏感内容。不要将备份、钥匙、登录资料或真实聊天附在 Issue 中。

本工具读取当前 Windows 用户可访问的本地资料。同一用户可能存有多个账号的历史。账号交接仅给新对话提供背景，无法合并账号、登录状态或云端记忆。主动获取 GitHub 技能时会联网。

## 下载与验证

1.1.1 是 Windows x64 便携版，未做 Windows Authenticode 代码签名。此版没有内置更新入口，升级时请手动下载 [Releases](https://github.com/0399199-stack/EVEING-CodexBackup/releases) 中的程序包。GitHub 自动生成的 Source code 压缩包供开发者使用。

下载同一版本的 `SHA256SUMS.txt`，在下载目录运行 PowerShell 命令并核对 ZIP 的摘要。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\CodexBackup-1.1.1-win-x64.zip
```

发行清单 `release-manifest.json` 记录软件包和 EXE 的 SHA-256。可用独立核对过的 [发行公钥](release-public.pem) 验证 `release-manifest.sig`。签名算法为 RSA-PSS / SHA-256。公钥指纹按 SubjectPublicKeyInfo 的 DER 字节计算。

```text
3F48EFD75B70C3D8BCA6A536954229E7992DF6E887451AC5925AB9EC5AF920DA
```

## 开发与许可

使用 Windows x64、.NET SDK 10 和 PowerShell 构建。详见 [构建与测试](构建说明.txt) 和 [使用说明](说明/使用说明.txt)。

© 2026 EVEING · 0399199@gmail.com

应用源码按 [MIT](LICENSE) 许可发布。第三方组件及其许可见 [第三方声明](第三方许可.txt)。本项目由 EVEING 独立开发，与 OpenAI 无隶属关系。
