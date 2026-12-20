# ai_desktop_pet

一个 Windows 桌宠窗口，住着三位 AI 搭档。哈基米倒挂着干活，Astra 抱着星星打盹，千问大小姐在本地开炉时端着奶茶登场。

<table>
<tr>
<td align="center"><img src="sprites/hakimi_happy.png" alt="哈基米" width="156"><br><b>哈基米</b><br>Gemini · Antigravity</td>
<td align="center"><img src="sprites/astra_happy.png" alt="Astra" width="156"><br><b>Astra</b><br>GPT · Codex</td>
<td align="center"><img src="sprites/qwen_happy.png" alt="千问大小姐" width="156"><br><b>千问大小姐</b><br>Qwen · llama-server</td>
</tr>
</table>

## 跑起来

在带有 .NET Framework 4.x 和 WPF 的 64 位 Windows 上，保留整个仓库目录，在 PowerShell 里运行以下命令。

```powershell
.\build.bat
.\HakimiPet.exe
```

程序从自身目录读取 `sprites/`。再次编译到同一目录前，请先在托盘里退出桌宠。

- **摸头或切换详情**　点角色摸头，旁边空闲的同伴会转头看她，忙碌或休息中的同伴会朝她歪一下。点面板顶部的卡片只切换详情。按住角色或面板空白处可以拖动。
- **切换布局**　点面板右上角人数按钮。默认双人同屏，本地服务上线时千问会自动出现。右键菜单也能让她常驻或隐藏。
- **试看所有动作**　右键角色，选择「状态 / 试玩模式 → 三人动作连播」。18 秒后自动回到实况。任一云端额度为零时触发阿巴阿巴，低额度待机动作只看 5 小时剩余值。

## 本机配置

不创建配置文件也能使用。要调整参数，在程序旁新建 UTF-8 文件 `config.local.json`，只写想覆盖的字段，重启桌宠后生效。完整默认值见 [config.example.json](config.example.json)。

```json
{
  "LowIdlePercent": 10,
  "QwenPort": 8080,
  "QwenModel": "Qwen",
  "QwenDevice": "本机"
}
```

| 字段 | 用途 |
| --- | --- |
| `CodexEnabled`、`GeminiEnabled`、`QwenEnabled` | 默认全开。设为 `false` 可单独停止对应的数据读取和查询，仍可试玩。 |
| `CodexHome`、`GeminiHome` | 会话数据的本地根目录，支持盘符绝对路径和环境变量，如 `%USERPROFILE%/.gemini`。Codex 优先使用配置，其次用 `CODEX_HOME`，最后用用户目录下的 `.codex`。 |
| `CodexPollSeconds`、`CodexRpcSeconds` | 日志检查间隔 1～60 秒，CLI 额度查询间隔 15～3600 秒，默认 1 秒和 45 秒。 |
| `GeminiUsageSeconds` | 通过 agy 查询额度的间隔，30～3600 秒，默认 60 秒。 |
| `QwenPort`、`QwenContextTokens` | 本机端口 1～65535。上下文优先用服务返回的 `n_ctx`，缺失时用配置值，默认 262144。 |
| `QwenModel`、`QwenDevice`、`QwenStartHint` | 模型名、设备名和离线提示，仅供显示，不执行命令。 |
| `LowIdlePercent`、`QuotaWarningPercent`、`QwenWarningPercent` | 5 小时低额度待机、云端余量提醒和本地上下文余量提醒，整数 1～99，默认 10、25 和 15。 |
| `TransitionMs` | 动作衔接的基础时长，0～500 毫秒，默认 240。摸头和庆祝更轻快，犯困和发呆更舒缓。设为 0 可关闭衔接，保留原本的漂浮和翻身。 |

配置错误会在右键菜单提示。JSON 无法解析时暂停三路同步。窗口位置、显示偏好、摸头计数、最近的 Gemini 额度缓存在程序自动管理的 `settings.json` 中，与本机配置分开。

## 数据来自哪里

- **Gemini** 从本机 Antigravity 会话日志提取状态，调用已安装的 `agy usage --json` 查询额度。桌宠仅为本次查询设置 `AGY_CLI_DISABLE_AUTO_UPDATE=true`，避免后台更新弹出终端并抢走焦点。手动运行 `agy` 时仍沿用你的更新设置。
- **Codex** 读取本机 `sessions` 下的用量和任务事件，通过 `codex app-server` 的 `account/rateLimits/read` 补充额度。这里展示的是 Codex 用量。ChatGPT 网页消息次数和 API 余额不在统计范围内。
- **Qwen** 只向 `127.0.0.1` 上的 llama-server 查询 `/health` 和 `/slots`。不启动模型，也不向模型发送对话。

桌宠无需另填密钥。两种云端 CLI 使用各自已有的登录环境，查询时可能联网。分享截图前请检查面板上的实际用量、设备信息和最近工具名。

## 维护与美术

用 `git log --oneline` 查看版本。需要撤销某次已经发布的改动时，在工作区干净的情况下使用 `git revert <提交号>`，然后重新编译。本机配置、运行状态、编译产物和旧备份已通过 `.gitignore` 排除。

[双人模式](双人桌宠.md) · [三人互动](三人动作说明.md) · [反重力倒挂](反重力倒挂.md) · [额度耗尽与低额度待机](阿巴阿巴.md)

角色参考与改绘说明见 [美术署名](三人桌宠美术说明.md)。请保留 CrossPet（lokicorvus）与 ZipZipPipe 的署名及修改说明。相关改编立绘按 [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) 非商业、相同方式共享。
