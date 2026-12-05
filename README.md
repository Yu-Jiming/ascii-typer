# 逐字输入

把 ASCII 文本按设定间隔逐字输入到目标 Windows 窗口的桌面小工具。

适用于需要"模拟人工打字"的场景：目标窗口禁止直接粘贴、或需要按节奏逐字输入代码/文本。

## 功能

- 逐字输入 ASCII 文本（英文、数字、空格、半角符号、换行、制表符）
- 两种输入方式：模拟按键（真实按键）/ 直接发送字符（Unicode 注入）
- 字符间隔可调（10～1000 毫秒）
- 目标平台适配：
  - 跳过行首缩进（目标回车自动缩进时用）
  - 输入完后删除光标后补全（按 Delete，自动 ×1.5 或手动设定次数）
- 全局热键：Ctrl + Alt + F8 开始，Ctrl + Alt + F9 停止
- 目标窗口切换时自动停止

## 使用

1. 双击 `逐字输入.exe`（或自行编译）
2. 在输入框粘贴要发送的文字
3. 点击「准备输入」，点一下目标窗口的输入框
4. 按 Ctrl + Alt + F8，松开后开始逐字输入
5. 提前停止按 Ctrl + Alt + F9

详细说明见 `使用说明.txt`。

## 构建

依赖 .NET Framework 4.x（Windows 自带 csc.exe，无需 Visual Studio）。

双击 `build.bat`，或在命令行运行：

```
build.bat
```

产物：

- `typer.exe` —— 主程序（英文名，避免 cmd 中文编码问题，可改名为「逐字输入.exe」）
- `EngineCheck.x64.exe` / `EngineCheck.x86.exe` —— 引擎自检
- `qa-desktop.exe` —— 桌面自动化测试

## 文件结构

| 文件 | 作用 |
| --- | --- |
| `Program.cs` | 主程序：窗口界面、状态机、换行规范化、跳过缩进/删除补全的逻辑 |
| `TypingEngine.cs` | 输入引擎：文本校验、字符发送（Enter/Tab/Delete 键 + Unicode 字符注入） |
| `DesktopGuard.cs` | 桌面守卫：热键注册、目标窗口捕获、修饰键检测 |
| `EngineCheck.cs` | 引擎自检工具 |
| `qa-desktop.cs` | 私有桌面自动化测试 |
| `make_icon.py` | 生成图标 typer.ico（Python + Pillow） |
| `typer.manifest` | 应用清单（DPI 感知、权限级别） |
| `build.bat` | 一键编译脚本 |
| `使用说明.txt` | 用户说明书 |

## 技术要点

- 换行、制表符、删除走真实按键（`SendInput` 的 VK_RETURN / VK_TAB / VK_DELETE），因为部分目标平台不识别 Unicode 注入的换行字符
- 可打印字符走 Unicode 注入（`KEYEVENTF_UNICODE`），不触发目标编辑器的自动补全
- 用 `RegisterHotKey` + `GetGUIThreadInfo` + `GetAncestor` 捕获并锁定目标输入控件

## 许可证

[MIT](LICENSE)
