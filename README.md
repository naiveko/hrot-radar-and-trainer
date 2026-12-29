# HROT 雷达 Mod 与 Cheat Engine 修改器

本仓库包含 HROT（GOG 版，`HROT.exe`，32 位 Delphi 引擎，无 ASLR）的两个单机工具：

- **外部雷达 Mod**：透明置顶覆盖层（C# WinForms），用彩色标记 + 距离标签实时指引当前关卡里的弹药、医疗、护甲、钥匙/钥匙柱、武器、开关与道具；屏幕外用同色箭头标出方向。只读取游戏进程内存，不注入 DLL、不修改游戏文件或存档。**v1.0 不含敌人追踪**（敌人不在已定位的 `thing` 实体表里）。
- **Cheat Engine 修改器**：Cheat Engine 7.6 `.CT` 表（66 条记录），全部是 `HROT.exe` 模块内静态 RVA，支持一键满血 200 + 满甲 200 + 全弹药补满 + 4 把钥匙；另含生命/护甲/无敌/难度/坐标参考、钥匙 4 项、弹药 15 项、弹药上限 15 项、武器拥有 15 项。

> 仅用于单人离线游戏与学习交流，请自备正版游戏。本仓库不包含游戏本体或任何游戏资源文件。本项目与游戏开发商、发行商无关联。

## 仓库内容

| 路径 | 内容 |
| --- | --- |
| `radar-mod/` | 外部雷达 Mod：C# 源码、编译脚本、可执行文件、启动脚本、配置与详细说明 |
| `radar-mod/bin/HrotRadar.exe` | 雷达 Mod 可执行文件（.NET Framework 4.x / WinForms，无需额外运行库） |
| `radar-mod/bin/HrotRadar.ini` | 默认配置（Range/Fov/MaxMarkers/F8/F9/ShowDistance） |
| `radar-mod/README.md` | 内存依据、分类规则、投影公式、配置项、实机验证记录与已知限制 |
| `cheat-table/HROT 修改器.CT` | Cheat Engine 7.6 修改表（66 条记录） |
| `cheat-table/启动游戏并加载修改器.bat` | 未检测到进程时启动 HROT，再启动 CE 并加载本表 |
| `cheat-table/使用说明.md` | 修改器功能、静态 RVA 偏移表、一键脚本逻辑、验证记录与未验证项 |
| `LICENSE` | GNU GPL-3.0 |

## 雷达 Mod

### 功能

- **彩色菱形 + 名称 + 距离**：标记当前关卡 `thing` 实体表里分类出的目标 —— 弹药（黄）、医疗（绿）、护甲（蓝）、钥匙 / 钥匙柱（青）、武器（橙）、开关（灰）、道具（紫）。
- 目标在画面内：目标位置画菱形 + 标签；在画面外或背后：屏幕左/右边缘画同色方向箭头 + 标签，左侧按偏角从小到大纵向排开（两侧合计最多 8 个）。
- 左上角摘要条：`HROT 雷达 HP 200 护甲 200 X 81.0 Z 57.0 目标 46`，下方提示 `F8 开关覆盖层 F9 仅最近目标`。
- 不做圆形雷达盘，只用颜色标记 + 标签。
- 按 **F8** 开关覆盖层（关掉后立刻清空为透明）；按 **F9** 切换「仅最近目标」模式（只画屏内最近 1 个标记，不画离屏箭头）。
- 置顶无边框、鼠标点击穿透；跟随游戏客户区移动/缩放，游戏最小化时自动隐藏。
- 高 DPI 适配（进程声明 DPI 感知，按物理像素绘制），在 3840×2160 @150% 桌面实机验证。

### 使用

1. 先启动 HROT（`G:\HROT\HROT.exe`）并进入关卡（主菜单时只显示一行「等待游戏进入关卡」）。
2. 运行 `radar-mod\bin\HrotRadar.exe`，或双击 `radar-mod\启动雷达.bat`；游戏以管理员身份运行时用 `radar-mod\以管理员身份启动雷达.bat`。
3. 按 **F8** 开关，**F9** 只保留最近目标。

雷达不要求放在游戏目录，`HrotRadar.ini` 与 exe 同目录即可。退出用任务管理器结束 `HrotRadar.exe`（无托盘图标、不写注册表）。

### 截图

第一关起始区走廊（yaw≈-123.6°）：屏内 5 个菱形（`switch1_0 / brokovnice / ammo_brok ×2 / samopal`）+ 左侧 8 个离屏箭头，其中一个 `ammo_brok` 菱形正压在画面里的弹药箱上：

![onscreen markers](radar-mod/screenshots/01-onscreen-markers.png)

转头后（yaw≈-147.5°）：左侧纵列 8 个离屏箭头，屏内只剩 `samopal 29.5`，画面左缘可见 `ammo_brok` 箱子与 `konzerva` 罐体：

![offscreen arrows](radar-mod/screenshots/02-offscreen-arrows.png)

按 F8 关闭覆盖层后的纯游戏画面（顶栏与全部标记消失）：

![f8 off](radar-mod/screenshots/03-f8-off.png)

### 实现与限制

- 通过 `HROT.exe` 的模块相对 RVA 读取：玩家坐标 `0x13CA170`、朝向 `0x13CA188/0x13CA190`、生命 `0x13CA194`、护甲 `0x13D7770`、关卡 `thing` 表 `0x14B7D90`（步长 `0x68`，`[typeId][x][y][z]`）；只用 `ReadProcessMemory`，不写游戏内存、不注入。
- 类型名字表由 `call 0xdbe7e0` 定义调用静态还原（837 条、836 个不同 ID），内嵌在源码里；分类规则按名称前缀/精确匹配。
- 屏幕投影由覆盖层自己算：`right = dz*fx − dx*fz`（实测符号，见 radar-mod README 的标定记录），`focal = (W/2)/tan(Fov/2)`，默认 FOV 90 与游戏默认一致。
- **不含敌人追踪**：第一关 `thing` 表 235 条、100 个 type ID 全是场景与可拾取物，没有 `nemcok` 等敌人；敌人列表尚未定位。
- 只在第一关 `KOSMONAUTŮ STATION` 起始区实机验证；`sy` 垂直投影为近似、未做遮挡检测；F9 逻辑未实机按键验证。均详见 `radar-mod/README.md` 的「未验证与已知限制」。

更多细节见 [`radar-mod/README.md`](radar-mod/README.md)。

## Cheat Engine 修改器

对应文件：`cheat-table/HROT 修改器.CT`，适用于 Cheat Engine 7.6、GOG 版 HROT（`HROT.exe`，32 位，无 ASLR，ImageBase `0x400000`）。

### 功能

- **一键**：写 `生命 = 200`、`护甲 = 200`、按 `弹药上限[i]` 把 15 个弹药槽填满（上限为 0 的槽不写）、写 4 个钥匙字节 = 1。带守卫：读不到模块或生命不在 `1..1000`（未进关卡）就报错中止。取消勾选无操作（`[DISABLE]` 为空）。
- **玩家（10 项）**：生命值、护甲值、无敌（`gott`）、难度系数、难度索引、X/Y/Z、朝向 X/Z（后三项为只读参考，写坐标会被游戏改回、写朝向不改变画面）。
- **钥匙（4 项）**：4 个字节（`0x13D79CC/CD/CE` 与 `0x13D7776`）。
- **弹药（15 项）**：u16 数组 `HROT.exe+13D780C`，索引 1..15 = 武器号。
- **弹药上限表（15 项）**：u16 数组 `HROT.exe+13D9BE8`。
- **武器拥有标志（15 项）**：byte 数组 `HROT.exe+13D77FC + i`，1 = 拥有。

全部为静态 RVA，没有指针链；换关卡、重开游戏只需重新附加进程。

### 使用

1. 启动游戏并**进入关卡**（主菜单时一键脚本会报「玩家生命异常：请先进入关卡」）。
2. 运行 `cheat-table\启动游戏并加载修改器.bat`，或在 CE 7.6 里打开 `.CT` 并附加 `HROT.exe`。
3. 勾选 `★ 一键`，或按需勾选单项冻结 / 改写数值。

完整说明、偏移表与验证记录见 [`cheat-table/使用说明.md`](cheat-table/使用说明.md)。

## 验证状态

- **CE 修改器**：已在 Cheat Engine 7.6 内加载并逐条读取 66 条记录；勾选一键后回读：生命 200、护甲 200、4 个钥匙字节 = 1、15 个弹药槽 = 各自上限（999 / 100 / 60 / 200 / 30 / 30 / 30 / 6 / 500 / 0 / 24 / 0 / 0 / 0 / 0），游戏 HUD 左下角 4 把钥匙图标点亮，雷达同读字段显示 `HP 200 护甲 200`。
- **雷达 Mod**：第一关起始区实机验证：`thing` 表 235 条 / 分类 46 个目标（弹药 12、医疗 4、护甲 1、武器 3、钥匙柱 3、开关 8、道具 15）；用可见 `ammo_brok` 弹药箱在 4 个 yaw 下量像素拟合出 `F=1440 px`（水平 FOV 90°）并据此修正了 `right` 的符号；修正后预测 `sx=904`，截图实测菱形中心 903~904；F8 开关（关后旧画面消失、再按恢复）与 150% DPI 对齐已验证。
- **未验证**：无敌 / 难度 / 坐标 / 朝向只做了读值，未改值验证；F9 只写了逻辑未按键实测；其他关卡、敌人的雷达追踪、`sy` 垂直投影未验证。详见两个子 README。

## 目录结构

```text
hrot-radar-and-trainer/
├── README.md
├── LICENSE
├── .gitignore
├── cheat-table/
│   ├── HROT 修改器.CT
│   ├── 使用说明.md
│   └── 启动游戏并加载修改器.bat
└── radar-mod/
    ├── README.md
    ├── build.ps1
    ├── preview.png
    ├── 启动雷达.bat
    ├── 以管理员身份启动雷达.bat
    ├── bin/
    │   ├── HrotRadar.exe
    │   └── HrotRadar.ini
    ├── src/
    │   └── HrotRadar.cs
    └── screenshots/
        ├── 01-onscreen-markers.png
        ├── 02-offscreen-arrows.png
        └── 03-f8-off.png
```

## 许可协议

本项目原创的雷达 Mod 源码与二进制、Cheat Engine 表与文档均采用 **GNU General Public License v3.0（GPL-3.0-only）**，完整条款见 [`LICENSE`](LICENSE)。

## 免责声明

- 本项目仅供单人离线游戏与学习交流使用，请勿用于联机、绕过 DRM 或侵犯他人权益的场景。
- 使用修改器或外部覆盖层可能影响游戏成就、存档或体验，请自行承担风险。
- 游戏名称与相关商标、版权归其各自权利人所有；本项目与官方无关。

> 文档中出现的 `G:\HROT\...`、`C:\Users\GUGU\Documents\CE\...` 等路径为作者本机工作目录示例。