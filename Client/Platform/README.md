# 从 Client 构建 Windows 与 macOS 客户端

[Client.csproj](../Client.csproj) 的 net8.0 目标在两端使用 Avalonia 窗口、原有 CMain 事件循环和 SkiaSharp 渲染。项目还保留 net8.0-windows7.0 目标供原版启动器和 DirectX 回归。

## Apple Silicon 本机试玩

准备 .NET 8 SDK 和同级目录 Crystal.Database/Jev。在 Crystal 仓库根目录运行以下命令。

```sh
Client/Platform/build-mac.sh
open Build/Crystal.app
```

应用为本机自包含构建，使用 ad hoc 签名，未做公证。桌面模式启动时若没有活动显示器，会等待最多约五秒。仍无活动显示器时，程序会在启动本机服前退出，终端提示 MAC_DISPLAY_UNAVAILABLE。请唤醒显示器并解锁 Mac 后重新打开应用。图库检查和显式离屏验收不需要活动显示器。

双击运行时，若无外部服配置且找不到 Jev，图库就绪后会显示「本机世界」。点击「浏览…」选择 Crystal.Database 或其中的 Jev，再点「继续」。Jev 内应有 Server.MirDB、Configs、Maps 和 Envir。本机服确认能打开世界后记住目录。如需从命令行临时指定位置，可运行以下命令。

```sh
Build/Crystal.app/Contents/MacOS/Client --local --database /path/to/Crystal.Database/Jev
```

正常启动先抽检界面、选角、地砖、人物、怪物和 NPC 图库。缺少必要图库时先打开资源窗口，暂不启动本机服。选择已有客户端后点「载入图库并启动」，或选择自己有权使用的补丁包。通过检查后继续启动。程序包不含外部图库。

本机模式按顺序使用 `--database`、`CRYSTAL_DATABASE`、当前配置目录的 `database.txt`，最后从工作目录和程序所在目录向上查找 Crystal.Database/Jev。若已记住的位置失效，会提示重新选择。可在本机选角页按 F6，点击「选择本机数据库…」更改下次启动的目录，也可以使用 `--choose-database` 在启动时重新选择。选角时更改目录只做结构检查。更换目录前请确认数据库与存档匹配。

首次运行无常规配置时，默认启动隔离的 [MacWorld 本机服](../../Tests/MacWorld/README.md)。本机服按需加载 Jev 地图。首次请先注册本机账号，登录后点「创建角色」，选择职业、性别并输入角色名，再点「进入游戏」。请使用仅用于本机的密码。原服重启会跳过第一个账号之后尚无角色的账号，注册后请先创建角色再退出。原服在角色首次进图时分配出生点、等级和初始物品，按职业计算血蓝。物品进入背包，由玩家自行穿戴。职业开放范围由 Jev 的 Configs/Setup.ini 决定。当前 Jev 开放战士、法师和道士。客户端和服务端分别运行，保留服务器版本校验。本机模式优先使用 Jev 的地图数据以匹配服务端碰撞，地砖、人物、怪物和 NPC 的图像从客户端 .Lib 加载。启动抽检不能保证每张地图和每个动作的帧都齐全。

- 本机选角页按 F7 打开「画面设置」。游戏内按 O 或 F12，再点选项面板底部的「画面设置」。Mac 上可配合 Fn 使用功能键。全屏、帧率上限、技能特效、等级光效、伤害数字和目标高亮保存后立即生效。可选择 30、60、90、100 或 120 FPS，实际帧率取决于设备和场景。
- 开启「伤害数字」后，同一目标的连续命中分行显示。回复显示浅绿色加号，玩家受伤显示红色，其他目标受伤显示白色。暴击和未命中保留独立文字。数值取自服务端的 Hit 消息，每个目标同时最多显示 10 条提示。
- 要单独查看原版技能动画，在「画面设置」保留「技能特效」并取消「增强光效」，然后保存。增强光效默认开启，控制半月刀光、双击斩痕、火球、治疗和弓箭的附加粒子，以及缺少复活动画时的补充光效。原版图库中的复活动画照常播放。关闭「技能特效」时会暂时禁用增强选项并记住选择。开关只影响画面。
- 分辨率在下次进入世界时生效。选角界面固定为 1024×768，游戏画面支持 1024×768、1280×800、1366×768、1920×1080，按窗口大小等比例缩放。本机服支持全部四档。外部服限制只影响本次登录。偏好保存在对应模式的 Mir2Config.ini，保留已有登录、网络和启动器字段。
- 在本机模式下，按 Option + X（Windows 用 Alt + X）并确认可切换角色。战斗冷却期间仍需等待。服务端确认登出后返回当前账号的角色列表。切换角色不会重启本机服。同账号保留仓库缓存，英雄列表按角色重新获取。外部服继续使用账号内的角色列表。
- 左键按住地面行走，右键跑动。点击怪物攻击。点击空地取消锁定。
- C 或 F10 打开装备、属性和状态页。S 或 F11 打开技能页，点击技能可以改绑快捷键。Mac 的功能键设置可能需要同时按住 Fn。
- 在聊天记录、地图列表和快捷键面板上可用触控板双指滚动。连续的小幅输入会累积到整格，切换控件、反向滚动或窗口失焦后重新累计。
- Mac 上的 Command 组合键留给系统和原生输入框，不会录入快捷键面板。游戏中的 Ctrl 组合使用 Control 键。
- 拖动面板时切换到其他应用，客户端会结束这次拖动，回到游戏后需要重新按下鼠标。切换窗口前的点击不会和返回后的点击组成双击。
- U 打开「快捷键设置」。点击「当前按键」后按下新组合键，Esc 取消修改，Delete 清除绑定。Mac 笔记本可用 Fn + Delete 清除。严格匹配要求修饰键完全一致，关闭后可同时按其他修饰键。按键冲突会标红，默认 Tab 同时拾取和显示掉落物。改动即时写入当前配置目录的 KeyBinds.ini，保存失败会恢复原绑定。
- 在「战斗」分组为「按住以启用目标技能锁定」分配一个键。按住它再施法，锁定标志随本次施法发送。服务端决定哪些技能生效，例如火墙。默认未绑定。若使用 Ctrl 组合键，请注意第二技能栏默认占用 Ctrl + F1–F8。
- 在「技能快捷栏」分组可以将 F1–F8 换成常用按键。U 改的是本机键盘布局，适用于同一配置目录中的所有角色。S 技能页改的是当前角色的技能槽位，随角色存档保存。
- I 或 F9 打开背包，悬停查看恢复效果、耐久和快捷键。双击或右键使用物品，也可在角色栏卸下装备。锁定标记表示正在等候服务端确认。数字键或小键盘 1–6 使用快捷栏里的物品，消耗量以服务器确认为准。B 打开大地图，M 保留坐骑原键位，Enter 聊天。Alt + Enter 切换全屏。
- 按 `/` 开始私聊，输入角色名、空格和消息。再次按 `/` 可以沿用上次私聊对象。点击玩家消息的任意一行可回复，Esc 取消输入。
- 从腰带或背包选中物品，按住 Control 再左击目标背包页签，可将物品移到该页第一个可用空格。连续移动会跳过仍在等候确认的格子。目标页未开启或没有空位时，仍保留当前选择。

### 野外战斗与练习

比奇边界村仓库入口在 (307,627)。按 B 搜索坐标，进入后点击安东尼，选择「打开仓库」。按服务端提示设置或输入独立的仓库密码。左键选择背包或仓库中的物品，再点另一栏的空格。等待确认的格子不计入空位。同账号角色共享仓库，切换角色后按提示重新解锁。扩展页以服务端返回的开放状态和容量为准。

正常本机世界保留 Jev 村落守卫和原始怪物刷新。按住左键行走，左键单击地上物品可沿短路线走到物品所在格，抵达后发起一次拾取请求。途中单击空地可取消，物品消失也会取消。脚下多件物品时可以重复按拾取键（默认 Tab）。服务器负责判定归属、容量和同格顺序。按 I 检查背包。角色栏金色进度条显示升级进度，详细数值可在角色状态页查看。

要使用固定靶，可执行以下命令。在 Windows 包中给 Client/Client.exe 加同样的参数。练习模式默认不读写正常角色存档。

```sh
Build/Crystal.app/Contents/MacOS/Client --training --database ../Crystal.Database/Jev
```

### 角色存档

本机世界每 15 秒自动保存，正常退出时还会保存一次。关闭窗口后会等待服务端写入结束。保留位置、物品、装备、金币、经验、技能按键和任务进度。公会、商店回购库存等独立世界文件仍为临时数据。普通账号服继续使用原有服务端存档。

- macOS 存档目录为 `~/Library/Application Support/Crystal/Local/Saves/Jev-Accounts`。
- Windows 存档目录为 `%LOCALAPPDATA%\Crystal\Local\Saves\Jev-Accounts`。
- 备份时请关闭游戏，复制整个 `Crystal/Local` 目录，以保留客户端的任务追踪和键位设置。进度放在 `Server.MirADB` 中，旁边的 `save.json` 记录版本与完整性信息。数据发生变化后保留前一份 `Server.MirADB.bak`。不要将这些文件放进数据库仓库。
- 每个存档同时只能由一个本机服使用。若提示数据库或地图不符，请检查原始 Jev 数据库、六张基础地图（0、1、2、3、4、11），以及存档中各角色当前所在和绑定回城的其他地图。若提示损坏，先备份，再按[恢复步骤](../../Tests/MacWorld/README.md#本机角色存档)处理。游戏不会自动覆盖损坏的存档。
- 使用 `--temporary` 可在临时账号服注册和创角，退出后清除。旧版五名角色仍在同级的 `Jev` 目录，使用 `--legacy` 或 `--class Warrior` 等参数继续旧存档。没有旧档时不会创建预设角色。训练和验收使用独立数据。

### 在边界村试玩

出生点由服务器从带有起始标记的安全区中选取。下面以比奇省 (288,616) 为例。按 H 打开帮助。按 B 可在当前地图上搜索人物，例如输入「简」或「鲁本」，右侧会显示坐标。输入「传送员」后反复搜索可以切换匹配的人物。地图和 NPC 位置见[本机服说明](../../Tests/MacWorld/README.md)。

- 在 (284,606) 找助手简（Jane），点「任务」接取「助手的委托」。I 打开背包，切换「任务」查看 5 片食人花叶。Q 查看日志，左键看详情，右键切换追踪。找 (294,619) 的工匠朱迪（Jude）交付，获得 10 点经验和 1 瓶小瓶金创药。
- 在 (288,608) 找杂货商鲁本（Ruben），点「查看商店」，选择小瓶魔法药、点击购买、选择规格，再确认数量。左键选中背包或快捷栏的物品，放进出售栏，确认后卖出整组。开启「连续确认」后，放入即成交。
- 在 (287,615) 找传送员吉尔伯特（Gilbert）选择目的地，每次 2,000 金币。到毒蛇山谷后，找 (499,484) 的钱德勒（Chandler）回边界村。沃玛营地没有回程传送员，需步行前往东南出口 (559,559)。

### 步行进入杂货铺

按 B 打开大地图，点击当前地图上的位置，或输入坐标后点「搜索」即可自动寻路。选中人物后点「步行前往」可走到附近。换图后要重新选择目的地。

1. 从边界村 (288,616) 出发，搜索 `302,622`。走到门口会进入杂货铺 `0141.map`，落在 (2,11)。这扇门没有大地图标记。
2. 在店内按 B 查看根据当前地形绘制的平面图。可在这里正常退出，下次使用同一角色继续探索。
3. 从入口往下走一格，或搜索 `2,12`，回到比奇省 (301,623)。

本机服按需打开 Jev v111 的 463 张地图，已打开的地图会占用内存直到服务端退出。游戏运行期间请保持 Jev 目录可用。[静态地图审计](../../Tests/MapAudit/README.md)显示，从村口可步行抵达 262 张地图，其中 219 张有步行回程。实际路线还受门、怪物和其他角色影响，传送和回城卷另计。

### 练习模式的预设技能

下表以 `--training` 模式的木桩为例。正常进入本机世界时选择野外怪物作为攻击目标。

| 职业 | 角色 | 默认 F1 操作 | 可选启动参数 |
| --- | --- | --- | --- |
| 战士 | Aster | 开启半月弯刀，点击相邻木桩 | `--class Warrior` |
| 法师 | Ember | 指向远处木桩，释放火球 | `--class Wizard` |
| 道士 | Sage | 指向自己，施放治愈术 | `--class Taoist` |
| 刺客 | Shade | 开启双斩，再点击相邻木桩 | `--class Assassin` |
| 弓箭手 | Rowan | 装备弓，指向远处木桩直射 | `--class Archer` |

练习时使用 `--training --class Warrior` 等组合直接选角。正常新账号通过原版流程获取技能。外部服务器使用原版账号和角色列表，`--server` 与本机专用的 `--local`、`--class`、`--verify` 互斥。技能伤害、生命和魔法消耗由服务器判定。

## Windows x64

解压自包含包后，保留 Client 和 Helpers 的相对位置，运行 Client/Client.exe。包内不含数据库。双击后可在「本机世界」选择本机 Jev 路径。从源码构建可在 Windows PowerShell 中执行以下命令。主目标使用和 macOS 相同的 net8.0 代码。旧目标仍依赖 .NET 8 Desktop Runtime 和原版 Windows 图形组件。

```powershell
./Client/Platform/build-windows.ps1
./Build/Crystal-win-x64/Client/Client.exe --local --database ../Crystal.Database/Jev
dotnet build Client/Client.csproj -c Release -f net8.0-windows7.0 -r win-x64 --no-self-contained
```

## 已有测试服与素材

[LOMCN 构建说明的第 5 步](https://www.lomcn.net/wiki/index.php/Getting_Started)介绍了旧 Windows 启动器首次运行时的资源更新。编译仅生成程序。Jev 的 Maps 保存地形和碰撞信息，Envir/Previews 是预览图。两者都不能代替 Data 里的 .Lib 图库。跨平台客户端可从选角页按 F6 或点击左上角「资源管理」。普通启动不会自动请求公共补丁站。

- 可在「本地资源」中选择安装目录或 Data 文件夹，点击「检查图库」。从游戏中打开资源管理时可用「记住目录」，下次启动仍须通过抽检。原文件保持只读。
- 资源窗口默认显示 [MirFiles 补丁目录](https://mirfiles.com/resources/mir2/crystal/patch/)。可改为已授权的本地补丁目录、HTTPS 目录、PList.gz 地址或原版 Mir2Test.ini。选择配置文件只预览地址，仅读取 Launcher 段的 Enabled、Host、PatchFile 和 NeedLogin。原版 http://mirfiles.com/mir2/cmir/patch/ 和 .co.uk 旧默认值会映射到上述 HTTPS 目录。其他 HTTP 仅限本机回环测试。暂不支持需要登录或跳转的站点。
- 「检查清单」只读取 PList.gz，显示 .Lib、.map、常用图库数量及文件大小，不下载资源，也不改默认目录。「开始更新」或「更新并启动」才安装文件。原版 Client/Program.cs 启动 Forms/AMain.cs 后读取同一格式的二进制清单。清单可直接由 BinaryReader 读取，资源项按清单中的长度判断是否需要 GZip 解包。
- 更新会检查清单、长度和抽样图像，解析 .map，只安装 Data 下的 .Lib 和 Map 或 Maps 下的 .map。不会替换程序、配置或下载音频。数据由原发布工具提供，清单本身没有发布者签名，请自行确认来源。
- 从启动窗口更新会在检查通过后自动进入游戏。从游戏内更换资源需要重启。「恢复自动查找」仅清除选择。要回退，可在「本地资源」中重新选中以前的 pack 目录。缓存位于 macOS 的 `~/Library/Application Support/Crystal/AssetStore/` 或 Windows 的 `%LOCALAPPDATA%/Crystal/AssetStore/`。未变的文件按原始清单和本地 SHA-256 核对，内容没有变化时复用上次版本。存在变化时以独立目录安装，需留出完整新版所需空间。旧版本保留。失败和取消不会切换目录。启动窗口显示默认补丁源的缓存文件数。中断后重新更新同一个源，会重新验证 .pending-* 缓存中已完成文件的大小和 SHA-256。未传完的单个文件从头下载。退出更新程序后可删除这些临时目录以释放空间。

正常游戏使用图库中的地砖和角色帧。个别帧缺失或损坏时，该帧可能不可见，不会用临时绘制的地形或角色替换，也不会为替代角色生成鼠标命中区域。静态地图引用可以用 [MapAudit](../../Tests/MapAudit/README.md) 结合清单和可选旧地图核对。

使用 `--check-world-assets` 可在不启动游戏时执行同一项检查。它抽检 Prguse、Title、ChrSel 和第一组地砖，并要求 CArmour、Monster、NPC 三个目录各至少有一个数字命名且能读取样本的图库。成功返回 0，缺失时列出原因并返回 2。另有 `--check-assets` 可扫描整个 Data 目录并核对 12 个常用库是否齐全。

也可以不启动本机游戏服，单独打开资源窗口或在命令行更新。将路径换成本机授权补丁源。更新命令完成后退出，成功输出 ASSET_READY 和安装路径。加 `--asset-store <独立缓存目录>` 可以隔离偏好和缓存，后续运行时需使用同一参数。

```sh
Build/Crystal.app/Contents/MacOS/Client --manage-assets
Build/Crystal.app/Contents/MacOS/Client --check-patch
Build/Crystal.app/Contents/MacOS/Client --check-patch "/Volumes/Games/Crystal/Mir2Test.ini" --list-files
Build/Crystal.app/Contents/MacOS/Client --update-assets "/Volumes/Games/Crystal/Mir2Test.ini"
```

--check-patch 可省略来源，默认读取资源窗口显示的 MirFiles 清单。加 --list-files 列出筛选后的路径、解包和传输字节数。清单中的文件名匹配不能证明图片可解码。

已有合法客户端时，`--assets` 可指向安装目录或其中的 Data 目录。依次使用命令行路径、CRYSTAL_ASSETS、已保存目录、自动查找。也可以在 macOS 把 Data 放在 `~/Library/Application Support/Crystal/Assets/` 或 Crystal.app 旁边，在 Windows 放在 Client.exe 旁边。仓库 Build 下的 Mac 包也会检查 Build/Client/Release 和 Debug。自动查找只选择能找到至少一个核心库的目录。验收时默认禁用自动查找，仍可显式指定资源。

```sh
Build/Crystal.app/Contents/MacOS/Client --check-assets --assets "/Volumes/Games/Crystal/Data"
```

检查只读且不启动游戏。它先核对 12 个常用库的文件名，再递归检查 Data 下每个图库的库头、索引及首个非空帧的解压、尺寸和遮罩。v2、v3 图库允许编辑器写出的 17 字节空帧。宽高、标志、数据长度均为零时，帧可保留原图和阴影的坐标。跳过时保留原有帧编号。仅由显式空帧组成且结构完整的可选地图图层和数字编号怪物库单列为 EMPTY。启动游戏仍要求至少一份含有效图片的怪物库。必要图库仍需有可解压的图片。找不到目录、缺少常用库或抽检异常返回 2。返回 0 仅表示抽检通过，不能证明所有动画帧或所有角色装备完整。完整地图用库列表可用[地图审计工具](../../Tests/MapAudit/README.md)从本地 Jev 数据统计。

### 外部服务器

外部服可先更新服务端再更新客户端。服务端确认删除时回传实际移除数量，拒绝操作时回传零，切换角色时重新发送英雄列表。旧服务端可能在拒绝删除后回传请求数量，或不重发英雄列表。英雄扩包成功时，服务端在 UseItem 回包末尾附加 4 字节的实际容量，只发一次确认。旧客户端跳过末尾字段，新客户端也能读取旧回包。任一端使用旧版时，英雄容量可能要重新登录才能刷新。其他 UseItem 回包、协议编号、存档格式、默认配置和原有计算保持不变。回退时可恢复之前的程序文件，无需转换存档。

使用 `--server IP:端口` 连接测试服。登录和选角使用原版背景与角色动画，右侧面板复用原控件。Tab 和 Shift + Tab 在输入框间移动，Enter 提交。可使用屏幕键盘修改当前选中的文本。注册、改密和创建角色是否开放由服务器决定。注册和改密提交后，输入框、取消和提交按钮会等到服务器回复后再启用。断线会关闭表单，避免重复提交。角色名可混用汉字、英文字母、数字和下划线，共 3 至 15 个字符。重名和保留名由服务器检查。

进图或换图时，如果服务端发送的玩家坐标超出本地地图范围，客户端会提示地图文件名、尺寸和坐标，并提供返回选角或登录的选项。请核对地图版本后再进入。

通过版本校验后如果网络意外中断，可按 Enter 重新连接，或按 Esc 退出。重新连接会回到登录页，清空之前的账号和密码，等待用户重新输入。角色状态重新由服务端下发。服务器主动断开、版本拒绝仍按原协议提示。初次连接如果连续尝试 20 次仍未建立连接，可以手动重试。

兼容客户端 Map 和 Maps 两种目录名。本机模式直接读取 Jev/Maps，省去复制步骤。配置和截图保存在系统用户数据目录下的 Crystal 文件夹。可以用 CRYSTAL_ASSETS、CRYSTAL_DATABASE 指定默认位置。显式连接其他服务器时清空自动登录字段。本机账号仅用于隔离的本机服。请使用已获授权的本地资源并在服务端允许相应的客户端发布版本。

```sh
Build/Crystal.app/Contents/MacOS/Client --server 127.0.0.1:7000 --assets /path/to/CrystalFiles
```

## 验收

### 独立运行检查

Windows 在仓库根目录运行以下命令，会构建两个目标、执行单元测试、启动五次客户端并验证本地补丁功能。解压后的 Windows 包也能运行同一脚本，路径改为 ./check-windows.ps1，自动跳过源码构建。需要 Python 3.9 以上。

~~~powershell
./Tests/check-windows.ps1 -PortableOnly
~~~

macOS 发布后可单独运行以下 Python 脚本。Windows 把程序路径换成发布包中的 Client/Client.exe。

~~~sh
python3 Tests/check-portable.py --client Build/Crystal.app/Contents/MacOS/Client
python3 Tests/check-patch.py Build/Crystal.app/Contents/MacOS/Client
~~~

check-portable.py 默认离屏运行，加 --desktop 可检查桌面窗口。脚本每次新建临时目录，通过 --verify-session smoke 启动发布包内的回环服，复用测试服生成的 64×64 地图、独立练习角色和测试画面。该地图在验收时固定为白天，不影响正常服。脚本检查技能生效、服务端回包、选角及战斗帧、角色状态和存档隔离。正式账号、Jev 及已安装图库仍需单独验收。

### 常规回归

```sh
Tests/check-client.sh
Tests/check-client.sh --verify ../Crystal.Database/Jev
python3 Tests/check-patch.py Build/Crystal.app/Contents/MacOS/Client
```

未指定资源的 `--verify` 运行使用测试图形。指定局部测试库时需要同时传入 `--verify` 和 `--test-art` 才会启用补绘。此类截图只能验证逻辑和交互，不能证明已安装外部美术。

第一条命令构建两个目标，运行贴图、五职业八方向动作、文本、输入、TCP、战斗、任务与物品回归。第二条再打包并依次启动五次实际 Mac 窗口和临时服。第三条命令需要 Python 3.9 以上，使用合成图库、临时目录和本机回环补丁站，检查清单筛选、原版配置读取、增量更新和故障恢复。不会连接外部服务器。战士日志在 Build/app-verify.log，原始游戏帧在 Build/app-verify。其他四个职业分别写入该目录下的同名日志和子目录。测试通过 CMain 输入事件选择职业、进图、瞄准和施放技能，并检查服务器回包。原生文本框位于画布上层，截图只包含游戏层。

| 角色 | 额外验收项目 |
| --- | --- |
| 战士 | 打开和关闭资源管理窗口、往返移动、连续普通攻击与服务端伤害回包、背包、大地图中文搜索与跨页定位、装备、属性、状态、技能从 F1 改绑到 F4 后再次启用，数字键 1 喝药并确认消耗 |
| 法师 | 商人对话、帮助翻页、商品规格、数量输入、金币和物品变化、整组卖回和解锁 |
| 道士 | 接取任务 1、任务背包、追踪、日志详情、交付、经验和奖励 |
| 弓箭手 | 从村口出发，验证六个目的地的地图文件、坐标、实际扣费及五处回程 |


要验证关闭补绘后的加载流程，运行 `python3 Tests/check-installed-assets.py`，无显示设备时加 `--offscreen`。Windows 包可给 `check-windows.ps1` 加 `-CheckInstalledAssets`。脚本使用 Python 3.9 以上，在独立目录安装合成图库，通过「本机世界」选择 Jev，核对选角、地砖、人物、怪物、NPC 在游戏帧中的像素和服务器确认的刺客双击。第二次启动会验证记住的 Jev 路径。随后由同一进程连续切换五个职业、重登第一名角色，核对连接次数、位置、金币、技能、背包、装备和任务。测试还会通过选角快捷键和游戏内选项切换四档分辨率，核对帧缓冲尺寸、帧率设置与保存结果。切换到法师时先用 Ctrl + PageUp 验证快捷键优先级，并确认未绑定的 PageUp 仍能滚动聊天。随后从 U 键面板将锁定改为 Ctrl + 9，第一技能槽改为 Ctrl + 0。对同一靶子释放两次火球，检查两份序列化请求的锁定标志、服务器确认、重读配置和恢复默认。火球仅用于确认请求传递，不验证移动目标上的范围技能落点。第三次启动使用独立的回环测试服模拟外部服账号流程，检查注册和改密窗口的延迟回复、重复提交、取消、角色名校验、屏幕键盘、手动登录和选角。注册和改密的请求与回复仅在内存里模拟。在注册窗口、创建角色窗口、进入地图后三处中断 TCP，再通过按键或鼠标重新连接，检查编辑器清理、重新登录和进图。脚本不提交注册或改密请求，不使用玩家的安装目录、账号或存档，不验证公网服务或完整游戏美术。

### 用已安装资源验证

以下脚本需要 Python 3.9 以上和已安装的客户端资源。传入实际的安装目录和 Jev 路径。脚本仅连接本机回环服，使用隔离目录，保留日志和测试存档。它检查图库抽样、本机账号注册与创角、首次进图与重登、职业限制、新角色穿脱初始装备、使用初始药品、同账号切换后重启核对物品、仓库存取与跨角色重登、五职业练习、商店买卖、地图传送、四档分辨率、角色切换、快捷键、断线重连和复活重登。Windows 解压包内可直接运行同名脚本，将 --client 指向 Client/Client.exe。

~~~sh
python3 Tests/check-live-assets.py --client Build/Crystal.app/Contents/MacOS/Client \
  --database ../Crystal.Database/Jev --assets "/Volumes/Games/Crystal" --offscreen
~~~

chat 阶段使用隔离的法师账号给自己发中文私聊，核对收发回包和再次按 `/` 时的收件人。随后发送 80 个汉字，检查聊天记录和头顶气泡，点击续行回复并比对角色进度。输入通过 Avalonia 的按键和文本提交事件模拟，未覆盖系统输入法的候选词选择。

背包检查使用独立的道士测试账号。bag 阶段把前两件背包物品移至腰带，随后在同一帧按相反顺序通过页签放回。每笔移动都检查服务端回包、物品唯一编号和格号。return-bag 重启本机服后重新登录，脚本比对两件物品的位置及其余进度。BAG_RESTORE_PASS 表示只有第 6 和第 7 号格的内容互换。

仓库检查接续装备检查生成的测试账号。store 阶段让法师步行到仓库、设置测试密码、存入初始木剑，切回同账号战士后重新解锁并核对物品。withdraw 和 return-withdraw 分别在重启本机服后取回和再次核对木剑的唯一编号与数量。该流程针对仓库密码启用的 Jev 默认配置。

equip 阶段会在初始木剑上按下鼠标和 Control，调用窗口失焦处理，再投递迟到的松开事件。INTERRUPTED_PRESS_PASS 表示物品未被选中、未锁定，且修饰键已清除。接下来双击木剑，等待服务端装备确认并在重启后检查存档。测试没有在操作系统中实际切换应用。

刺客练习通过双击技能检查连续伤害。DOUBLE_SLASH_LABELS_PASS 记录两次命中的显示文本和标签矩形。验收要求文字与两条服务端回包按顺序一致，两个标签都在地图视口内，且彼此不相交。具体伤害由服务端决定。

脚本通过 --verify 和 --metrics-only 禁用自动截图，保留 FRAME 和 SPRITE_CACHE 日志。LIB_DRAW 记录提交给 Skia 的图库相对路径和帧索引，单纯解码、命中检查和被剔除的绘制不计入。脚本要求创角和重登时有地砖与人物样本，战士练习还需有目标怪物样本。普通账号的 LIB_NEARBY 单独记录附近怪物（含守卫）与 NPC 使用的图库，短横线表示未采集到样本。样本不能保证最终画面未被遮挡或全部动画帧完整。省略 --offscreen 可验证桌面窗口。本机服从 Jev/Maps 读取地图，地砖与角色从指定的 Data 读取。外部服优先使用安装目录里的 Map 或 Maps。

跨平台渲染器为解压后的颜色和遮罩位图设置 256 MiB 软预算，帧结束时先释放最近最少使用的纹理，保留当帧用到的所有图片。连续十分钟未使用的图片也会释放。bytes 和 peak 仅统计这些位图，不包含索引、画布、控件、服务端或其他进程内存。运行 Tests/check-client.sh 后可用下列命令单独测试缓存压力。

~~~sh
dotnet Tests/MacAssets/bin/Release/net8.0/MacAssets.dll --stress-cache
~~~

局部图库的实机验收需要 Python 3.9 以上。打包后执行下列命令，Windows 包也可以给 check-windows.ps1 加 -CheckPartialAssets。脚本用临时测试图库运行两次战士流程，核对有效帧的双色地砖、缺失和损坏帧的地形、训练目标命中、移动与关闭对话框后的画面。每次输出在独立的 partial-assets 目录中。

```sh
python3 Tests/check-partial-assets.py
python3 Tests/check-partial-assets.py --offscreen
```

没有活动显示设备时可改用 `Tests/check-client.sh --offscreen ../Crystal.Database/Jev`。它在同一程序内通过 Avalonia.Headless 运行输入和 Skia 绘制，结果单独输出到 Build/offscreen-verify。该模式不验证系统窗口、显示刷新与真实输入设备。

`Tests/check-revive.sh --verify` 或 `Tests/check-revive.sh --offscreen` 让法师被原版怪物击倒，点击「等待救援」，重新选择「回城复活」。核对死亡、换图、复活回包和移动，再用正常服重登比对血蓝和存档。Windows 脚本对应 `-CheckRevive`。有原版图库时弹窗仍使用原版按钮。

打包后可用 `Tests/check-hunt.sh` 或 `Tests/check-hunt.sh --offscreen` 检查弓箭手的狩猎流程。第一次只在独立验收服加入一只 BugBat，并把本次临时副本里的虫壳掉率从 1/30 调整为 1/1。第二次以正常 Jev 规则加载同一测试存档，检查物品唯一标识、经验和位置。Windows 验收脚本的对应选项是 `-CheckHunt`。

打包后执行 `Tests/check-routes.sh` 或 `Tests/check-routes.sh --offscreen`，使用独立存档验证战士进入杂货店、重登后离店，以及弓箭手从土城步行进入石墓并返回。石墓入口离出口仅一格，返回前需要等原服的两秒换图冷却结束。

打包后执行 `Tests/check-saves.sh`，或在无屏幕环境执行 `Tests/check-saves.sh --offscreen`。它在 Build 下新建独立目录，用同一存档先后启动 11 次游戏。前五次分别操作五个角色，再逐一重启，比对选角信息和进图后的服务器状态。道士在第一次登录时接任务，第二次交付，第三次检查奖励。测试会对比背包和装备的物品编号、唯一标识、格子及数量，核对技能、地图、位置、任务追踪及余额。正常玩家存档不参与验收。

Windows 实机可用同一验收入口，脚本检查进程退出码和本次运行新生成的图像。已有 Build/Crystal-win-x64 时可加 `-SkipBuild`。在解压后的 Windows 包目录中运行 `./check-windows.ps1 -Database ../Crystal.Database/Jev` 可直接测试已打包的程序，日志和截图保存到临时目录。加上 `-CheckRoutes` 可检查商店、重登与洞穴往返。加上 `-CheckSaves` 会追加同样的 11 次存档验收。

```powershell
./Tests/check-windows.ps1 -Database ../Crystal.Database/Jev
```

## 代码边界

| 位置 | 职责 |
| --- | --- |
| ../CMain.Common.cs | 键鼠分发、定时、网络轮询、原场景更新和绘制 |
| ../MirNetwork | TCP 收发、版本校验、心跳、重连和 Shared 数据包 |
| ../MirScenes、../MirObjects、../MirControls | 从登录、选角到角色、地图、动作、背包与 UI 生命周期 |
| CMain.cs、Program.cs、LocalWorld.cs | 原生窗口、输入、帧显示、启动和退出 |
| Graphics、Drawing、Input、SoundManager.cs | 设备、材质、字形、文本编辑器和本地音频 |
| FieldArt.cs、Graphics/*Art.cs、Drawing/Entry*.cs | 资源缺失时对原场景和控件补画 |

服务端独立使用 GPL-3.0-only，Client 和 Shared 的许可参见[仓库说明](../../LICENSE)。分发时一并核对[依赖和资源许可](../../THIRD-PARTY-NOTICES.md)。
