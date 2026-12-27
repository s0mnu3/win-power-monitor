# WattTray · Windows 能耗与散热

为 Windows 11 x64 编写的本地托盘工具，参考 [Mac Power Monitor](https://github.com/s0mnu3/mac-power-monitor) 的能耗统计需求。使用 WinForms、Windows 能量计、NVML、系统 SQLite 和可选的 LibreHardwareMonitor / PawnIO。无需安装另一款风扇软件，没有联网更新、遥测或常驻 Web 服务。

[下载 Windows x64 便携版](https://github.com/s0mnu3/win-power-monitor/releases/latest/download/WattTray-win-x64.zip) · [版本和校验文件](https://github.com/s0mnu3/win-power-monitor/releases/latest) · [更新日志](CHANGELOG.md)

![WattTray 实时功耗、负载和分时用电概览，使用演示数据](docs/overview.png)

## 安装

- 便携运行时完整解压 ZIP，直接双击 WattTray.exe。
- 安装到当前用户目录时，在解压后的 WattTray 文件夹中打开 PowerShell，运行以下命令。脚本将建立开始菜单快捷方式并启动托盘采集。省略 -AutoStart 可跳过注册登录启动。升级前先从托盘退出旧版。

```powershell
.\install.ps1 -AutoStart
```

默认安装目录为 %LOCALAPPDATA%\Programs\WattTray。安装不需要管理员权限，不会安装驱动。

## 使用

1. 将 ZIP 整包解压到固定目录，双击 WattTray.exe。Windows 11 通常已有所需的 .NET Framework 4.8 运行环境。程序未签名，首次使用请确认来源。
2. 首次采样约 1 秒，平时每 5 秒一次。关闭窗口后仍在托盘记录。左键托盘图标打开面板，右键可恢复主板控制或彻底退出。按 Ctrl + 1 至 5 切换页面，Esc 关闭面板。
3. 在「设置」调整电价、机箱其他负载和基线。便携模式下可选登录后静默启动，默认关闭。普通权限即可统计本机 CPU、显卡和软件。自启动使用当前用户 Run 注册表项，移动目录前请关闭该选项。
4. 在概览切换整机和墙插，点击「电源效率曲线」查看参考曲线和当前工作点。日、近 7 天和自然周可切换，周柱可点入日历。日历可导出当月各小时 CSV。软件页按进程名搜索，点击行查看最近 7 天分时电量。

点击图例可隐藏或恢复曲线。点击排行表头可按 CPU、GPU 或合计排序。Ctrl + F 打开软件搜索，滚轮翻页。

## 电源配置

从「设置 → 电源规格」或「能耗概览 → 电源效率」打开选择面板，默认 850 W 白金、230 V。可选 18 档常见瓦数或自定义 300–2500 W，支持白牌、铜牌、银牌、金牌、白金、钛金与 115 V／230 V。确认前可比较六个负载点的估算效率。

![电源规格选择与效率预览，使用演示数据](docs/supply.png)

白金 230 V 曲线以实测样品为参考。其余配置依据 [80 PLUS 非冗余电源各等级门槛](https://www.clearesult.com/80plus/80plus-psu-ratings-explained) 在 20%、50%、100% 负载点的差值对参考样品做平移和插值。轻载区沿用首个差值，钛金在 10% 点补充相应门槛。曲线是参考模型，认证等级不保证具体型号在每个负载点的实际效率。

## 主板风扇

- 先保留 BIOS 自动散热策略，退出 FanControl、SpeedFan 和其他控扇工具。打开「主板风扇」并按提示以管理员身份重启。程序不会安装驱动。首次授权后只读检测，需要系统已有 [PawnIO](https://pawnio.eu/) 和支持的 Super I/O 芯片。
- 选择有稳定 RPM 的通道，核对接线和编号。按芯片与通道索引配对，主板上的物理标签可能不同。不要用于水泵。未接线、缺少温度或不可控的通道不会开放调速。ITE IT8613E 在主板自动模式下可能没有 PWM 百分比，界面显示「自动」。
- 选择均衡、强冷、手动百分比，或拖动曲线圆点、点击下方数值设置单调上升的曲线。点击「应用到所选通道」并确认才请求写入。各通道可单独应用。使用 CPU 与显卡的较高温度，每约 2 秒检查，降速延迟 15 秒，每次最多降 5 个百分点。最低 50%，固定模式到 75 °C 至少 90%，80 °C 起全速。具体温控保护仍需由硬件保证。
- 温度、转速或 PWM 反馈异常时请求交回主板。无调速任务时连续丢失信号会尝试每分钟重新检测，保留最近有效的转速与时间。运行时检测 FanControl 和 SpeedFan，不保证覆盖所有厂商工具。可从托盘或面板一键全部交还主板。
- 关闭面板仍调速。睡眠、正常退出或采集超时会尝试恢复接管前的状态。会记住方案，重启后需要重新确认接管。进程被强杀、内核故障、底层库返回旧读数或硬件忽略指令时，无法保证恢复。首次应用请观察实际转速和温度，异常时立即停止调速并检查 BIOS。
- 本机 MAXSUN MS-Terminator B850M PRO / IT8613E 的只读检测连续 5 次读到 Fan #2 和 Fan #3 的有效 RPM，自动模式无 PWM 反馈。没有执行调速写入，没有验证物理插座映射和自动恢复。底层读数行为见 [IT87XX 实现](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/IT87XX.cs)。

<details>
<summary>更多界面预览（均为演示数据）</summary>

![深色模式](docs/dark.png)
![电源效率](docs/efficiency.png)
![软件排行](docs/apps.png)
![历史日历](docs/history.png)
![风扇曲线预览](docs/fans.png)
</details>

## 读数与估算

- CPU 优先使用 Windows Energy Meter 的 RAPL 封装功耗。风扇检测启动后可回退到硬件库的 CPU Package。显卡读取第一块 NVIDIA 设备的 NVML 功耗和温度。已在 Ryzen 7 7800X3D 和 RTX 5070 上验证。其他平台、核显、多显卡没有实测。缺失的功率不填补，因此只读到一部分设备时总量会偏低，CSV 有 CPU 与显卡各自的有效时长。
- 整机直流功率按 CPU 封装 + 显卡 + 其他负载计算。其他负载默认 25 W，含主板、内存、存储、风扇及其他未测量部分，属于可校准的假设。本机没有独立 DRAM 能量读数。显示器和外接独立供电设备不计入。
- 墙插默认选用 850 W 白金电源参考曲线，按 [Hardware Busters 对 ASUS TUF Gaming 850W Platinum 的 230 V 实测](https://hwbusters.com/psus/asus-tuf-gaming-850w-platinum-atx-v3-1-psu-review/4/) 取近似点。没有假定你的具体型号与样品一致。按额定功率归一化，在相邻测点间线性插值转换损耗，范围外沿用端点效率。轻载、温度、输入电压和各路负载分布都会影响实际效率。可通过插座功率计校准其他负载。
- 每次采样先算交流输入功率，再按时长分别累加直流和交流 Wh、统计峰值。修改额定功率与基线只影响新记录。电费始终按历史墙插 Wh 和当前电价计算，默认 0.60 元/度。整机与墙插切换时，CPU、显卡与软件分项仍按设备端显示。
- 用 Windows 两种计时器的差值估算睡眠/休眠时间，运行均值与休眠均值分开。休眠按独立墙插功率估算，默认 2.5 W，直流端使用 75% 待机效率假设。不同休眠状态的实际功耗可能不同。关机、程序未运行和异常长的运行采样缺口不补算。按本地时钟拆分跨小时与跨日记录。
- 软件按同名进程合并，用进程 CPU 时间占比分配核心功率，没有核心计量时用封装功率减去 CPU 基线。GPU 按 Windows GPU 引擎活动分摊显卡高于空闲基线的功率。GPU 基线默认 15 W，建议按实际桌面空闲值调整。软件排行是相对估算，短命进程和不可用计数器会影响结果，合计可能低于整机。关闭软件记录会停止新的进程名与能量记录。

## 数据与维护

数据保存在 %LOCALAPPDATA%\WattTray\power.db，使用 SQLite WAL。原始功率与温度保留 14 天。小时汇总、睡眠记录、软件名与分时能量、设置和风扇方案长期保存。未记录窗口标题、命令行或完整路径。数据目录中的 WattTray.log 记录启停、采集异常与恢复、风扇接管请求和电源配置变动。达到 256 KiB 时轮换，保留一份备份。卸载时先关闭登录启动，从托盘退出，再删除程序目录和开始菜单中的 WattTray 快捷方式。若要清除历史请另行删除上述数据目录。

命令行支持 --tray 静默启动，--test 使用临时数据库自测，--probe 进行约 21 秒的低权限采集测试，--smoke 使用临时库测试托盘与窗口。--board-probe 在管理员权限下运行约 8 秒只读主板诊断，结果写入数据目录下独立的 board-*.txt。诊断文件中 -1 表示没有读数。请先退出所有控扇程序。

## 从源码构建

Windows x64 安装 .NET 10 SDK 后在项目目录执行 PowerShell 脚本 .\build.ps1。该脚本按 packages.lock.json 还原依赖、编译、运行测试并生成 dist\WattTray 和便携 ZIP。项目引用的组件和许可见 licenses 目录。
