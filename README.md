# Lyra M

**v0.0.0-alpha.2** · Windows 桌面唱片机与应用夹

启动后，桌面右侧直接显示一台唱片机和一块应用区。两个组件可以分开移动，关闭程序后会记住位置和大小。

## 运行

使用 Windows 10 2004 或更高版本的 x64 系统，并安装 [.NET 10 桌面运行时（x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。

在 [GitHub 预发行版](https://github.com/YiZhiCRH380AL/lyra-desktop/releases/tag/v0.0.0-alpha.2) 下载 `Lyra-M-v0.0.0-alpha.2-win-x64.zip`，完整解压，然后双击 `Lyra.exe`。请将 DLL 和 JSON 文件留在同一目录。

## 使用

| 操作 | 效果 |
| --- | --- |
| 拖动唱片机或应用区的空白处 | 移动对应的组件 |
| 右键单击系统托盘中的 Lyra 图标 | 分别调整大小（70% 至 150%）或退出 |
| 将程序或快捷方式拖到应用区空白处 | 新建一个文件夹，一次拖入多个应用会归为一组 |
| 将应用拖到文件夹图标或展开区域 | 添加到现有文件夹 |
| 单击文件夹 | 在可用空间较宽的一侧展开。左右都放不下时改在上方或下方显示 |
| 单击展开后的标题 | 编辑名称，按 Enter 保存，按 Esc 放弃 |
| 单击应用图标 | 启动应用并收起文件夹 |
| 右键单击应用或文件夹 | 从 Lyra 中移除，保留磁盘上的原文件 |
| 在应用区或文件夹内滚动 | 浏览更多应用或文件夹 |

鼠标经过玻璃时，高光会跟随指针。按下图标会出现压缩反馈，拖动组件时玻璃会倾斜、放大并在松手时回弹。文件夹图标使用同一套折射材质，打开时应用依次弹入，收起时面板沿原方向缩回。

初始的「常用应用」含 Microsoft Edge 和文件资源管理器。支持拖入 `.exe`、`.lnk`、`.url`、`.appref-ms`、`.msc` 文件。只保存引用，移动或删除原文件后需要重新添加。

## 唱片机

优先读取 Windows 系统媒体会话（GSMTC）提供的封面、曲名和作者。播放时唱片旋转，暂停时停止。多个媒体源同时存在时优先选择正在播放的会话，再参考系统当前会话。浏览器标签页和视频也可能被系统列为媒体源。

没有可用的播放元数据时，Lyra 每隔约 4.5 秒检查一次默认音频设备上的活动会话，尝试解析网易云音乐、QQ 音乐、酷狗、酷我、Spotify 等已知客户端的窗口标题。此方式受客户端版本、标题格式和输出设备限制，可能缺少信息或无法识别。没有封面时显示内置的山景图。Lyra 不录音，也不向外部服务查询曲目。

## 玻璃与本地数据

玻璃从缓存的系统壁纸中取样。HLSL 着色器让玻璃中心柔和，保留边缘细节，沿弧面折射背景并产生轻微色散。高光会随指针方向变化，点击会产生向外扩散的波纹。光学模型改写自 MIT 许可的 [retro7/liquid-glass-windows](https://github.com/retro7/liquid-glass-windows)，许可文本在 `THIRD-PARTY-NOTICES.txt`。

完整效果需要 WPF 渲染层级 2 和 Pixel Shader 3.0，其他环境使用简化玻璃。关闭 Windows 动画效果会停用过渡动画与唱片旋转。Lyra 不采集其他窗口的内容，也无法映射动态壁纸的逐帧变化。位置、缩放和文件夹保存在 `%LOCALAPPDATA%\Lyra\widgets.json`，不保存播放历史。

## 构建

使用 .NET 10 SDK，在 Windows 上执行以下命令。

```powershell
dotnet publish .\Lyra.csproj -c Release
```

输出位于 `dist\`。内置插画、唱片和图标随源码提供，可以通过 `Assets\Draw.ps1` 重新生成。

仓库包含编译好的 `Assets\Liquid.ps`。修改 `Assets\Liquid.hlsl` 后，请先用安装了 Windows SDK 的 PowerShell 执行 `.\Assets\Build-Glass.ps1`，再重新发布项目。
