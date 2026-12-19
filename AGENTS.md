# 桌宠维护

- 开始前运行 `git status --short`，保留用户正在做的改动。用 Git 记录可回退的版本，不再创建 `backup-before-*` 文件夹。
- 构建入口为 `build.bat`。桌宠运行时，在独立的普通目录验证，避免覆盖使用中的 exe。预览用模拟数据，勿将真实额度、聊天记录或用户桌面截图放进仓库。
- 通用默认值与 `config.example.json` 保持一致。机器专用值只放在 `config.local.json`。不要提交个人配置、`settings.json`、缓存、日志或编译产物。
- 提交前核对 `git diff --cached`，只提交本次改动，保留美术来源和许可说明。
