# Desktop Align（`desktop-align`）

**零依赖 Windows 桌面图标归位小工具（纯 C# / 系统自带 .NET Framework 4.x 编译）—— 一键学习你的手动桌面排列，在切换外接屏、分辨率与缩放比例（DPI）后精准归位，支持单排居中顶部工作区与一键撤销。**

[English](README.md) | [简体中文](README.zh-CN.md)

---

## 为什么做这个工具？

在笔记本高分屏（175% / 200% 缩放）与外接显示器（100% / 150% 缩放）之间来回切换时，Windows 桌面图标经常被打乱。`desktop-align` 不装常驻后台、不改注册表、无任何第三方依赖：

- **直接学习你的真实排列**：手动摆好桌面后点击「保存当前排列」，自动记录左右两侧相对网格锚点（含右下角贴底项）以及主屏正上方的单排居中工作入口。
- **跨分辨率与 DPI 自适应计算**：读取当前主屏可用工作区、DPI 与系统图标网格间距，严格只在主屏内排布，绝不把图标挤到副屏。
- **可撤销、零误伤**：每次整理自动写入撤销快照（`data/undo.json`）与历史记录；对已经整齐的桌面重复点击不会覆盖上一次有效撤销记录。
- **硬性防呆护栏**：主屏容纳不下、顶部工作行超出一排或桌面项目发生并发变化时，立即中止并提示，不破坏当前桌面。
- **极致轻量无后台**：单文件 `align.exe`，无开机自启、无守护进程、无联网请求，关掉面板即彻底退出。

---

## 快速编译与使用

无需安装 Visual Studio 或下载 NuGet 包，直接调用 Windows 自带的 `.NET Framework` 编译器 `csc.exe` 一键构建：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译完成后会在当前目录生成 `align.exe`。

### 日常使用步骤

1. 双击运行 `align.exe`（可创建桌面快捷方式，**保持参数为空**，双击只打开控制面板）。
2. 手动把桌面图标摆成你喜欢的左右分组 + 顶部居中工作区。
3. 点击 **「保存当前排列」**，在本地生成个人规则文件 `rules.json`。
4. 换屏或改缩放后桌面被打乱时，打开面板点击 **「整理当前主屏」** 即可一键归位。
5. 如需回退，点击 **「撤销上次整理」**。

---

## 目录结构

```text
desktop-align/
├── src/
│   ├── App.cs                  # WinForms 面板与交互流程
│   ├── DesktopShell.cs         # Explorer 桌面 COM / 网格与 DPI 读取
│   ├── LayoutPlanner.cs        # 确定性网格排布求解器
│   ├── LayoutLearner.cs        # 手动桌面布局学习器
│   ├── PlannerTests.cs         # 27 项排布单元测试
│   ├── LayoutLearningTests.cs  # 18 项布局学习单元测试
│   └── align.manifest          # Per-Monitor V2 DPI 声明清单
├── tools/
│   └── make-icon.ps1           # 多尺寸 32bpp 图标生成脚本（16–256px）
├── build.ps1                   # 一键编译脚本
├── align.ico                   # 应用图标
├── CITATION.cff
├── llms.txt
└── LICENSE
```

> 运行时生成的个人规则 `rules.json` 与快照目录 `data/` 已在 `.gitignore` 中排除，不会混入 Git 仓库。

---

## 开源协议

基于 [MIT](LICENSE) 协议开源。
