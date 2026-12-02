# 小小桌宠 · XiaoXiao Desktop Pet · v1.1.4

一只常驻 Windows 桌面的 2D 桌面宠物。用系统自带的 .NET Framework 4.8 + csc 编译，**不需要 Visual Studio、不需要 SDK、零第三方依赖、不联网、不读其它进程内存、无广告**。v1.1.0 起可以在她脚下的输入条里打字聊天（v1.1.2 起默认收起，右键唤出），模型完全跑在本机（llama.cpp + DeepSeek-R1-Distill-Qwen-7B），不经过任何云端接口。

![待机 / 走路 / 抱小狐狸](docs/preview.png)

![头顶气泡回答 + 脚下输入条](docs/preview_chat.png)

![27 帧行走循环](docs/walk.gif)

![坐下 / 站起来](docs/preview_sit.png)

## 版本

| 版本 | 内容 |
| --- | --- |
| v1.0.0 | 第一个正式版本：性能、架构拆分、资源瘦身、稳定性、业务逻辑修正、前端体验六轮打磨的合并成果 |
| v1.0.1 | 在 v1.0.0 基础上收口发布：纯逻辑层 `PetLogic` + 230 条单元测试、慢帧与交互计数指标、开发与测试指南、版本号统一到 `src/Version.cs` |
| **v1.0.2** | 走路贴边优化：按身体外沿算边界、提前 0.35 秒平滑刹停、原地转身 0.34 秒再迈步，不再边滑边翻面 |
| **v1.1.0** | 新增可输入的蕾丝对话框（贴在角色下端），接入本地 DeepSeek-R1-Distill-Qwen-7B（llama.cpp sidecar，流式 SSE）；对话纯逻辑抽出 `ChatLogic` 并补 43 条断言 |
| **v1.1.1** | 对话交互重排：回答不再占面板，改到头顶语音气泡（72 字、停留 12 秒）；面板收成 260×119 输入条，输入框 112×42、字号 21、文字水平垂直居中 |
| **v1.1.2** | 输入条默认收起、右键唤出、右上角 × 关闭并记忆；输入字体改用气泡同款站酷快乐体，字号 21→14（2/3） |
| **v1.1.3** | 新增「让她坐下 / 让她站起来」：右键菜单同一时刻只显示一条；坐下播一遍坐下动画后保持坐姿、不走动不做别的动作，站起来播一遍起身动画后恢复自动走动；坐/站同一机位同一身高，窗口按坐姿加宽 |
| **v1.1.4** | 坐下可以打断走路、抱狐狸、摸头，不用等当前动作结束；坐/起动作帧边缘的杂点清理干净 |

## 特性

- **透明无边框窗口**：`AllowsTransparency + WindowStyle.None + WS_EX_TOOLWINDOW`，不占任务栏、不抢焦点，可以置顶、藏进托盘、设开机自启。
- **摸头 / 捏脸 / 拎走**：按住发顶左右拖是摸头（换表情、冒爱心、加好感）；按住左脸右脸往中间拖是捏脸（三级不满 → 哭）；拖身体任意处可以把整只拎到屏幕任何位置，松手记住坐标。
- **好感度三档**（0~200，初始 60）：<50 是抗拒期，头上扣不锈钢盆、抱臂、拖不动、不吃不看书不让抱；50~100 小心翼翼；>100 全部解锁、话变多。
- **日常动作**：喂大白饭（端碗 → 送饭 → 嚼六口）、陪看书（1~120 分钟倒计时条）、抱抱、抱小狐狸玩偶、自己左右走、说句话。
- **27 帧闭合行走**：按源视频 24fps 原速播放，起步/收尾平滑加减速；走到屏幕边缘先刹停、原地转身、再朝回走，身体和屏幕边始终留 2 DIP，不会半个身子走出屏幕；走路时按 `WALK_ZOOM` 放大，视觉上和站着一样高。
- **所有姿势都有脚底影子**，深色/浅色壁纸下都看得见落点。
- **按需加载**：待机与小动作 20 帧常驻；走路 27 帧、抱狐狸 12 帧在动作前 4 秒预取、结束后释放并归还内存。
- **全屏自动让位**：前台窗口铺满屏幕（全屏视频/游戏/PPT）时自动取消置顶压到下面，结束后自己回来。
- **稳定性**：每个动画模块独立 try + 熔断 5 秒、累计 30 次异常整体降级（只留托盘）、配置坏文件隔离、`error.log` 1MB 轮转、托盘「运行状态 / 重新运行」。
- **单实例**：`XiaoxiaoZhuochong.SingleInstance` 互斥量，重复双击只会把已有那只叫出来。
- **坐下 / 站起来（v1.1.3，v1.1.4 可打断当前动作）**：右键菜单里她站着时只有「让她坐下」，坐下后只有「让她站起来」；坐下播一遍 2.5 秒的坐下动作后保持坐姿——不自动走动、不眨眼笑、摸头捏脸喂饭抱抱一律按不动；站起来播一遍 2.8 秒的起身动作后回到站立待机并恢复走动与其它动作。坐姿和站姿同机位、同身高（267 DIP），坐姿窗口按 900:1061 的比例加宽，脚下影子跟着变宽。正在走路、抱狐狸或摸头时点坐下会立刻收住动作，不用等。
- **对话输入条（v1.1.2）**：需要时右键 →「和她说说话…」唤出，平时收起；蕾丝输入条 260×119 DIP，输入框 112×42、字体与头顶气泡同款站酷快乐体、字号 14、文字居中；回车发送，Esc 或右上角 × 收起（下次启动仍默认不弹）。
- **本地模型（v1.1.0）**：第一次说话时拉起 `runtime\llama\llama-server.exe`（b12919 Vulkan 构建，`-ngl 99 -c 4096 --jinja`），通过 `127.0.0.1:18099` 的 OpenAI 兼容接口流式取字；模型 `models\*.gguf`（Q4_K_M 约 4.4 GB）。退出桌宠时一起 kill，不留后台进程。

## 快速开始

**直接用**：`小小桌宠.exe` 和 `assets` 目录放在一起，双击运行（或运行安装程序 `小小桌宠_安装程序_v1.1.4.exe`）。第一次启动出现在屏幕右下角。
想用对话功能，再把 `models\DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf` 与 `runtime\llama\` 放到 exe 同级（安装包不含这两个，见 `使用说明.txt` 第八节）。

**自己编译**（Windows 10/11 x64，系统自带 .NET Framework 4.8）：

```powershell
# 先关掉正在运行的实例，否则 exe 被占用（CS0016）
Get-Process -Name 小小桌宠 -ErrorAction SilentlyContinue | Stop-Process -Force

# 一键编译（build.bat 末尾有 pause，脚本里请用 cmd /c 调用）
cmd /c src\build.bat
```

底层就是一条 `csc.exe` 命令，两个必须带的参数：`/noconfig`（不读机器上的 csc.rsp）、`/codepage:65001`（源码是 UTF-8 中文）。完整命令见 `docs\开发与测试指南.md`。

**跑测试**：

```powershell
pwsh -NoProfile -File src\tests\run_tests.ps1
# 通过 287 项，失败 0 项 / ALL PASS
```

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
| 抗拒期 | `resist_a` / `resist_b` / `cling` | 好感 <50 时的站立、抗议、死抓地面 |

好感度变化：摸头 +5、喂饭 +5、抱一抱 +10、看书每 5 分钟 +1、被捏 -4；30 分钟无互动 -1 并说一句抱怨的话。

## 配置

同目录 `settings.ini`，记事本可改，重启生效；程序自己也会回写。

| 键 | 说明 |
| --- | --- |
| `scale` | 大小倍率 0.7 ~ 1.6，1.0 = 全身 267 DIP 高 |
| `x` / `y` | 上次位置（DIP，程序自己写） |
| `topmost` | 1 置顶 / 0 不置顶 |
| `pet` / `pinch` | 摸头 / 捏脸开关 |
| `chatter` / `chatter_interval` | 闲聊开关 / 两轮间隔秒数（默认 45） |
| `study_minutes` | 默认看书时长（1~120） |
| `affection` | 好感度 0~200 |
| `autostart` | 开机自启（写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`） |
| `[ai] chat_panel` | 启动时是否摆出对话面板（1/0，默认 0，右键唤出） |
| `[ai] ai_model` | 指定 `models\` 下的 gguf 文件名，空 = 取第一个 |
| `[ai]` 其它 | llama-server 参数写死在 `AiEngine.cs`（端口 18099、ctx 4096、`-ngl 99`） |

## 目录结构

```
小小桌宠/
├─ src/                    源码（19 个 .cs，csc 一次全编）
│  ├─ Version.cs           版本号唯一来源（exe 属性 / 运行状态 / 安装包）
│  ├─ Logic.cs             纯逻辑层 PetLogic（规则+常量，可单测）
│  ├─ ChatLogic.cs         对话纯逻辑（人设/请求 JSON/SSE 解析/去思考段，可单测）
│  ├─ AiEngine.cs          llama-server 进程管理（找模型、启动、健康检查、kill）
│  ├─ Pet.cs               主窗口：字段、构造、Tick、鼠标输入
│  ├─ Pet.Chat.cs          对话输入条（无边框透明窗、输入框、头顶气泡回话、跟随定位）
│  ├─ Pet.State.cs         状态机与数值（喂饭/看书/摸头/好感/饥饿）
│  ├─ Pet.State.cs         状态机与数值（喂饭/看书/摸头/好感/饥饿）
│  ├─ Pet.Motion.cs        运动（走路、转身、停靠）
│  ├─ Pet.Render.cs        画面（选帧、解码、图片框、影子）
│  ├─ Pet.Particles.cs     粒子（对象池）
│  ├─ Pet.Text.cs          气泡与闲聊
│  ├─ Pet.Ui.cs            界面、托盘、菜单、缩放
│  ├─ Pet.Storage.cs       配置落盘、自启、日志
│  ├─ Pet.Guard.cs         熔断、降级、指标
│  ├─ Settings.cs          配置模型与 ini 读写（不引用 WPF）
│  ├─ Lines.cs             台词池（不引用 WPF）
│  ├─ Desk.cs              少量 Win32（全屏判定、置顶、坐标）
│  ├─ build.bat            一键编译
│  ├─ tests/               单元测试（Tests.cs + run_tests.ps1）
│  └─ installer/           安装包构建（Setup.cs / Uninstall.cs / build_installer.ps1）
├─ assets/
├─ assets/
│  ├─ body_v1/            59 张 640 宽角色帧 + frames.txt 热区表
│  ├─ fonts/              站酷快乐体 + OFL 授权原文
│  ├─ fx/puff.png         云泡、热气的软光斑
│  ├─ ui/dialog_panel.png 蕾丝输入条背景（962×440 原图直出，程序里缩放到 260×119）
│  └─ tray.ico            窗口 / 托盘图标
├─ models/                 本地模型（不进仓库/安装包，用户自备）
├─ runtime/llama/          llama.cpp b12919 运行时（同上）
├─ docs/                   架构说明、性能优化报告、开发与测试指南、预览图
├─ 使用说明.txt             面向使用者的功能说明
└─ 小小桌宠.exe             编译产物
```

## 文档

- `docs\开发与测试指南.md`：编译、测试、日志与指标、加动作/台词的步骤、踩过的坑。
- `docs\架构说明.md`：文件职责、业务规则单一来源、并发模型、缓存、写盘策略。
- `docs\性能优化报告.md`：性能/资源/稳定性/业务逻辑/前端体验/可维护性六轮的报告与实测数据。
