# 版本记录

## 1.2.0

### 2026-12-20 仓库迁移修订 · Repository update

- 版本号仍为 1.2.0。原版用户请[手动重新下载](https://github.com/eveing-stack/EVEING-CodexBackup/releases/download/v1.2.0/CodexBackup-1.2.0-win-x64.zip)，完整解压到新目录。可在「关于与版权」核对新地址 `eveing-stack/EVEING-CodexBackup`。
- 更新器按仓库 ID 核对来源，使用新地址获取签名清单和安装包。更新窗口可打开仓库和最新发布页。
- 修复启动检查时打开窗口可能一直显示“正在检查”的问题。保留原有开关，合并并发检查，同一新版只提醒一次。备份提示优先。网络异常可重试，GitHub 限流时显示本地重试时间。
- The repository moved to `eveing-stack/EVEING-CodexBackup`. Existing users must download this revision manually because the version number is unchanged. Launch checks now refresh an open panel, respect rate limits, avoid duplicate notifications and leave backup progress visible.

### 1.2.0 功能

- 新增本机与历史聊天浏览、全文搜索、账号归属提示、日期与项目筛选，以及单条和批量导出。
- 备份钥匙支持独立验证实际文件。首页区分本机自动解锁、曾另存文件、已验证副本与完整校验。
- 个人 AI 记忆库增加本地加密草稿、候选核对、来源、冲突提醒、搜索对比及交接前隐私复核。
- 技能管理增加合集勾选安装、依赖与差异提示、收藏、用途备注、启停和留存旧版回滚。
- 增加每日、每周、开机后和指定备份盘接入计划。默认关闭。可设置久未备份提醒。
- 备份历史支持保护和比较。空间管理支持估算、预览、确认清理与保留版本的回读检查。
- 新增换机向导、迁移清单、提取复查、脱敏诊断预览、深色与跟随系统主题。
- 在「关于与版权」和检查更新窗口点击蓝色仓库地址，可用默认浏览器打开 [GitHub 主页](https://github.com/eveing-stack/EVEING-CodexBackup)。
- 从设置或关于页检查 [官方稳定版](https://github.com/eveing-stack/EVEING-CodexBackup/releases)。内置 RSA 4096 发行公钥。下载时验证签名清单、ZIP 和程序摘要。高于已发布版本时单独提示，不降级。
- 保留 MIT 许可和第三方声明。自动备份、启动检查和自动完整校验默认关闭。
- 修正工程容量估算、所选历史版本与交接或提取目录不一致、草稿可能丢失和连续操作之间提前恢复按钮的问题。
- 修复修改文件但保留大小、时间后可能漏备的情况。现在每次重读原始文件，用数据块去重控制增量空间。
- 完整提取后记录文件清单与内容摘要，导入前复查。已改动或缺少校验记录的目录需从原库重新完整提取。
- 大图与工具输出改为分块读取。聊天索引异常可回退到原始日志。区分来源差异和解析失败，记忆核对兼顾两边的反馈。
- 修复无标题聊天可能把角色分隔符显示为标题的问题，改用首条可读消息。
- 修复混合大小写记忆扩展名、独立覆盖规则和含连续句点的合法路径识别问题。
- 保持原加密库格式。旧快照缺少的账号归属、工程文件数等数据不作推断。

## [1.1.1](https://github.com/eveing-stack/EVEING-CodexBackup/releases/tag/v1.1.1)

- 独立备份钥匙入口、技能导出、整库回读校验、历史报告和覆盖范围判断。

## 1.1.0

- 多用户本机来源发现、可选目录、工程批选、记忆预览、中英文与引导。

## 1.0

- 本地增量加密备份、个人 AI 记忆库与独立恢复。

© 2026 EVEING · 0399199@gmail.com
