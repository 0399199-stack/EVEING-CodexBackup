# Windows 发行与升级

© 2026 EVEING · 0399199@gmail.com

[官方仓库](https://github.com/eveing-stack/EVEING-CodexBackup) 沿用 [MIT](LICENSE) 许可。[稳定版下载](https://github.com/eveing-stack/EVEING-CodexBackup/releases/latest)以 GitHub 正式发行记录为准。构建和清单签发脚本只处理本地文件。

## 1. 确认公开范围

- 公开前确认本次批准的版本、文件、变更说明与标签。保持 [许可与署名](LICENSE-CHOICE.md)，避免覆盖既有稳定版。
- 只解压并复核 `CodexBackup-<版本>-source.zip` 到独立干净的目录。禁止使用整个开发工作区或带历史提交的私有仓库直接发布。
- 核查源文件与 Git 暂存清单。排除日志、历史标签中的私有文件、截图、机器路径、真实 Skills、聊天、记忆、项目、个人设置、备份库、恢复钥匙、签名私钥和签名证书。不要把私钥交给构建或测试日志。
- 重新核对 [第三方许可](第三方许可.txt)。随附 restic 0.20.0 的原版 Windows AMD64 存档和 [BSD 许可](https://github.com/restic/restic/blob/v0.20.0/LICENSE)，[ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp/blob/master/LICENSE) 与 [Zstandard](https://github.com/facebook/zstd/blob/dev/LICENSE)，[.NET Runtime](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) 与随附声明。文件末尾附嵌入引擎的 88 个 Go 模块、版本、来源、摘要、许可及通知。
- 其中 [golang-lru v2.0.7](https://github.com/hashicorp/golang-lru/tree/v2.0.7) 使用 [MPL 2.0](https://www.mozilla.org/en-US/MPL/2.0/)。继续提供可用的相应源码链接并保留原许可。升级引擎应重新检查所有组件。自动汇总无法代替作者的最终再分发审查。

## 2. 固定版本与信任根

- 仓库 ID 为 `1502391552`。默认使用 `https://api.github.com/repositories/1502391552/releases/latest`。若返回 404，先从名称接口确认 ID 和完整仓库名再使用名称查询。页面和附件地址必须与内置的仓库地址一致。出现意外跳转或来源变更时停止升级。
- 本次 1.2.0 以同版本重新发布。下载包、源码、清单、签名和摘要均须重新核对。旧程序无法通过版本比较获得本次替换，双语公告必须说明手动下载步骤。后续常规升级应使用更高版本号。

- `src/ReleaseSource.cs` 固定 `eveing-stack/EVEING-CodexBackup` 和 [RSA 4096 发行公钥](release-public.pem)。SubjectPublicKeyInfo 的 DER 编码 SHA-256 为 `3F48EFD75B70C3D8BCA6A536954229E7992DF6E887451AC5925AB9EC5AF920DA`。构建脚本独立检查绑定，私钥仅在受保护的签名环境中使用，永不导出到工程、发布目录、仓库或日志。
- 不随更新请求获取或替换应用信任的公钥。首次从不含更新功能的旧版升级时，手动核验并安装可信便携包。更换公钥需使用原渠道预先签发过渡版本。密钥泄露时停止渠道并通知用户通过可靠途径重新安装。
- 更新主项目版本、关于页、测试版本样例和中英文说明，更新 CHANGELOG，确认代码签名和仓库状态的描述准确。版本格式为 `X.Y.Z`。在独立目录按 [构建说明](构建说明.txt) 运行回归测试及打包。程序采用 [.NET 自包含单文件发布](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)。

## 3. Windows 可执行文件签名

如已有授权的代码签名证书，在安装了 Windows SDK 的环境使用合适的时间戳服务。将证书指纹和 HTTPS 时间戳地址传给构建脚本，不传私钥或密码。脚本按 [Microsoft SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) 使用 SHA-256 文件摘要与时间戳摘要，执行 `verify /pa /v` 后再打包。未提供证书时构建无 Authenticode 签名的便携版。不要把清单签名当成 Windows 代码签名。

```powershell
./tools/Test-Local.ps1
./tools/Build-Release.ps1 -OutDir dist/candidate -Certificate $thumbprint -TimestampService $tsa
Get-AuthenticodeSignature 'dist/candidate/Codex备份助手-1.2.0/Codex备份助手.exe'
```

## 4. 对最终 ZIP 签发清单

仅在已批准的干净构建上操作。检查 ZIP 内的程序、三份说明和第三方许可。使用原始文件的 SHA-256 比对独立渠道提供的摘要。签名前复核构建配置、最终 ZIP 和源代码的一致性，签名后不可重新压缩。

```powershell
# $releaseKey 是由签名服务提供的 System.Security.Cryptography.RSA 句柄。
./tools/Sign-Manifest.ps1 -Directory dist/candidate -SigningKey $releaseKey
```

脚本校验公钥、文件清单、程序版本和文件哈希，生成 UTF-8 无 BOM 的 `release-manifest.json` 与二进制 `release-manifest.sig`。签名算法为 RSA-PSS/SHA-256，覆盖清单原始字节。严格区分大小写的字段为 `Repository`、`Version`、`Asset`、`Bytes`、`Sha256`、`ExecutableSha256`。摘要用大写十六进制。更新程序会拒绝来源错误、缺件、多余文件、目录穿越、符号链接、错误版本、损坏及签名异常等情况。

## 5. GitHub Releases

后续版本经作者批准后使用现有公开仓库。提交已复核的源码和许可，以对应标签 `vX.Y.Z` 创建发布草稿。附变更说明、已知限制、回退方法、源码和 SHA256SUMS。稳定版更新入口要求下列三个附件同属于一个发行版本。

- `CodexBackup-X.Y.Z-win-x64.zip`，上限 256 MiB，文件位于 ZIP 根层，勿增加目录。
- `release-manifest.json`
- `release-manifest.sig`

在许可的测试仓库验证一次完整获取、鉴别、拒绝异常包、安装、回退，再决定是否公开稳定版。客户端使用 [GitHub 最新发行接口](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) 及对应 [发行附件](https://docs.github.com/en/rest/releases/assets#get-a-release-asset)。仅获取公开稳定版，检查时不附带本机 Codex 数据。GitHub 会接收普通网络请求。可选启动检查默认关闭。本机高于稳定版时显示“当前版本高于已发布的稳定版”，只读版本和日志，不提供降级。

## 6. 回退与复核

更新在新目录中安装，旧程序保持原状。当新版发回启动成功信号后旧版才退出。未收到确认时继续使用旧版，先检查新版是否迟到启动，避免同时运行。新版可从更新窗口核对并打开留存的旧程序。用户也可关闭新版后直接打开旧目录的可执行文件。发布者应核对原库、钥匙、用户设置、草稿、旧版本和登录启动路径，换程序位置时如需登录启动请在新版本重新保存计划。旧版可能不认识新增设置，回退前保留独立副本。

出现严重问题时停止分发并发布更高版本号的修复版，说明受影响范围和恢复步骤。勿静默降级或覆盖用户数据。
