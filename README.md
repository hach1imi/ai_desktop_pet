# ai_desktop_pet

一个跨平台的桌面 AI 宠物，住着三位 AI 搭档。哈基米倒挂着干活，Astra 抱着星星打盹，千问大小姐在本地开炉时端着奶茶登场。支持 **Windows 完整版 / 离线纯玩版** 与 **macOS 原生版（Apple Silicon & Intel，含 Codex 状态联动）**。

<table>
<tr>
<td align="center"><img src="sprites/hakimi_happy.png" alt="哈基米" width="156"><br><b>哈基米</b><br>Gemini · Antigravity</td>
<td align="center"><img src="sprites/astra_happy.png" alt="Astra" width="156"><br><b>Astra</b><br>GPT · Codex</td>
<td align="center"><img src="sprites/qwen_happy.png" alt="千问大小姐" width="156"><br><b>千问大小姐</b><br>Qwen · llama-server</td>
</tr>
</table>

## 跑起来

### Windows 版（完整版 / 离线纯玩版）

在带有 .NET Framework 4.x 和 WPF 的 64 位 Windows 上，保留整个仓库目录，在 PowerShell 里运行以下命令：

```powershell
.\build.bat
```

- **离线纯玩版**（不依赖 AGY / Codex / 本地 Qwen）：运行 `.\build_offline.bat` 或 `.\build.ps1 -Offline`，生成独立的 `HakimiPetOffline.exe`。
- 也可以直接双击 `build.bat`。请将它与 `build.ps1` 放在一起。默认会关闭当前 Windows 会话中本目录的桌宠，用 .NET Framework 的 C# 5 编译器构建，成功后自动启动。首次运行也会直接启动。程序从自身目录读取 `sprites/`，构建脚本不会改写个人设置。
- 编译失败会保留旧程序。新版在启动检查的前 1.5 秒内退出时，有旧程序就恢复它。若旧版先前正在运行，失败后会自动重启旧版。若只想编译，请在桌宠已退出时运行 `.\build.bat -BuildOnly`。

### macOS 原生版（支持 Apple Silicon & Intel）

原生 Swift + AppKit 实现，零第三方依赖，与 Windows 一样区分**在线版**与**离线纯玩版**：

- **在线版（默认，`HakimiPet.app`）**：支持桌宠悬浮、点击穿透、自由拆分独立拖动、完整互动演出，以及**本地 Codex 状态与额度联动**（自动读取 `~/.codex/sessions/` 与 `codex app-server`，未装 Codex 时自动静默退回纯玩）。
- **离线纯玩版（`HakimiPetOffline.app`）**：完全不读取 `~/.codex` 或调用外部 CLI，纯粹桌面互动。
- 跟随前台输入框装饰（Windows UI Automation）目前仅限 Windows 端。

确保已安装 Xcode Command Line Tools（`xcode-select --install`），在仓库根目录运行：

```bash
# 在线版（生成 mac/HakimiPet.app）
./mac/build_mac.sh

# 离线纯玩版（生成 mac/HakimiPetOffline.app）
./mac/build_mac.sh --offline
```

详细说明见 [mac/README.md](mac/README.md)。

### 基础互动

- **摸头或切换详情**　点角色摸头，旁边空闲的同伴会根据真实屏幕相对位置转头吃醋瞟过来，忙碌或休息中的同伴会朝她歪一下。点面板顶部的卡片只切换详情。按住角色或面板空白处可以拖动。
- **🧩 自由拆分模式**　右键勾选「自由拆分 · 独立拖动各角色」，可把哈基米、Astra、千问拆成独立透明浮窗拖到任意屏幕角落，并自动记住各自坐标（Windows / macOS 均支持）。
- **切换布局**　点面板右上角人数按钮或右键菜单。默认双人同屏，本地服务上线时千问会自动出现。右键菜单也能让她常驻或隐藏。
- **试看所有动作**　右键角色，选择「状态 / 试玩模式 → 三人动作连播」。18 秒后自动回到实况。任一云端额度为零时触发阿巴阿巴，低额度待机动作只看 5 小时剩余值。

## 星龙之夜 · Codex

输入框装饰默认开启。右键任意桌宠打开「🌙 星龙之夜 · Codex」，可以关闭、让 Astra 靠左，或在按季节、圣诞雪夜和晴朗星夜之间切换。选择会保存在本机。每年 12 月 18 日到次年 1 月 3 日自动飘雪、积雪并点亮龙角。鼠标靠近时装饰淡出，点击和滚轮穿透。

- **化龙跃入输入框**　默认开启。Codex 切到前台并定位到输入框后，Astra 从桌宠原位起跳，化作紫瞳银白龙跨屏飞行，双翼与尾星随振翅闪光，落到输入框边缘前变回白龙娘。原位留下可互动的星晶。单人模式未展示 Astra 时从输入框另一侧起跳。输入框换行或变高不会重新起跳。右键「星龙之夜 · Codex」取消勾选「化龙跃入输入框 · 原位留星晶」可恢复常驻双形象。
- **流星归巢**　切走或最小化 Codex 时，Astra 化作流星，拖着薄荷青和淡紫色星尾飞回星晶，点亮星环后恢复桌宠当前的姿势。返程中重新切回 Codex，她会从空中转向输入框。移动桌宠时，落点跟着星晶走。单人模式未展示 Astra 时，切走后直接收起。
- **枕星入梦**　待机时抱星打盹、摇尾巴。工作时悬浮施法，5 小时或每周任一额度耗尽就阿巴阿巴。与主桌宠共用状态和试玩模式，不增加额度请求。
- **切换配色**　深色配色独立可选。先在 Codex 的「设置 → 外观」复制原主题留存，再从桌宠的「星龙之夜」菜单复制导入码，回到深色主题中导入。也可以直接复制 [AstraNight.theme.txt](AstraNight.theme.txt) 全文。
- **窗口跟随**　仅跟随前台 Codex 桌面客户端。桌宠在后台线程用 Windows UI Automation 查找 ProseMirror 和 ComposerLayoutBody 的位置，不请求聊天文本或输入值。装饰在本进程内绘制，不改客户端文件。切换应用、最小化或找不到输入框时隐藏。首次加载辅助功能树可能稍有延迟，客户端更改控件结构后可能需要更新定位逻辑。
- **美术**　沿用 [原有立绘和授权说明](三人桌宠美术说明.md)，休息时使用抱枕立绘上半身和独立矢量尾巴；化龙飞跃支持「星辉白龙 · Astra」「厚涂星龙」「漫画雷龙」三种画风切换。

## 星光氖基米 · Antigravity

右键任意桌宠打开「✨ 星光氖基米 · Antigravity」，可跟随前台 Antigravity 桌面端输入框自动贴合悬浮并自适应深浅主题：

- **踩星板跃入输入框**　切到前台 Antigravity 并定位输入框后，哈基米脚踩霓虹反重力星板跨屏飞跃至输入框上方，桌宠原位留下可互动的蓝紫猫耳双星印；切走后沿弧线飞回原位。
- **自由巡逻与蹲守**　支持「自由巡逻追星星」「靠右蹲守」「靠左蹲守」及季节雪夜切换，点击与滚轮完全穿透。

## 互动小动作与双人演出

- **💞 哈基米 × Astra 双人互动**　支持偷戳龙角、反重力偷浮星晶、跨格抛接星光小鱼干、双人反重力吊床午休（含挂机 5 分钟自动午休）与跨格击掌碰星花。
- **✨ 单人小动作**　哈基米（反重力滑板 360° 尖翻、反重力三色毛线球杂耍与呆毛回弹）、Astra（掌心迷你星云、龙角小静电打喷嚏）、千问大小姐（摇摇手打烤珍珠奶茶、金粉折扇优雅一扇）。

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
