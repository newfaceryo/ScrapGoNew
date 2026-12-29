# Laplace 选择性移植

[工程入口](../README.md) · [数值与时序](Battle.md) · [配置入门](../Content/README.md) · [验收记录](Roadmap.md)

## 当前运行的版本

ScrapGo 将选定的 Laplace 行为用 C# 实现，接入自己的六格 PvP。服务器、团结客户端和直连双方都调用 [BattleEngine.Resolve](../Battle/Core/Runtime/BattleEngine.cs)。每一轮的判断以同一份局面、两份指令和固定随机流为输入。运行时无需 Flutter、Dart、Atlas API 或旧版 ScrapDog 工程。

[原创试玩表](../Content/Laplace.json) 通过 Nice 格式覆盖 **11 个主动技能和 6 个宝具，共 35 个效果**。其余 7 个主动技能和 4 个触发子技能继续使用 ScrapGo 原生效果。两张表合成一套规则，每名队员仍有 3 个主动技能和 1 个宝具。没有导入原作角色、技能文本、图标、动画或整套伤害公式。

| 队员 | 由 Nice 表提供的技能 | 宝具与动态效果 |
| --- | --- | --- |
| 砾锋 | 11 振奋、13 封锁 | 14 破阵斩，命中特性 2 时获得额外倍率，降低防御的幅度也随 OC 变化 |
| 澄潮 | 22 蓄势 | 24 潮汐环，已损 HP 越多，群攻倍率越高，之后按最大 HP 治疗全队 |
| 岚叶 | 31 列盾、33 充能 | 34 穿云矢，产星数随 OC 变化，第一个技能冷却缩短 1 轮 |
| 响砧 | 41 坚守、42 虹吸 | 44 震山击，剩余 HP 越多，伤害越高，附带概率眩晕 |
| 赤隼 | 51 鼓舞、52 驱散、53 浴火 | 54 烈羽阵，群攻忽略正防御，缩短指定强化的持续轮数 |
| 晨弦 | 61 协奏 | 64 星弦箭，按 OC 回复 NP，每个符合条件的强化再回复 2% NP |

### 一次实际结算

首次启动人机练习，采用推荐排法。砾锋在规划时有 100% NP，卡片显示 OC1。前置技能「振奋」提供一次 OC+1。第 4 格砾锋释放「破阵斩」，此时使用 OC2，目标响砧具有特性 2，倍率为 130%。角色攻击力 5550 先按 PvP 基础系数得到 555，乘 320% 得 1776，攻防差为 7%，截断后得到 1900，再乘 130% 得 **2470**。战报可回看消费的 NP、实际 OC、特攻与逐次伤害。

若先手抽走 NP 使后手低于 100%，后手取消释放，保留剩余 NP 和一次性 OC 状态。另一方面，规划时不足 100% 的角色仍需等到下一轮才能选宝具。技能无法提前改变已经发给双方的手牌。

## 从数据到共享核心

1. [nice.py](../Tools/Content/nice.py) 读取 Atlas Nice 的函数、目标、等级参数和状态元数据。[build_rules.py](../Tools/Content/build_rules.py) 在构建时校验引用、取值范围、目标和所有可选的 OC 档。
2. [Pilot.g.cs](../Battle/Core/Runtime/Pilot.g.cs) 固定为 M2 基表。[LaplacePilot.g.cs](../Battle/Core/Runtime/LaplacePilot.g.cs) 按本地编号替换指定技能。外部编号可通过 `replace` 映射。禁止替换未知编号、重复覆盖或把技能装到宝具槽。
3. [Rules.cs](../Battle/Core/Runtime/Rules.cs) 冻结效果、状态规则和五档参数。`Power.AtCharge(1..5)` 对各档返回相同的效果顺序和目标类型。普通技能和触发子技能没有独立的 OC。
4. [Effects.cs](../Battle/Core/Runtime/Effects.cs) 保留统一施放、命中、受击、复活、状态消耗及事件顺序。[LaplaceEffects.cs](../Battle/Core/Runtime/LaplaceEffects.cs) 处理特性、叠加、成功率、解除、计数、冷却及资源换算。战斗代码中没有按角色编号判断技能的分支。
5. 含扩展规则的对局使用 `scrapgo-battle-v2`，开局摘要包含全部档位、过滤条件、状态规则和角色即死率。持续状态保存施放时的档位，后续轮次不会回到 OC1。[Replay.VerifyPractice](../Network/Protocol/Runtime/Replay.cs) 按 SGR1 首行匹配当前表或已保存的 M2 表。只在开局选择一次规则，后续任何不匹配都会拒绝整份录像。

## 支持范围

转换器白名单共有 **34 种函数名**，含 `addState`，以及 **42 种状态名**。数字包含既有映射，按名称统计。某个函数可转换，仍需检查同一技能内的全部函数、目标、字段和各档参数。此处没有测量完整 Atlas 数据库的可导入比例。

| 类别 | Nice 输入与处理 |
| --- | --- |
| 目标与等级 | `funcTargetTeam` 接受 `player`、`all` 和旧样例使用的 `playerAndEnemy`。支持 `self / ptOne / ptAll / enemy / enemyAll`。两队都使用玩家视角。每个技能只允许一种手选目标。宝具单体敌人由对位决定，不支持额外点选友方。 |
| OC | 每满 100% NP 提供一档，叠加 `upChagetd`，取 1 至 5。释放合法后才消费。按每个函数分别从 `svals`、`svals2` 至 `svals5` 取同等级参数。缺失或 null 的档位回退第一档。显式空数组、缺少对应等级或技能带 OC 表会报错。 |
| 特性 | `functvals` 筛选角色与当前状态，正项任一匹配且负项全部不匹配才通过。有条件但目标无任何特性时失败。`buffs[0].vals` 是状态自身的标签。`addIndividuality / subIndividuality` 临时赋予或抑制角色特性，移除状态后恢复。试玩表自定义 100 为常规强化族、101 为 OC、200 为受弱化耐性影响的状态。 |
| 伤害 | `damageNp / damageNpPierce / damageNpSafe` 分别走普通、忽略正防御、保留 1 HP。`damageNpIndividual` 只查角色特性，`damageNpStateIndividualFix` 只查状态标签。`damageNpIndividualSum` 按指定一方的状态数与角色特性出现次数计算，允许指定上限。`damageNpHpratioLow / damageNpHpratioHigh` 按施放者的已损或剩余 HP 比例追加倍率。 |
| 附加状态 | 相同的非零 `buffGroup` 互斥。`SameBuffLimitNum` 配合 `SameBuffLimitTargetIndividuality` 限制匹配状态数量。`ForceAddState` 跳过概率和免疫，仍须通过分组与层数检查。`upGrantstate / downGrantstate / upTolerance / downTolerance / avoidState` 及解除成功率、解除耐性支持默认模式的 `ckSelfIndv / ckOpIndv`，在使用时检查。其他状态上的这两个条件暂时拒绝。 |
| 解除及调整 | `subState` 用 `traitVals` 选状态。无数量参数时从最新到最旧尝试全部匹配项。两个数量参数齐备时上限取较大值，`Value > 0` 从最早开始，其他从最新开始。`UnSubState` 保护状态，`ForceSubState` 可强制解除。`shortenBuffturn / extendBuffturn / shortenBuffcount / extendBuffcount` 用 `TargetList` 筛选。无限的那一项不改变。默认最低保留 1，带 `AllowRemoveBuff` 可减到零。 |
| 冷却 | `shortenSkill / extendSkill` 对全部技能或 `Value2` 指定的第 1 至 3 格生效。限制在 0 至 999。前置技能改变冷却后重新判断对方已经排好的技能。 |
| NP 与星 | 支持固定增减、`gainMultiplyNp / lossMultiplyNp` 按当前 NP 计算、`gainNpCriticalstarSum` 按施放方现有星数计算。`gainNpBuffIndividualSum` 计算匹配状态数，`gainNpIndividualSum` 另加角色特性出现次数，`gainNpTargetSum` 每个符合角色只计一次。后两者的 `Value2` 从 0 至 4 分别表示收效者、其友方、敌方、全部、除其本人外全部。 |
| HP 与即死 | 固定和比例治疗保留小数到施加治疗与接受治疗的修正都完成。直接扣血绕开无敌与受击监听，致死时可触发毅力。安全扣血保留 1 HP。`instantDeath` 计算基础率、角色即死率、赋予修正与抗性，免疫优先。`forceInstantDeath` 绕过该判定。 |

### 与上游的边界

- 伤害继续使用 [ScrapGo 数值基线](Battle.md)。没有移植职阶矩阵、逐 hit 伤害、宝具连锁、后排、礼装、场地、被动技能或完整 AI。角色的 `deathRate` 使用万分制，默认 10000。输入的星数、HP 和 NP 变化沿用原单位，10000 NP 等于 100%。倍率与概率从千分制换成万分制。
- ScrapGo 使用整数或定点计算，HP 不低于 0，NP 上限 300%，不会在 99% 时自动补满。状态按双方完成一轮扣减，计数用完立即移除。参考测试把半轮折合整轮，把致死后的负 HP 归零。浮点临界截断、伤害基数、取整步骤与上游可能不同。
- 比较的是概率计算值。ScrapGo 在施放时按目标使用局内效果随机流，0% 与 100% 不抽随机数。模拟器中的手选判定、固定阈值和弹窗没有进入 PvP。强制、免疫或可用次数会影响是否消费状态。
- 不接收未知效果、未支持的 `svals` 字段、随机目标、条件脚本、支援专用参数、永久或含义不明的零时长状态。尚未接入依赖复杂脚本的关联替代、嵌套技能和角色专用特例。原生触发子技能继续走原有的施放路径。批量预检见[内容说明](../Content/README.md)。

## 上游对照如何重跑

日常运行 `python -B Tests/verify.py` 即可。它会验证生成表、执行 [195 条数值样例](../Tests/Cases/LaplaceReference.g.cs) 和 [PvP 组合测试](../Tests/Cases/LaplaceCases.cs)，并比较可用的运行环境。普通构建不需要安装 Dart。

如果本机有固定版本的 Chaldea 源码和 Dart SDK，可重新执行上游片段。开发时使用 Dart 3.10.7，示例路径可换成本机目录。

```powershell
python -B Tests/verify.py --seeds 1024 --laplace-source C:\src\chaldea --dart C:\sdk\dart-sdk\bin\dart.exe
```

[参考工具](../Tests/laplace_reference.py) 在运行前按 LF 规范化并校验上游文件 SHA-256。它只在临时目录中将固定行段装入[测试环境](../Tests/Reference/Harness.dart.in)。测试提供六名虚拟角色、无界面交互的战场及参数，执行选定的 Dart 方法或表达式，核对 18 组整数输入与输出。C# 侧通过正常技能和两格释放断言结果。这里没有启动整个 Flutter 应用，也没有比较两套游戏的完整伤害或整场胜负。

上游变化时，先审查提交和相关函数，再更新校验值与选段。`python -B Tests/laplace_reference.py --source C:\src\chaldea --dart C:\sdk\dart-sdk\bin\dart.exe --write` 只用于审查之后重新生成测试数据。正常检查默认只读。

## 来源与版本

- [Chaldea 战斗模块](https://github.com/chaldea-center/chaldea/tree/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle) 固定在 `2713314ad48781f54e2081bd3f75f07b220d71a7`。重点对照 [OC 行选择](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/function_executor.dart#L649-L655)、[释放时序](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/models/svt_entity.dart#L1726-L1764)、[状态附加](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/add_state.dart#L140-L238)、[解除](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/sub_state.dart)、[宝具参数](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/damage.dart#L89-L185) 和 [即死判定](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/instant_death.dart#L80-L150)。全部测试所用文件及范围见上述工具和模板。
- Atlas Academy 的 [Nice 数据结构](https://github.com/atlasacademy/fgo-game-data-api/blob/fb9a1193268cd5f2e7148fd460c5f54476cf1c25/app/schemas/nice.py) 与[枚举](https://github.com/atlasacademy/fgo-game-data-api/blob/fb9a1193268cd5f2e7148fd460c5f54476cf1c25/app/schemas/gameenums.py) 固定在 `fb9a1193268cd5f2e7148fd460c5f54476cf1c25`。
- Chaldea 项目提供 [AGPL-3.0 许可文本](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/LICENSE)。本分支独立编写 C# 规则，保存数值样例、测试适配与来源说明。上游源码、临时组合脚本、Dart SDK 和第三方游戏资产不随项目与试玩包分发。此变更没有替项目选择发布许可。
