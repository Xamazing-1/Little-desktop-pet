# 小小桌宠 · XiaoXiao Desktop Pet

一只常驻 Windows 桌面的 2D 桌面宠物。整个程序只有一个 C# 文件（`src/Pet.cs`，约 2800 行），用系统自带的 .NET Framework 4.8 编译，**不需要 Visual Studio、不需要 SDK、不联网、不读硬件信息、无广告**。

![待机 / 走路 / 抱小狐狸](docs/preview.png)

![27 帧行走循环](docs/walk.gif)

## 特性

- **透明无边框窗口**：`AllowsTransparency + WindowStyle.None + WS_EX_TOOLWINDOW`，不占任务栏、不抢焦点，可以置顶、藏进托盘、设开机自启。
- **摸头 / 捏脸 / 拎走**：按住发顶左右拖是摸头（换表情、冒爱心、加好感）；按住左脸右脸往中间拖是捏脸（三级不满 → 哭）；拖身体任意处可以把整只拎到屏幕任何位置，松手记住坐标。
- **好感度三档**（0~200，初始 60）：≤50 是抗拒期，头上扣不锈钢盆、抱臂、拖不动、不吃不看书不让抱；51~100 小心翼翼；101~200 全部解锁、话变多。
- **六种日常动作**：喂大白饭（端碗 → 送饭 → 嚼六口）、陪看书（5/10/20/30/60 分钟倒计时条）、抱抱、抱小狐狸玩偶、自己左右走、说句话。
- **27 帧闭合行走**：按源视频 24fps 原速播放，起步 0.35s 平滑加速、到点 0.4s 减速、贴边 26px 内自动掉头，转身 0.16s 水平压窄。
- **走路不变大也不变小**：行走帧素材的包围盒比待机小约 9%，渲染层按 `WALK_ZOOM = 1.1086` 放大，视觉上和站着时一样高。
- **所有姿势都有脚底影子**：中性灰径向渐变椭圆，深色壁纸和浅色壁纸下都看得见落点。
- **细节**：站着会眨眼（3.5~8.5s 一次，闭眼 120ms，三成概率连眨）、偶尔眯眼笑；被摸/被抱时飘云泡，待机时有细小星光。
- **全屏自动让位**：前台窗口铺满整块屏幕（全屏视频/游戏/PPT）时自动取消置顶压到下面，结束后自己回来。
- **单实例**：`XiaoxiaoZhuochong.SingleInstance` 互斥量，重复双击只会把已有那只叫出来。

## 快速开始

**直接用**：下载仓库里的 `小小桌宠.exe`，和 `assets` 文件夹放在同一目录，双击运行。第一次启动出现在屏幕右下角。

**自己编译**（Windows 10/11 x64 + .NET Framework 4.8，系统自带）：

```powershell
# 方式一
src\build.bat

# 方式二
pwsh -File src\build.ps1
```

输出仓库根目录的 `小小桌宠.exe`。底层就是一条 `csc.exe` 命令，两个必须带的参数：

- `/noconfig`：不读机器上的 `csc.rsp`，否则会被额外的引用影响；
- `/codepage:65001`：源码是 UTF-8 无 BOM 的中文，不加会乱码报错。

## 玩法与状态机

| 状态 | 帧 | 触发 |
| --- | --- | --- |
| Idle | `idle` / `idle_blink` / `blink` | 默认待机，随机眨眼、眯眼笑 |
| Pet | `petting` | 按住头顶左右拖 |
| PinchL / PinchR | `pinch_left` / `pinch_right` | 按住左脸/右脸往中间拖 |
| Annoyed1~3 | `annoyed_1..3` | 捏脸升级，26 秒不捏自己消气 |
| Crying | `crying` | 捏到第三级 |
| AskHug | `asking_hug` | 哭了以后摸头安抚 1~2 秒 |
| Hug | `hugging` | 点气泡「♡ 抱抱她」或菜单 |
| FeedBase / FeedReady / Chew | `feeding_base` / `feeding_ready` / `feeding_chew` | 菜单「喂她大白饭」 |
| Study | `study` / `study_tired` | 菜单「陪她看书」+ 分钟数 |
| Toy | `toy_a` / `toy_1..toy_10` / `toy_b` | 久不理会自动，或菜单「抱抱小狐狸」 |
| Walk | `walk_01..walk_27` | 久不理会自动，或菜单「让她走走」 |
| 抗拒期 | `resist_a` / `resist_b` / `cling` | 好感 ≤50 时的站立、抗议、死抓地面 |

好感度变化：摸头 +5、喂饭 +5、抱一抱 +10、看书每 5 分钟 +1、被捏 -4；30 分钟无互动 -1 并说一句抱怨的话。

## 配置

同目录 `settings.ini`，记事本可改，重启生效；程序自己也会回写。

| 键 | 说明 |
| --- | --- |
| `scale` | 大小倍率 0.7 ~ 1.6，1.0 = 全身 267 DIP 高 |
| `x` / `y` | 上次位置（程序自己写） |
| `topmost` | 1 置顶 / 0 不置顶 |
| `pet` / `pinch` | 摸头 / 捏脸开关 |
| `chatter` / `chatter_interval` | 闲聊开关 / 两轮间隔秒数（默认 45） |
| `study_minutes` | 默认看书时长 |
| `affection` | 好感度 0~200 |
| `autostart` | 开机自启（写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `XiaoxiaoZhuochong`） |

## 目录结构

```
小小桌宠/
├─ src/
│  ├─ Pet.cs            主程序（窗口、渲染、状态机、菜单、托盘、设置）
│  ├─ app.manifest      Per-Monitor V2 DPI 感知
│  ├─ build.bat         一键编译（cmd）
│  ├─ build.ps1         一键编译（PowerShell，路径自动推导）
│  └─ *.py / *.ps1      制作素材时用过的脚本（历史保留，路径是本机绝对路径）
├─ assets/
│  ├─ body_v1/          59 张角色帧（896×1485 PNG）+ frames.txt 热区表
│  ├─ fonts/            站酷快乐体 + OFL 授权原文
│  ├─ fx/puff.png       云泡、热气的软光斑
│  └─ tray.ico          窗口 / 托盘图标
├─ docs/                README 用图（preview.png、walk.gif）
├─ 使用说明.txt          面向使用者的功能说明
└─ 小小桌宠.exe          编译产物（也可自己编）
```

## 实现细节

**帧规格**：所有帧统一 896×1485 画布，锚点固定在 `(448, 1474)`（脚底中轴），所以换帧不会上下飘、走路不会抖。59 帧 = 31 张非行走 + `idle_blink` + 27 张行走。

**热区**：`assets/body_v1/frames.txt` 存每帧 alpha 包围盒（归一化到画布），用来判断鼠标落在头发还是脸上；读不到就退化成整块窗口矩形，不影响运行。

**行走**：27 帧按 41.67ms 一帧循环（`WALK_TOTAL_MS = 1125`），速度 `0.2 身位/秒`，位置曲线 `fIn * fOut * fEdge * |flipCur|`——0.35s 渐入、0.4s 渐出、距屏幕边 26px 内降到三成速度、转身时按余弦收窄。窗口位置每 20.83ms 刷一次（每帧两下），不是整像素跳格。

**影子**：`RadialGradientBrush` 椭圆，放在角色层下面、不参与命中测试；颜色中性灰 `(116,112,110)`，alpha 130→78→28→0，宽 = `charW × 0.72`，高 = `charSize × 0.048`，底边贴窗口底。

**全屏判断**：取前台窗口矩形和它所在显示器矩形比较，铺满（含任务栏区域）才算全屏；最大化但留着任务栏的窗口不算。连续几次检测到不再是全屏才恢复置顶，避免视频切窗口时闪烁。

**调试**：目录下放一个 `debug.flag`，程序会把状态变化写进 `debug.log`（默认不写）。素材脚本 `src/toycap.ps1` 可以按进程 ID 抓窗口截图做逐帧核对。

## 打包安装程序

```powershell
pwsh -File src\installer\build_installer.ps1 -Version 1.2
```

产物是单文件安装包（`Setup.cs` 内嵌 `payload.zip` + `uninstall.exe`），安装到当前用户目录并写卸载项。打包时按 `Pet.cs` 里的 `FrameNames` **白名单**收帧，`assets\body_v1` 里多出来的图片不会混进包；缺帧直接报错。核对内容可以静默解包：

```powershell
.\小小桌宠_安装程序_1.2.exe /extract-only D:\tmp\check
```

当前 1.2 包：66 个文件、44.7 MB（59 帧 + 字体 + 云泡 + 图标 + exe + 说明）。

## 已知限制

- 只支持 Windows（WPF + Win32 窗口样式），不支持 macOS / Linux。
- 别的程序全屏时她会主动躲到下面，所以录屏/直播全屏预览时看不到她，这是设计行为。
- `Win + D` 会把她一起最小化，需要从托盘双击叫回来。
- 抓窗口截图（`PrintWindow`）拿不到透明通道，背景会是纯黑，这是抓图方式的问题，不是渲染问题。

## 更新记录

- **1.2**：右键菜单收敛为「动作 / 好感度 / 大小」三层；行走帧按 1.1086 放大，走路不再看起来缩小；所有姿势加脚底影子；喂饭取消 1.13 / 1.17 倍放大，和待机同尺寸；帧表从 63 精简到 59（去掉从未使用的 `listening`、`crouch`、`spoon_empty`、`spoon_loaded` 和旧单帧 `walk`），安装包 52.9 MB → 44.7 MB。
- **1.1**：接入 27 帧行走、抱小狐狸 12 帧、气泡字体换成站酷快乐体、安装包构建脚本。

## 素材与许可

- 角色立绘与动作帧以 图为底稿，再用 `src/` 里的脚本做清洗、对齐、合成；中间素材（约 400 MB 的草稿和备份）没有放进仓库。
- 界面字体为 **站酷快乐体**，SIL Open Font License 1.1，授权原文见 `assets/fonts/OFL.txt`。
- 代码可自由阅读、编译、在本机使用；**角色形象与美术素材请勿商用、勿二次分发**。如需以开源协议（MIT / Apache-2.0）发布代码，请在本仓库补一份 `LICENSE` 并在此节声明。
- 运行产物 `settings.ini`（含屏幕坐标）、`debug.log` 属于本机私有数据，提交前建议忽略。
