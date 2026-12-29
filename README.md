# ScrapGo

两人同时暗选技能和六格行动。红克绿，绿克蓝，蓝克红。宝具占两格，输掉比色仍有机会反击。一方能不能打断对手的释放，取决于先手这一击的结果。

**Windows 联机试玩版**提供两支固定的原创三人队，支持人机练习、同机双开、局域网邀请和整局战报回看。邀请已用两个独立程序在本机验证，真实双机验收待完成。服务器裁决由命令行验证程序托管。暂未提供公网匹配、断线重连、正式角色资产或移动端成品。

**本分支已接入 [Laplace 的部分战斗规则](Docs/Laplace.md)**。11 个主动技能和全部 6 个宝具由原创 Nice 配置生成。OC 在实际释放时确定，状态和特性可改变技能目标、成功率与倍率。服务器、直连双方和本地练习运行相同的 C# 规则。两端请使用同一版客户端，命令行仍可复核 M2 录像。

## 快速试玩

先看[双机试玩与排错说明](Docs/Playtest.md)。构建后的程序位于 `Artifacts/Windows/ScrapGo.exe`。保留同目录的 DLL 和数据文件。编译产物不放在 Git 中。复测后可在仓库根目录运行 `python -B Tools/package_windows.py` 生成 `Artifacts/ScrapGo-Windows-x64-Laplace.zip`。已有同名文件时请用 `--out` 指定新文件名。

1. 进入人机练习。可先点 **推荐排法**，再点 **锁定出牌**。要自己排，点技能后按高亮选目标，接着选满六格。锁定前可撤回、清空或再次点击技能取消。
2. 同一张普通牌最多排两次，第二次基础攻击力为 70%，不暴击、不产星。宝具需要 100% NP，选一次自动占用准备和释放两格。
3. 在六格战报查看双方暗选和实际出手。**详细事件**列出伤害、治疗、触发、资源和未能出手的原因。用 **前一轮** 和 **后一轮** 回看本局已确认的战报。回到最新战报后点 **下一回合** 继续。
4. 本机双人需启动两份客户端。一份点 **同机开房**，另一份点 **加入对局**。两边各自选牌并锁定。测试通道只连接 `127.0.0.1:28732`，不用额外启动战斗服务器。一次只能开一间，断线后请返回练习重新开房。
5. 两台电脑使用同一版游戏，连到同一个可信局域网。房主点 **局域网 → 发起邀请**，选择对应网卡后创建房间。好友点 **局域网 → 加入房间**，输入整行邀请。仅在本机测试时选 `127.0.0.1`。对局不需要外部服务器或公网端口映射。

第一次人机练习点推荐排法，锁定后看第 4 格。砾锋的「振奋」让「破阵斩」从 OC1 提升到 OC2，命中具有特性 2 的响砧，造成 2470 点伤害。点 **详细事件** 可以核对 NP 消耗和 130% 特攻。

从源码运行时，用团结 2022.3.62t2 打开 [Client](Client/) 目录，打开 [Match.unity](Client/Assets/ScrapGo/Match.unity)，点击播放。用菜单 **ScrapGo → Verify shared core** 核对历史样例和整场摘要，**ScrapGo → Build Windows player** 生成 Windows 版。请保留仓库目录关系，本地包通过相对路径引用。

## 复测、录像和内容配置

需要 Python 3.10 以上、.NET 8 运行时及可构建 .NET 8、.NET Standard 2.1 的 SDK 与本地目标包。[global.json](global.json) 优先选择兼容的 .NET 8 SDK，缺少时向更高主版本滚动。仓库只用本地引用，若遇 NU1100，先用 `dotnet --version` 核对所选 SDK 及配套的 .NET 8 目标包。根目录运行以下命令。

```powershell
python -B Tests/verify.py
$probe = 'Artifacts/bin/ScrapGo.Probe/Release/net8.0/ScrapGo.Probe.dll'
dotnet $probe demo Artifacts/first.sgr
dotnet $probe replay Artifacts/first.sgr
dotnet $probe play
```

`demo` 可不带文件名。指定文件时只创建新文件，避免覆盖录像。命令行里也可分别运行 `host` 和 `connect <端口>`。完整检查自动构建、验证规则、运行 .NET 房间和双方直连、比较每轮摘要。找不到某个 Mono 运行时时会输出 SKIP，可使用 `UNITY_MONO` 或 `TUANJIE_MONO` 指定路径。替代运行不算目标平台通过。

编辑 [Laplace.json](Content/Laplace.json) 后运行 `python -B Tools/Content/audit_nice.py --check` 预检，再运行 `python -B Tools/Content/build_rules.py` 和 `python -B Tests/verify.py`。六人共用 18 个主动技能、6 个宝具和 4 个触发子技能。[Pilot.json](Content/Pilot.json) 是 M2 回放基表，修改它会改变旧录像的开局摘要。详见[新增配置示例](Content/README.md)。

`python -B Tests/verify.py --seeds 1024` 比较不同运行环境的 1,024 场完整对局。`dotnet $probe matchups 1024` 交叉交换双方阵容与推荐排法，比较 M2 与当前版本。[验收记录](Docs/Roadmap.md) 给出可复查的数值与局限。日常开发只跑本地数值用例，可选的 [Dart 上游核对](Docs/Laplace.md) 另需固定版本源码。

在已安装团结的 Windows 主机上，关闭本工程的编辑器窗口后运行 `& .\Tests\Windows.ps1`，可重建客户端、检查两种分辨率并自动跑完同机和邀请两种双进程对局。安装位置不同可传入 `-Editor` 指定编辑器。复测解压后的包可传入 `-SkipBuild -PlayerPath '解压目录\ScrapGo.exe'`。界面自检按坐标触发按钮，游戏相机把图片写入程序旁的 `Checks/`。自检只绑定本机回环地址。邀请测试会先输错一次房间号再重试，用 `dotnet $probe seeded-arena <房间号>` 复核双方都用推荐排法时的终局摘要。

## 工程导航

| 入口 | 内容 |
| --- | --- |
| [游戏与架构](Docs/Design.md) · [战斗规则](Docs/Battle.md) | 玩法、状态、出手时序、整数数值和暂定取舍 |
| [技能来源与差异](Docs/Laplace.md) · [内容管线](Content/README.md) | 选择性移植、Atlas Nice 子集、Dart 对照、旧表审计与原创资产 |
| [联机与回放](Docs/Network.md) · [旧版依据](Docs/Legacy.md) | 双人协议、隐私边界、旧版战报 |
| [验收与计划](Docs/Roadmap.md) | 可复核结果和下一步 |
| [共享核心](Battle/Core/Runtime/) · [协议](Network/Protocol/Runtime/) · [房间](Server/Rooms/) | 独立 C# 模块与同一套结算 |
| [客户端](Client/Assets/ScrapGo/) · [命令行](Tools/Probe/) · [测试](Tests/) | 玩家界面、验证器和自动化用例 |

本工程按开源方向组织。当前使用独立实现的 C# 战斗核心，尚未选择正式发布许可证。仓库不收录第三方游戏角色素材、私人对战日志或外部战斗引擎源码。
