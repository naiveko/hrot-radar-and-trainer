# HROT 雷达 Mod v1.0.0

HROT（GOG 版，`G:\HROT\HROT.exe`，32 位 Delphi / GLScene 引擎，无 ASLR）的外部雷达覆盖层：只读取游戏进程内存并在游戏窗口上叠加透明指引，**不注入 DLL、不修改游戏文件、不改动存档或配置**。

- 彩色菱形 + 名称 + 距离标签：标记当前关卡里 `thing` 实体表中的弹药、医疗、护甲、钥匙/钥匙柱、武器、开关与道具。
- 屏幕内目标在目标位置画菱形 + 标签；屏幕外（或背后）的目标在屏幕左/右边缘画同色箭头 + 标签，按角度排序纵向排开。
- 左上角一行摘要：生命、护甲、玩家坐标、已识别目标数。
- 按 **F8** 开关覆盖层（关掉后窗口立刻清空为透明，再按恢复）；按 **F9** 切换「仅最近目标」模式（只画屏内最近的那 1 个标记，不画离屏箭头；顶栏追加 `[仅最近]`）。
- 不做圆形雷达盘，只用颜色标记 + 标签。
- 置顶无边框、鼠标点击穿透窗口；跟随游戏客户区移动/缩放，游戏最小化时自动隐藏。
- 高 DPI 适配：进程声明 DPI 感知，按物理像素的客户区定位和绘制（在 3840×2160、150% 缩放的桌面上实机验证，窗口 2880×1536 与游戏客户区对齐）。

## 文件结构

```text
HROT 雷达Mod\
├─ src\HrotRadar.cs             单文件 C# 源码（WinForms + ReadProcessMemory）
├─ build.ps1                    编译脚本（.NET Framework 4.x csc）
├─ bin\HrotRadar.exe            编译产物（运行本程序）
├─ bin\HrotRadar.ini            默认配置（与 exe 同目录）
├─ 启动雷达.bat                 普通权限启动
├─ 以管理员身份启动雷达.bat     UAC 提权启动（游戏以管理员身份运行时用）
├─ screenshots\
│  ├─ 01-onscreen-markers.png   屏内菱形对齐到 ammo_brok 弹药箱 + 左侧离屏箭头列表
│  ├─ 02-offscreen-arrows.png   多数目标在视野外的离屏箭头列表
│  └─ 03-f8-off.png             按 F8 后覆盖层关闭（只剩游戏画面）
├─ preview.png                  预览图（1280×720）
├─ README.md                    本文件
└─ HROT 雷达Mod v1.0.0.zip      可分发压缩包（bin、启动脚本、README、截图、preview）
```

正式版本只包含 `bin\`、启动脚本、README 与截图，不含测试脚本或注入组件。

## 使用

1. 先启动 HROT（`G:\HROT\HROT.exe`）并进入关卡（主菜单或尚未进入关卡时，雷达只显示一行「HROT Radar：等待游戏进入关卡…」）。
2. 运行 `bin\HrotRadar.exe`，或双击 `启动雷达.bat`；游戏以管理员身份运行时用 `以管理员身份启动雷达.bat`。
3. 雷达自动找到类名为 `TForm1` 的游戏窗口并把自己的窗口贴到它的客户区上；**F8** 开关覆盖层，**F9** 只保留屏内最近目标。
4. 退出：任务管理器结束 `HrotRadar.exe`。关掉游戏时雷达自动隐藏并回到「等待」状态；窗口会一直轮询等游戏重新出现（进程不退出，无托盘图标）。
5. 卸载：删除本目录即可；不写注册表、不改游戏目录。

雷达不要求放在游戏目录；配置固定从 exe 同目录的 `HrotRadar.ini` 读取（没有 ini 就用内置默认值，与 `build.ps1` 生成的内容相同）。

## 判定规则与内存依据

以下偏移全部来自对本机 `G:\HROT\HROT.exe`（GOG 版，ImageBase `0x400000`，`DllCharacteristics=0` 无 ASLR）的实测；程序每次附着都用 `Process.MainModule.BaseAddress` 重新取模块基址，地址写成 `模块基址 + RVA`。

### 模块静态地址（RVA）

| 用途 | RVA | 类型与说明 |
| --- | --- | --- |
| 玩家坐标 | `0x13CA170` | float ×3：x、y、z（y 为脚底高度，例如 `-9.375`） |
| 朝向向量 | `0x13CA188` / `0x13CA190` | float：`-sin yaw` / `-cos yaw`（程序取负号得到前进方向 `fx, fz`） |
| 生命 | `0x13CA194` | int32，上限 200 |
| 护甲 | `0x13D7770` | int32，上限 200 |
| 关卡实体表（thing 表） | `0x14B7D90` | 步长 `0x68`，最多按 512 条读；遇 `typeId == 0` 停止 |

### 实体表记录（步长 0x68）

| 偏移 | 类型 | 说明 |
| --- | --- | --- |
| `+0x00` | int32 | 类型 ID（`thing` 定义编号） |
| `+0x04` | float ×3 | 世界坐标 x、y、z |

- 进入关卡后表里约 235 条记录（第一关 `KOSMONAUTŮ STATION` 起始区实测 235 条，重启同一关后又是 235 条）。
- 实体类型名字表：对 `HROT.exe` 里 `call 0xdbe7e0`（thing 类型定义构建器，参数为 id、名称、分组）的调用表做静态扫描，还原出 837 条 `ID → 名称`（836 个不同 ID，ID `732` 在 exe 里定义了两次，后一条 `srp` 生效；最大 ID 856），内嵌进程序（`NameData`）。表里出现的 ID 都有名字；万一遇到缺名 ID 会显示为 `id<数字>` 且不参与分类。
- 只读取 `OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION)` + `ReadProcessMemory`，不写游戏内存、不注入代码。
- 每帧（33 ms）读玩家状态；实体表每 1 秒重读一次；进入新关卡/重新开始后自动跟随（表内容按当前关卡刷新即可）。

### 分类规则（`CategoryOf`）

| 类别 | 颜色 | 判定 |
| --- | --- | --- |
| 弹药 | 黄 | 名称以 `ammo_` 开头（`ammo_pis2` `ammo_brok` `ammo_brok2` `ammo_sam` `ammo_min` `ammo_rpg` 等） |
| 医疗 | 绿 | `medkit`、`obvaz*` |
| 护甲 | 蓝 | `armor` |
| 钥匙 / 钥匙柱 | 青 | 名称含 `key`，或以 `sloupek_` 开头（rusted / silver / gold / horse 的柱子） |
| 武器 | 橙 | `samopal` `tarasnice` `brokovnice` `pistole` `kulomet` `bleskomet` `vrcidlo` `srp` `brno` `projektor` `vypoustec` |
| 开关 | 灰 | 以 `switch` 开头，或 `kohout` `az5` `panel` |
| 道具 | 紫 | `medaile` `konzerva` `mapa` `rusted` `silver` `gold` `pivo` `pivobasa` `babuska1` |

其余 `thing`（家具、装饰、灯具、地形碎块等，占第一关表内 235 条中的大多数）一律不标记 —— 敌人根本不在这个表里，见「未验证与已知限制」。

### 屏幕投影（外部覆盖层自己算）

对每个已分类 `thing` 的平面坐标 `(tx, tz)`：

```
dx = tx - px;  dz = tz - pz
dist = hypot(dx, dz)                // 只算水平距离
forward = dx*fx + dz*fz             // 视线方向分量
right   = dz*fx - dx*fz             // 画面右方向分量（实测：游戏画面右 = bearing < yaw）
ang     = atan2(right, forward)
cx = W/2;  cy = H/2;  focal = cx / tan(Fov/2)
sx = cx + focal * tan(ang)
dy = ty - (py + 3)
sy = cy - focal * dy / max(forward, 1)
```

- `W,H` 取覆盖层客户区（= 游戏客户区，物理像素），`Fov` 取 ini 的配置（默认 90，与 HROT 默认 FOV 一致）。
- 屏内条件 `forward > 0.05 且 |ang| <= Fov/2 * 0.92`；`sx` 夹到 `[60, W-60]`，`sy` 夹到 `[100, H-70]`。
- 名额分配：屏内目标按距离从近到远画菱形，占 `MaxMarkers` 个名额；剩余名额给屏外目标，屏外按 `|ang|` 升序取，左右两侧分别从 `y=130` 起每 30 px 放一个箭头（`x=44` / `W-44`），两侧合计最多 8 个。
- 显示距离为水平距离，保留 1 位小数（如 `ammo_pis2 12.4`）。每帧（33 ms）读玩家状态；实体表每 1 秒重读一次，关闭覆盖层时也照常轮询内存，再打开立即是最新状态。

## 配置项（`bin\HrotRadar.ini`，UTF-8）

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Range` | `30` | 只标记距玩家水平距离 ≤ 该值的 `thing`（游戏坐标单位，≈米） |
| `Fov` | `90` | 水平视场角（度），用于把方向换成屏幕 x。改了游戏内 FOV 就要同步改这里 |
| `MaxMarkers` | `14` | 同屏最多显示的标记数（按距离从近到远取，离屏箭头也占名额） |
| `ToggleKey` | `F8` | 开关覆盖层的按键（`F8` 写法或 `0x77` 十六进制写法） |
| `ModeKey` | `F9` | 切换「仅最近目标」的按键 |
| `ShowDistance` | `1` | 标签是否附带距离数值（1/true 开，0 关） |

## 实机验证记录

环境：HROT GOG 版（`G:\HROT\HROT.exe`，32 位）、第一关 `KOSMONAUTŮ STATION` 起始区，桌面 3840×2160 @150%，游戏窗口客户区 1920×1024（逻辑）→ 覆盖层物理客户区 2880×1536。

- **读值**：玩家坐标 `(81.018, -9.375, 57.0)`、生命 200、护甲 200；朝向字段 `0x13CA188/190` 读得 `(-0.782, -0.623)`，取负归一后与相机前向 `0xDE79A0/0xDE79A8` 的水平分量一致（yaw `51.44°`）。实体表 235 条、100 个不同 type ID（全部有名字），按分类规则留下 46 个目标。
- **敌人不在表内**：当前表里出现的 100 个 type ID 全是场景装饰与可拾取物（数量最多的：`bakelit`×26、`zarivka`×23、`lampa4_bulp`×8、`skrin_sat`×6、`trubka_dolu`×6、`ammo_brok`×5、`konzerva`×5、`luzko`×5…），没有 `nemcok`(803)、`nem_vez`(811) 等敌人 ID。
- **46 个目标的构成**（按分类规则逐项数）：弹药 12（`ammo_brok`×5、`ammo_brok2`×2、`ammo_rpg`×2、`ammo_min`×1、`ammo_pis2`×1、`ammo_sam2`×1）、医疗 4（`medkit`×2、`obvaz`×2）、护甲 1、武器 3（`samopal`/`brokovnice`/`tarasnice` 各 1）、钥匙柱 3（`sloupek_gold`/`sloupek_silver`/`sloupek_rusted`）、开关 8（`switch4_0`×3、`switch1_0`×2、`kohout`×2、`az5`×1）、道具 15（`konzerva`×5、`medaile`×2、`pivo`×2，`mapa`/`pivobasa`/`babuska1`/`gold`/`silver`/`rusted` 各 1）。`kohoutek`（水龙头）不匹配 `kohout`（开关），`sloupek_*` 统一按前缀归为钥匙柱。
- **投影标定（修正过一次符号）**：在同一走廊把一个可见的 `ammo_brok` 弹药箱当特征物，在 4 个 yaw（`-136.13° / -138.98° / -141.83° / -144.68°`）截图量它画面 x（物理像素 `520 / 423.5 / 318 / 201`）：
  - 用 `u = cx + F·tan(bearing − yaw)` 拟合，bearing 在 4 个角度下漂 16.7°，不成立；
  - 用 `u = cx − F·tan(bearing − yaw)` 拟合，`F = 1440 px`（= 水平 90°，`cx=1440`）时 bearing 收敛到 `-103.6° ± 0.4°`，与实体表里 `ammo_brok (57.5, 51.5) → bearing -103.16°` 一致。
  - 因此把源码里 `right = dx*fz - dz*fx` 改为 `right = dz*fx - dx*fz`（符号翻转）。修正后 `yaw=-123.59°` 时 `ammo_brok (57.5,51.5)` 的预测 `sx=904`，截图里该菱形中心实测 `903~904`（列扫描 901–906 实心）；可见箱体 sprite 像素在 `x=835..890`（中心 ≈862），sprite 相对实体中心偏左约 40 px（≈1.6°，不到一个箱宽），属于引擎 sprite 绘制锚点/取整差异。
  - 修正前的错误符号会让屏内目标左右镜像（弹药箱跑到右边 ~1976 处），这也是实机截图核对时发现并修掉的。
  - 另用控制台 `fov 60` 改 FOV 再切回，确认 FOV 改变时画面缩放随之变化，恢复默认后 `F=1440 px` 依旧成立（即默认 FOV=90）。
- **屏内标记**（`screenshots/01-onscreen-markers.png`，yaw `-123.59°`）：顶栏 `HROT 雷达 HP 200 护甲 200 X 81.0 Z 57.0 目标 46`；屏内 5 个菱形 `switch1_0 17.1 / brokovnice 20.6 / ammo_brok 24.2 / ammo_brok 23.4 / samopal 29.5`，左侧 8 个离屏箭头 `kohout 9.2 / ammo_rpg 24.0 / babuska1 23.0 / konzerva 14.3 / armor 22.1 / ammo_min 12.9 / ammo_brok2 25.1 / switch4_0 21.9`。
- **离屏箭头**（`screenshots/02-offscreen-arrows.png`，yaw `-147.53°`）：左侧纵列 8 个箭头（`ammo_brok 23.4 / ammo_brok 24.2 / konzerva 5.5 / brokovnice 20.8 / switch1_0 17.1 / kohout 9.2 / ammo_rpg 24.0 / babuska1 23.0`，按偏角从小到大），屏内只剩左上角 `samopal 29.5` 一个菱形；画面左侧同时能看到 `ammo_brok` 弹药箱与 `konzerva` 罐体本体。两侧箭头方向与游戏画面一致（目标在左 → 箭头指左）。
- **F8 开关**：按 F8 后覆盖层立即清空（`screenshots/03-f8-off.png` 只有游戏画面，顶栏/标记全部消失），再按 F8 恢复显示。
- **高 DPI**：在 150% 缩放的桌面上覆盖层客户区实测 2880×1536 物理像素、位置 (0,0) 与游戏客户区一致；标签 `sx` 与预测的物理像素一致（无 1.5 倍错位）。给窗口加了 `AutoScaleMode.None` 防止 WinForms 按字体自动放大控件坐标。
- **F9**：只改 `limit` 并跳过离屏箭头（顶栏加 `[仅最近]`），**没有实机按键验证**，逻辑与 F8 同一套 `GetAsyncKeyState` 边沿检测。

## 未验证与已知限制

- **未包含敌人追踪**：HROT 的敌人（exe 里定义了 `nemcok`(803)、`nem_vez`(811) 等类型）不在这个 `thing` 表里 —— 第一关起始区表内 100 个 type ID 全为场景/物品，没有敌人；寻找敌人列表（独立的敌人生成表/对象池）的工作未完成。v1.0 雷达只标记 `thing` 表里的物品/武器/弹药/医疗/护甲/钥匙/开关/道具，顶栏「目标 46」是分类后的 item 数，不是敌人数。**后续版本如找到敌人列表再补**。
- 没有视线遮挡检测：墙后的物品也会显示标记（数值仍然有效，只是看不见）。
- `sy` 的垂直投影用 `py+3`（眼高约 3 单位）与 `forward` 线性换算，属于近似；对近距离/高空目标会有偏差（`sy` 已夹在屏内）。本次未做垂直标定。
- 只在第一关 `KOSMONAUTŮ STATION` 的起始区与走廊做过实机验证；该表地址 `0x14B7D90` 位于游戏 .bss 全局区、重开同一关后仍是 235 条，但其他关卡/其他章节没有逐关验证（同址的可能性高，未实测）。
- FOV 假设为 90（HROT 默认）；若在游戏选项里改了 FOV，需要把 ini 的 `Fov` 改成一样，否则标签会随偏角增大而偏移。
- 类型名字表来自 exe 静态扫描（837 条、836 个不同 ID，`id 732` 重复定义取后者），本关表内所有 ID 都有名字；缺名 ID 会显示为 `id<数字>` 并且不参与分类。
- 本雷达依赖 `HROT.exe` 这个具体版本（GOG 版 gameId 1809782847，buildId 58203718236393202，`HROT.exe` 10,595,840 字节）；游戏更新后 RVA 变了会读不到数据（界面显示「等待游戏进入关卡」），需要重新定位。

## 重新编译

```powershell
pwsh -NoProfile -File .\build.ps1
```

- 用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（.NET Framework 4.x）编译 `src\HrotRadar.cs` 为 `bin\HrotRadar.exe`，无需额外运行库。
- 脚本先复制源码到 `%TEMP%\HrotRadarBuild` 再编译（旧版 csc 对含空格/中文路径有坑），产物拷回 `bin\`；`bin\HrotRadar.ini` 仅在缺失时生成默认配置，不会覆盖已有配置。

## 许可

GNU GPL-3.0-only（见仓库根目录 `LICENSE`）。仅用于单人离线游戏与学习交流。