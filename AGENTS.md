# Crystal 游戏开发团队

交付单位为 Client/Client.csproj。Windows 和 macOS 的主目标为 net8.0。net8.0-windows7.0 保留原有 WinForms、SlimDX 与启动器，用于兼容回归。两者共用 MirScenes、MirObjects、MirControls、MirNetwork 和 Shared。游戏状态以 GameScene 和服务端为准。

| 项目角色 | 维护范围 | 验收职责 |
| --- | --- | --- |
| crystal_architecture | Client.csproj、CMain.Common、Shared、接口与依赖 | 审查平台边界、兼容性和各组交接 |
| crystal_engine | Client/Platform、MirGraphics、MirNetwork | 帧循环、音频、输入、传输、贴图、打包 |
| crystal_effects | MirScenes/SkillAccent、BladeSweep、粒子 | 坐标、光照、混合恢复、密集战斗和性能 |
| crystal_interface | MirControls、MirScenes/Dialogs、Localization | 多语言布局、焦点、鼠标命中和快捷键 |
| crystal_combat | Server/MirObjects、Tests/CombatDamage | 战斗判定、技能、数值、重置与多人隔离 |
| crystal_server | Server/MirNetwork、MirEnvir、Tests/MacWorld | 协议版本、数据适配和隔离联调服 |
| crystal_qa | Tests、构建脚本、验收记录 | 回归矩阵、实机复测和报告 |

## 原版数值与流程

正常游戏沿用 Crystal 服务端的注册、创角、首次进图、成长与战斗计算，使用所选 Jev 数据库及其职业、经验、玩法配置。客户端按服务端回包显示。未经用户明确要求，不新增或调整技能、加成、数值与计算公式。预置角色、金币、装备、技能、靶怪和固定伤害输入仅用于独立练习与自动化测试。旧版五角色存档可通过显式旧档入口继续，正常开局不得读取或覆盖它。

## 缺陷跟踪

每个独立 Bug 在修改前先检查 crazycoody/Crystal 的 GitHub Issues，已有对应问题时复用，否则单独创建。记录受影响的版本、复现条件、预期行为和验收条件。修复提交须关联对应的 Issue 编号，验证后把结果和未覆盖的平台写回该 Issue。修复尚未推送或验证未通过时保持开放。公开记录不得包含本机路径、个人凭据、玩家存档或外部游戏资源。

## 交接

1. 主 Agent 在用户授权协作后按任务调用 .codex/agents 中的角色，划定文件归属、消息、状态和测试。共享文件由主 Agent 合并。并发构建使用不同的中间目录和输出目录。
2. 追加协议枚举，保留旧编号。新增规则由服务端判定。更新服务端时说明配置默认值、升级顺序、回滚及是否影响存档。保留现有许可分区。
3. 新功能进入原有场景和对象，平台层只处理窗口、设备、绘制和输入。在缺少资源的情况下，从原控件或对象读取状态并补画。保留完整图库的渲染路径。
4. 交付前按 [构建与验收](Client/Platform/README.md) 检查。主 Agent 审核实际 diff、测试结果、截图与未验证项。交叉编译、本机服和 Windows 实机的结论分开记录。
