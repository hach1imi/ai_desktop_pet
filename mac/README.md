# HakimiPet · macOS 原生版（Apple Silicon & Intel）

原生 Swift + AppKit 实现，零第三方依赖，在 Apple Silicon（M1/M2/M3/M4）和 Intel Mac 上均原生编译运行，直接复用项目根目录 `sprites/` 的立绘素材。与 Windows 端一致，区分**在线版（`HakimiPet.app`）**与**离线纯玩版（`HakimiPetOffline.app`）**。

## 两个版本怎么选

| 版本 | 编译命令 | 生成应用 | 设置目录 | 特性区别 |
| --- | --- | --- | --- | --- |
| **在线版（默认）** | `./mac/build_mac.sh` | `mac/HakimiPet.app` | `~/Library/Application Support/HakimiPet/` | 包含**本地 Codex 状态 & 额度联动**（Astra 自动切换干活/撒花/低额度/耗尽姿态 + 脚下星晶胶囊），未装 Codex 时自动静默退回纯玩 |
| **离线纯玩版** | `./mac/build_mac.sh --offline` | `mac/HakimiPetOffline.app` | `~/Library/Application Support/HakimiPetOffline/` | 编译期剔除 Codex 监控与外部 CLI 查询，完全不读写 `~/.codex`，纯粹桌面萌宠互动 |

## 已支持功能

- **桌宠悬浮与透明区点击穿透**：始终置顶（可开关）、跨桌面空间可见，仅角色本体、状态胶囊与气泡响应点击，空白区域完全穿透不遮挡背后窗口；支持 MacBook `Control + 左键` 与右键呼出菜单，顶部菜单栏常驻 `🐾` 图标。
- **🌙 本地 Codex 状态与额度联动（仅在线版 `HakimiPet.app`）**：
  - 自动读取 `CODEX_HOME/sessions/rollout-*.jsonl`（默认 `~/.codex/sessions/`）实时感知任务状态（运行中 / 完成庆祝 / 待机）；
  - 通过本机已安装的 `codex app-server`（`account/rateLimits/read`）补充 5 小时与每周额度剩余比例及重置倒计时（兼容 Homebrew `/opt/homebrew/bin/codex`、`/usr/local/bin/codex`、`nvm` 与 `Codex.app`）；
  - Astra 自动联动姿势：**干活施法（含星光环）**、**任务完成撒花**、**低额度（≤10%）抱星待机**、**额度耗尽阿巴阿巴**，脚下显示紧凑星晶状态胶囊（点击可立即刷新并播报详情），右键菜单也可随时开关同步。
- **🧩 自由拆分 · 独立拖动**：右键或菜单栏随时切换「合体同框」与「自由拆分」，拆开后可把哈基米、Astra、千问分别拖到主屏或外接显示器的任意位置并独立记忆坐标；吃醋瞟方向会根据真实屏幕相对横坐标实时转向。
- **完整互动与单/双人演出**：摸头、连摸吃醋哈气、晃晕、蹦迪打拍子、圣诞帽与飘雪、专注番茄钟、18 秒三人连播、双人互动与自动挂机午休、升级版反重力赛博滑板 360° 空翻与 3D 毛线球杂耍。
- **单实例保护 & 外接屏热插拔自救**：重复打开不重叠，拔掉外接显示器时自动把离屏角色拉回当前可见屏幕。

> **说明**：目前 macOS 版专注在桌宠悬浮、自由拆分、互动演出与 **Codex 状态/额度联动**；跟随前台窗口输入框装饰（Windows 端基于 UI Automation）暂仅支持 Windows，后续视需求评估 macOS 辅助功能适配。

## 编译与运行

1. 确保 Mac 已安装 Xcode Command Line Tools（未安装可在终端执行 `xcode-select --install`）。
2. 在仓库根目录运行：

```bash
# 在线版（默认，生成 mac/HakimiPet.app，支持本地 Codex 状态联动）
./mac/build_mac.sh

# 离线纯玩版（生成 mac/HakimiPetOffline.app，不读取 Codex）
./mac/build_mac.sh --offline
```

> 若从压缩包下载导致脚本缺少执行权限，先执行一次 `chmod +x mac/build_mac.sh` 即可。

只想编译不立即启动可加 `--build-only`（例如 `./mac/build_mac.sh --build-only` 或 `./mac/build_mac.sh --offline --build-only`）。构建时会自动清理跨平台拷贝的 `xattr` 并完成 Apple Silicon 本地签名，生成的 `.app` 可直接拖入「应用程序」文件夹。
