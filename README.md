# Codex 定时继续 · Codex Resume Timer

一个便携的 Windows 小工具，在指定时间向已保存的 Codex 桌面对话提交一次定时消息。可以同时为多个对话设置独立的倒计时。

A portable Windows timer that sends a one-time custom message to a selected Codex desktop chat.

## 下载与使用

在 [GitHub Releases](https://github.com/GodloveALei/codex-resume-timer/releases/latest) 下载并双击 `CodexResumeTimer.exe`。图标已经内嵌，运行只需这一个文件。电脑需要安装并打开 Codex 桌面端。

1. 在目标 Codex 对话中按 `Ctrl+Alt+L` 复制链接。
2. 粘贴到工具。本机对话会自动显示 Codex 标题，可填备注覆盖列表中的显示名称。
3. 为该对话填写发送文本和延迟，点击「添加定时」。文本留空时，中文界面发送「继续」，英文界面发送「Continue」。小时或分钟留空按 0 计算。
4. 重复添加其他对话。点某一行的「删除」会取消该项等待中的发送。

顶部可切换「中文 / EN」。每次打开工具默认显示中文。

建议保持工具及 Codex 桌面端运行，可最小化窗口或锁屏。使用旧版接口时需保持目标对话打开。默认在有定时时阻止系统自动睡眠。手动睡眠期间到点的定时会在唤醒后处理。关闭工具、注销或重启会清除未发送的定时。

## 发送状态

- **已送达**：本机连接确认了原对话收到这次消息。
- **已提交**：旧版桌面接口确认接收请求，运行结果可在原对话查看。
- **已排队**：官方 Codex 队列已接收消息。工具会同时请求唤醒任务，实际开始执行请查看原对话。
- **待核对**：请先在原对话检查是否收到消息，再决定是否重新定时。
- **未提交**：发出前无法连接该对话，或提交请求没有找到目标对话。

倒计时、绑定与提交请求通过本机运行，Codex 执行任务仍需要联网和可用额度。支持新版 Codex 自带的官方队列命令。本机会根据已保存的对话 ID 验证链接，定时结束后提交一次消息，并请求唤醒桌面端。旧版 Codex 保留原本的本机接口。远程主机对话仍取决于旧版桌面接口可用性。

## 从源码构建

在项目目录打开 Windows PowerShell，然后运行：

```powershell
.\build.ps1
```

脚本使用 Windows .NET Framework 的 C# 编译器。图标在构建过程中生成并嵌入 `CodexResumeTimer.exe`，临时文件会自动清理。

## 许可证

源码采用 [MIT](LICENSE) 许可证。此项目为独立工具。Codex 名称和云朵标志用于指明兼容的产品，相关商标权利归各自权利人。
