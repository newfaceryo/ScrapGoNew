# ScrapGo

双人同步暗选的队伍对战项目。双方各排六格行动，以红、绿、蓝三色相克决定出手顺序。战斗核心由服务器、客户端和回放工具共享。好友直连模式无需独立的战斗服务器。

**当前阶段为工程骨架与可执行的规则验证。** 已支持普通牌重复弱化标记、宝具双格与追加释放、三连追击、房间裁决和本机双进程直连。还没有可玩的场景、完整的属性与技能系统、正式匹配服务或跨设备客户端。

## 先看哪里

| 要了解的内容 | 入口 |
| --- | --- |
| 玩法、模块边界和关键决策 | [游戏与架构设计](Docs/Design.md) |
| 比色、出手、宝具、追击和效果顺序 | [战斗规则](Docs/Battle.md) |
| 服务器、P2P、暗选公平与掉线 | [联机与回放](Docs/Network.md) |
| 技能复用、配置和原创资产 | [内容管线](Content/README.md) |
| 旧项目路径、数据统计和实录 | [迁移依据](Docs/Legacy.md) |
| 测试范围与接下来的验收条件 | [实施计划](Docs/Roadmap.md) |

## 构建和验证

打开 [ScrapGo.sln](ScrapGo.sln) 开发共享逻辑。需要能够构建 .NET 8 与 .NET Standard 2.1 的 SDK 和本地目标包。验证脚本另需 Python 3.10 或更高版本。当前没有第三方 NuGet 或 Python 依赖。本机验证使用 .NET SDK 9.0.301。

在工程根目录运行以下命令。第二条会自动构建，并运行规则、三进程房间和双进程直连检查。

```powershell
dotnet build ScrapGo.sln -c Release -m:1
python -B Tests/verify.py
```

验证器仅监听本机回环地址。Windows 下自动查找 Unity 和团结自带的 Mono，也可以通过环境变量 `UNITY_MONO` 与 `TUANJIE_MONO` 指定对应的 mono.exe。缺少某个运行时时脚本输出 SKIP，并用 .NET 代替该端。被跳过的平台不能视为已通过。

只运行命令行规则检查时，先完成构建，再执行以下命令。

```powershell
dotnet Artifacts/bin/ScrapGo.Probe/Release/net8.0/ScrapGo.Probe.dll test
```

## 打开团结客户端

用团结 2022.3.62t2 打开 [Client](Client/) 子目录。导入结束后执行菜单 **ScrapGo → Verify shared core**。成功时控制台显示 `SCRAPGO_EDITOR_CHECK_OK`，并列出八次行动。客户端现在是供后续开发的空工程，点击播放不会进入对战。

[客户端包清单](Client/Packages/manifest.json) 通过相对路径引用战斗和协议包。移动工程时请保留整个仓库的目录关系。直接编辑 Runtime 下的源文件即可，避免另行向 Assets 复制 DLL。

## 代码地图

| 目录 | 当前职责 |
| --- | --- |
| [Battle/Core](Battle/Core/) | 共享规则、手牌和六格调度。 |
| [Network/Protocol](Network/Protocol/) | 两种对局流程、承诺与揭晓、记录摘要、传输接口。 |
| [Server/Rooms](Server/Rooms/) | 双人房间裁决库。当前由命令行验证程序托管。 |
| [Client](Client/) | 团结工程和编辑器检查入口。 |
| [Tools/Probe](Tools/Probe/) | 主机、客户端、直连双方的进程入口与测试用 TCP 通道。 |
| [Tests](Tests/) | 匿名历史样例、规则断言和多进程验证。 |
| [Content](Content/) | 配置、技能和资产的设计约定。 |
| [Docs](Docs/) | 设计决策、历史证据和验收条件。 |

## 仓库状态

这是独立的新工程。运行不依赖旧项目目录或联网数据服务。按开源方向组织，最终发布许可及第三方声明尚待确定。当前未包含外部战斗引擎、角色素材或私人战斗日志。
