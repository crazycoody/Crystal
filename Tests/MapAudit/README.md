# Jev v111 地图审计

在 Crystal 仓库根目录使用 .NET 8 和受信任的本地 Jev v111 数据运行。下面的构建目录与 MacWorld、客户端和正式服务端隔离。

```sh
mkdir -p Build
dotnet build Tests/MapAudit -c Release --artifacts-path Tests/MapAudit/obj/artifacts
dotnet Tests/MapAudit/obj/artifacts/bin/MapAudit/release/MapAudit.dll ../Crystal.Database/Jev --json \
  > Build/map-audit.json 2> Build/map-audit-routes.txt
grep '^LIB ' Build/map-audit-routes.txt > Build/map-libraries.txt
```

省略 `--json` 和重定向可直接查看文本报告。读取失败、出现不唯一的文件名、双端尺寸或通行性不一致时返回非零。原数据里的坏坐标、缺失目标索引和大小写差异保留在报告中。

程序复制 Server.MirDB 到临时目录，用原服 Envir.LoadDB 读取记录和 NPC。每次仅将一张地图交给原服 Map.Load 和客户端 MapReader。后者关闭空白地图回退。只加载地形，不启动服务器、运行脚本或生成怪物。每张图只为连通分析保留每格一位的通行标记。审计范围为数据库引用的地图及 Maps 顶层文件名，不包含 Unused 子目录。

## 基准结果

| 检查项 | Jev v111 |
| --- | --- |
| 数据库地图 | 463 张均可读取，63 个文件名有大小写差别 |
| Maps 顶层 | 496 个地图文件，33 个未被引用 |
| 地图格式 | 类型 1 共 456 张，类型 5 共 5 张，类型 100 共 2 张 |
| 小地图预览 | 294 张有对应 BMP，169 张未设置 ID |
| 双端通行 | 22,182,917 格，6,898,001 格可走，0 格判定不同 |
| 移动链接 | 1,999 条，1,916 条起终点均可走 |
| 触发格 | 1,906 条有效链接无需附加条件，共 1,887 个不同的触发格 |
| 起点问题 | 33 条阻挡，11 条越界 |
| 终点问题 | 30 条阻挡，13 条越界，2 条指向缺失的地图索引 388 |
| 静态步行 | 从村口可到 262 张地图，其中 219 张存在返回村口的步行路线 |

JSON 数组中的 Index 是地图数据库索引，FileName 是数据库名，File 是实际文件名。Tiles 中的 Back、Middle 和 Front 按原客户端图层索引、图片掩码和背景偶数格统计可绘制位置。LibraryReferences 按库号统计三层图块的位置数。文本报告的 LIB 行通过客户端共用的 MapLibraryPaths 输出库名、引用地图数和位置数。当前 Jev 数据引用 46 个库，包含 407 张地图共用的 WemadeMir2/Tiles.Lib。此清单不含角色、UI 和技能特效，也未校验安装目录里的实际素材。Links 保留数据顺序和所有原始条件。From 与 To 记录端点状态，door 表示可能要开门。Automatic 只标记同格中第一条双端静态可走、无额外条件的记录。ShowOnBigMap 仅控制标记显示。

WalkFromVillage 从 0.map 的 (288,616) 出发，WalkFromTransport 合并 Gilbert 六处落点的可达范围。RoundTripVillage 要求同一落点既能从村口到达又能走回村口。计算采用八方向移动，不能把触发格当普通道路穿过。落在另一触发格时需要重新迈步才会触发。模型假定门可打开，忽略动态占位，不包含脚本传送、回城卷、行会、挖洞或 NPC ENTERMAP 条件。静态不可返回的地图可能另有回程方式。

## 步行复验

文本报告末尾及 Tiles.Routes 给出逐步方向，N 向上，E 向右，星号表示门格。示例路线会绕开登记的 NPC、测试村口三个 Quartz 及其他移动触发格，现场还需留意活动怪物。测试服和客户端必须同时加载路线两端的文件。

- 从 0.map (288,616) 右上 2 步、右下 2 步、向右 2 步、右下 7 步、右上 1 步，踩到 (302,622)。进入 0141.map 杂货店 (2,11)，往下 1 步返回 0.map (301,623)。两端都没有大地图标记。
- 从 2.map (500,485) 走至 (504,498)，最后一格需要开门。到 0117.map (10,16) 后向下 1 步返回 2.map (505,498)。
- 从 3.map (361,342) 走至 (305,324)，进入石墓入口 D710 (28,21)，左下 1 步返回 3.map (304,325)。实际文件名为 d710.map。

## 用本地补丁清单复核图层

先准备本地清单 `Build/patch-files.tsv`。审计只读其中以 `FILE` 开头的四列记录，按顺序使用标记、解压字节数、传输字节数和相对路径。首行网址不触发下载。以下命令从 Crystal 仓库根目录运行，构建产物、报告和 Jev 分开存放。

```sh
mkdir -p Build/map-coverage
dotnet build Tests/MapAudit -c Release --artifacts-path /private/tmp/crystal-map-coverage -p:NuGetAudit=false
audit=/private/tmp/crystal-map-coverage/bin/MapAudit/release/MapAudit.dll
dotnet "$audit" ../Crystal.Database/Jev --json \
  --patch-files Build/patch-files.tsv --coverage-dir Build/map-coverage \
  --legacy-maps ../Crystal.Database/cjlaaa/Maps \
  > Build/map-coverage/audit.json 2> Build/map-coverage/audit.log
```

`--patch-files` 启用对比，`--coverage-dir` 默认为 `Build/map-coverage`，同名报告会被覆盖。`--legacy-maps` 指向可选的旧版地图目录。省略时仍报告所有缺失位置，旧图证据计数为零。缺项会写入报告，原有地图读取与通行判定的退出码规则不变。清单文件无法读取、没有 FILE 记录或路径重复时会报错退出。

| 报告 | 含义 |
| --- | --- |
| [summary.json](../../Build/map-coverage/summary.json) | 清单 SHA-256、地图与库的覆盖数、缺失引用总数、旧图匹配与未证实数 |
| [maps.tsv](../../Build/map-coverage/maps.tsv) | 每张登记地图的索引、标题、实际文件名、格式、解压字节数、清单对应路径和匹配状态 |
| [libraries.tsv](../../Build/map-coverage/libraries.tsv) | 客户端库号和路径、清单原路径、涉及的地图数、原始引用量 |
| [missing.tsv](../../Build/map-coverage/missing.tsv) | 每一处缺库引用的地图、格坐标、图层、库号、图像值、基础帧号、可行走性与旧图证据 |

路径统一为正斜线并忽略大小写。地图只对比 `Map/` 下的同名文件和解压长度，库只对比 `Data/` 下的完整路径。清单不含逐帧目录，无法确认对应文件内容、素材完整性或每一帧能否解码。帧号从 0 开始，沿用原审计的三层静态引用统计。背景和前景先去掉阻挡位再减 1，中景直接减 1。不展开动画或门状态的附加偏移。类型 100 的 `LibraryOffset` 是库号在文件中的零基字节偏移，`CellHex` 为该格的完整 26 字节。

### 核对旧格式的 FF

本次 Jev v111 和本地清单的 463 张地图名称及长度一致。46 个引用库中 45 个列入清单。8,178,410 个原始引用中 34 个指向清单缺少的 `Data/Map/WemadeMir3/snow/Object1c.Lib`，涉及 20 个不同基础帧。比奇 `0.map` 占 16 处，蛇谷 `2.map` 占 18 处，均是 x=0 的阻挡格前景。两图另有 18 个库号 257、图像值掩码后为 0 的格，按原计数规则不绘制。

以比奇 (0,10) 为例，类型 100 的格起点是 `8 + (x × 高度 + y) × 26`。前景库号在格内偏移 10，文件偏移 278 的 `01 01` 按小端读为 257。前景图像值 8 对应基础帧 7。旧类型 1 同格库号在文件偏移 `54 + (x × 高度 + y) × 15 + 12 = 216`，值为 `FF`。原客户端提交 `6619878d` 的 `Client/MirObjects/MapCode.cs` 第 301–311 行将该字节加 2 后，把大于等于 255 的结果归为 -1。第 645 行对类型 100 直接读取 16 位库号。当前代码见 [MapReader.cs](../../Client/MirObjects/MapReader.cs)。原版 `Client/MirGraphics/MLibrary.cs` 第 151、166 行将 `212 + 3 × 15` 映射到雪地 Object1c，当前映射见 [MapLibraryPaths.cs](../../Client/MirGraphics/MapLibraryPaths.cs)。

本次 34 处都与 `cjlaaa/Maps` 中对应的旧格式 FF 一致，有力支持旧图转存时保留了加 2 后的数值。仅在同名参考图唯一、格式及尺寸符合、同格旧字节为 FF、旧客户端解码为 -1，且前景图像、背景与中景索引和图像、门、前景动画以及光照字段均相同时，才标记为 `legacy-ff-match`。这项证据限于已比对的位置。不同版本或其他地图仍可合法使用库 257。报告始终保留原始缺失计数，不改地图和渲染规则。

下列两次运行可复核证据不足时的结果。当前数据仅用 Jev 的 `Unused/0.map` 时确认 16 处，余下 18 处未证实。省略旧图时 34 处全部未证实。

```sh
dotnet "$audit" ../Crystal.Database/Jev --patch-files Build/patch-files.tsv \
  --legacy-maps ../Crystal.Database/Jev/Maps/Unused --coverage-dir Build/map-coverage/partial-reference
dotnet "$audit" ../Crystal.Database/Jev --patch-files Build/patch-files.tsv \
  --coverage-dir Build/map-coverage/without-reference
```
