# Laplace 调研与配置复用

[工程入口](../README.md) · [内容管线](../Content/README.md) · [旧版样例](Legacy.md)

## 结论

把复用重点放在**技能的组成方式、目标选择和效果数据**。玩法层拥有六格、改判、追加宝具和追击。服务端、团结与回放共用一个 C# 执行器。新增同类技能可组合现有操作，增加新语义仍需开发和测试。

Atlas Academy 的 [API 源码](https://github.com/atlasacademy/fgo-game-data-api) 定义结构化数据，Chaldea 的 [Laplace](https://docs.chaldea.center/zh/laplace/faq) 包含模拟执行逻辑。此次阅读了 Chaldea 提交 `2713314ad48781f54e2081bd3f75f07b220d71a7` 和 Atlas API 提交 `fb9a1193268cd5f2e7148fd460c5f54476cf1c25`。仓库内的 C# 实现独立编写，未内嵌 Dart 运行时、导入原作角色或复制外部模拟器代码。未运行 Laplace 做逐段数值对照，不能把下表当成结果等价证明。

| 上游位置 | 观察到的机制 | 本项目落点与差异 |
| --- | --- | --- |
| [Skill.activate](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/models/skill.dart#L146-L304) | 冷却、选人、分支、施法前后事件 | [Plan](../Battle/Core/Runtime/Plan.cs) 验证显式目标。双方技能按顺序交替，前项可能使后项失效。没有运行中弹窗。 |
| [效果分发](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/function_executor.dart#L183-L458) · [等级和目标](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/function_executor.dart#L643-L839) | 按函数类型分发、选择等级表、筛选队伍与对象 | [nice.py](../Tools/Content/nice.py) 在构建时选定等级与 OC。[Effects.cs](../Battle/Core/Runtime/Effects.cs) 顺序执行职业无关的效果。目标为自身、友方单体、友方全体、敌方单体或敌方全体。 |
| [状态实例](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/models/buff.dart#L128-L190) · [使用次数](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/models/buff.dart#L564-L600) | 状态分别保存数值、次数与逻辑时长 | [Status](../Battle/Core/Runtime/BattleState.cs) 记录来源、技能、效果下标、唯一实例号和剩余寿命。双方共用整轮计时，同一伤害函数打多人只消耗一次进攻增益。 |
| [附加状态](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/add_state.dart#L176-L226) · [NP 变化](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/gain_np.dart#L10-L25) · [伤害参数](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/lib/app/battle/functions/damage.dart#L178-L218) | 判定成功率、增减 NP、分开计算宝具与色卡修正 | 效果概率使用局内随机流。每队单独持星，NP 上限 300%。攻击按旧项目的 0.1 系数起算，省略职阶、段数与多种特攻。 |

## 能读哪些 Nice 数据

以 [NiceFunction 参数表](https://github.com/atlasacademy/fgo-game-data-api/blob/fb9a1193268cd5f2e7148fd460c5f54476cf1c25/app/schemas/nice.py#L780-L807)、[目标定义](https://github.com/atlasacademy/fgo-game-data-api/blob/fb9a1193268cd5f2e7148fd460c5f54476cf1c25/app/schemas/nice.py#L384-L446) 和 [状态类型枚举](https://github.com/atlasacademy/fgo-game-data-api/blob/fb9a1193268cd5f2e7148fd460c5f54476cf1c25/app/schemas/gameenums.py#L973-L1017) 为参照。使用自建数值样例，入口为 [Pilot.json](../Content/Pilot.json) 的第一个技能。无需联网。

- `funcTargetTeam` 接受 `player` 或 `playerAndEnemy`。只处理目标 `self / ptOne / ptAll / enemy / enemyAll`。双方都按己方视角执行。仅适用于已经适配 PvP 的输入。
- `svals` 按技能或宝具等级从 1 起取行。`svals2` 至 `svals5` 由 OC 参数指定。当前练习包的 OC 在生成时固定，不按施放瞬间的剩余 NP 重选。
- 概率与比例类数值从千分制乘 10 得到万分制。NP 变动保留原单位，10000 表示一整管。HP、复活量和星数保持整数。例子中二级攻击提升 150 会生成 1500，即 15%。
- 已接入 `addState` 子集、加减 NP、加减暴击星、固定治疗、宝具伤害及无视正防御伤害。状态白名单以 [STATES](../Tools/Content/nice.py) 为准。单技能只能选择一个显式目标。永久状态、零时长歧义、复杂特性条件、随机目标、脚本和多分支仍需单独设计。
- [转换器测试](../Tests/content_cases.py) 验证受支持字段和部分拒绝路径。转换器没有覆盖整个上游模式。引入其他来源前要逐项审查新字段、单位、授权和动作时序。

## 下一批建议

先以同一组已授权的数字样例，分别比较选人、成功率边界、何时消耗次数、能否驱散和真实 HP 变化。优先补足旧表中出现较多的魅惑、特攻、即死与目标集中。即死抗性与强制死亡需要分开。目标集中需要决定是覆盖技能目标还是只影响按格攻击。新策略加入规则版本，并保留原版本录像的验证入口。

如后续直接引入上游实现，先检查 [Chaldea 许可](https://github.com/chaldea-center/chaldea/blob/2713314ad48781f54e2081bd3f75f07b220d71a7/LICENSE) 和引入文件的版权说明。数据来源、素材来源及代码许可分别登记。
