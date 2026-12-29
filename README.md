# 班级随机点名器

一款面向课堂的 Windows 桌面随机点名工具。程序只在本地运行，不联网、不上传、不记录个人信息，也没有广告、统计或自动更新检查。

项目主页：https://github.com/FuFeng2011/banji-suiji-dianmingqi

## 主要功能

- 名单管理：手动输入、批量粘贴、从本地文件导入，实时显示，可逐条删除或一键清空，名单自动保存在本机。
- 手动输入支持换行、英文逗号、中文逗号、顿号分隔姓名。
- 文件导入自动识别 txt、csv、tsv、xlsx 中的姓名列，并忽略标题、序号、学号、班级、性别、备注等非姓名内容。
- 随机点名：滚动约 1.8 秒，先快后慢，可手动提前停止；定格后大号显示姓名、本次序号和名单序号。
- 可选「排除已抽中」与「重置本轮」；隐藏页面可按姓名调整被点名机会。
- 外观始终跟随 Windows 系统浅色或深色设置，无手动主题切换。
- 窗口支持最大化、Windows 贴边后从标题栏拖回，并支持系统圆角与阴影。

## 授权

本项目采用 **MITNC-1.1（MIT + No Capture License）**，完整条款见 [LICENSE](LICENSE)。

MITNC-1.1 是源可用授权，不是 OSI 认定的开源许可证；其中 NC 指 No Capture（限制特定 AI 抓取与封闭行为），并非非商业用途限制。非排除方可以自由使用、修改、分发和商用，但须保留版权与许可声明。

HandyControl 3.5.1 由 HandyOrg 提供，按其项目许可证随二进制依赖分发；.NET Framework 4.8 运行库由 Microsoft 提供，安装器仅在用户电脑上尚未安装时静默部署官方离线包。

## 环境与构建

- 目标系统：Windows 7 SP1 及以上（Win7 / Win8 / Win10 / Win11）。
- 开发与运行技术：C#、.NET Framework 4.8、WPF、HandyControl 3.5.1。
- 源码构建需要 .NET SDK 8 或更高版本；目标电脑无需安装 SDK。

```powershell
# 构建程序文件
powershell -NoProfile -File .\build.ps1

# 制作简体中文离线安装器（需要 Inno Setup 6，会自动下载官方 .NET 4.8 离线运行库）
powershell -NoProfile -File .\tools\build-installer.ps1
```

生成的安装器包含程序文件与官方 .NET Framework 4.8 离线安装程序。安装向导为简体中文；若电脑已装有 .NET Framework 4.8，则不会重复安装运行库。安装过程不会联网下载任何组件。

## 项目结构

- `src/ClassRollCall/`：C# / WPF 主程序、主题、控件样式、导入与存储逻辑。
- `tests/CoreTests/`：核心解析、概率、存储自检查。
- `tests/UiSnapshots/`：离屏实际窗口渲染与交互检查。
- `tools/`：图标生成与安装器构建脚本。
- `installer.iss`：Inno Setup 6 简体中文安装脚本。

## 隐私说明

程序仅在 `%LOCALAPPDATA%\ClassRollCall` 保存名单、概率设置与界面偏好，不收集姓名以外的个人信息，不访问网络，不写运行日志。关于页中的 GitHub 地址仅作为项目主页链接，点击后由系统浏览器打开。