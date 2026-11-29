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

