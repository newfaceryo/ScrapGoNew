# 技能、配置和角色资产

[返回总设计](../Docs/Design.md) · [战斗规则](../Docs/Battle.md) · [迁移样例](../Docs/Legacy.md)

两支原创练习队的 M2 基表 [Pilot.json](Pilot.json) 包含 18 个主动技能、6 个宝具和 4 个子技能。当前对局用 [Laplace.json](Laplace.json) 覆盖其中 11 个主动技能和全部 6 个宝具。其余技能沿用基表。每项技能由通用操作组成，战斗层没有按六名角色 ID 分支的逻辑。名称、颜色图标与技能说明在客户端显示。热更新、动态换包与后排系统尚未实现。

## 数据如何进入游戏

```text
授权输入或原创配置 → 离线读取 → 解析技能引用和触发关系 → 校验 → 生成版本化规则包
原创美术源文件 → 模型与动作检查 → 团结预制体 → 角色表现表
```

- 战斗包包含稳定角色 ID、牌组、数值、技能、宝具、标签、效果和 PvP 参数。服务端与客户端读取同一版本，局中不访问外部 API。
- 表现表用角色 ID 关联头像、模型、动作、武器挂点、特效和音频。仅更换贴图时不改变战斗摘要。缺少表现资源可回退占位物，缺少战斗效果则不能静默进入对局。
- 保留来源标记、上游版本、转换器版本、覆盖项和内容摘要。导入时输出差异报告。角色调整和 PvP 系数单独存放，重跑导入不覆盖人工修改。

### 编辑、生成和验证

日常改动优先编辑 `Content/Laplace.json`。M2 表用于重放旧录像，改动基表会影响对应的开局摘要。在仓库根目录执行以下命令。

```powershell
python -B Tools/Content/audit_nice.py --check
python -B Tools/Content/build_rules.py
python -B Tools/Content/build_rules.py --check
python -B Tests/verify.py
```

生成器输出 [Pilot.g.cs](../Battle/Core/Runtime/Pilot.g.cs) 和 [LaplacePilot.g.cs](../Battle/Core/Runtime/LaplacePilot.g.cs)。两端从同一份源码构建。拒绝重复键、重复技能 ID、无效目标、未知效果、无效持续时间、缺失引用和悬空子技能。导入器只处理已列出的 Nice 子集。详见 [Laplace 的支持范围和字段换算](../Docs/Laplace.md)。

### 如何试导入一个技能

下面是一个原创示例。把 JSON 存到 `Local/overlay.json`，`replace` 将外部编号 88888888 对应的技能装到本地技能 33。选中的友方获得 38% NP，且三轮内下一次成功释放宝具时 OC 加一档。`upChagetd` 沿用数据格式的原拼写。

```json
{
  "format": "laplace-v1",
  "powers": [{
    "replace": 33, "level": 1,
    "nice": {
      "id": 88888888, "coolDown": [5],
      "functions": [
        {"funcType":"gainNp","funcTargetTeam":"player","funcTargetType":"ptOne","svals":[{"Value":3800}]},
        {"funcType":"addState","funcTargetTeam":"player","funcTargetType":"ptOne",
         "buffs":[{"type":"upChagetd","vals":[{"id":100},{"id":101}]}],
         "svals":[{"Value":1,"Turn":3,"Count":1}]}
      ]
    }
  }]
}
```

```powershell
python -B Tools/Content/audit_nice.py Local/overlay.json --check
python -B Tools/Content/build_rules.py --overlay Local/overlay.json --out Local/LaplacePilot.g.cs
```

输出留在 `Local/`，不会改变正在使用的试玩表。确认目标、单位和行为后，将这项配置合入 `Content/Laplace.json`，替换相同本地编号的条目，再按上节重新生成并测试。

批量预检也接受一份 NiceSkill 或 NiceTd、对象数组，或含 `skills`、`noblePhantasms` 数组的对象。`--level` 覆盖选定等级，默认采用覆盖表中的等级，未指定时取第 1 级。`--report` 只创建新文件，`--check` 遇到无法转换的内容会返回失败。报告分别列出整条技能和单个函数的结果，最终还需用覆盖表核对本地槽位。

```powershell
python -B Tools/Content/audit_nice.py Local/nice.json --level 1 --report Local/coverage.json
```

### 原生触发子技能

例如以下技能在三轮内最多触发两次。每次用绿牌出手前，先给本次攻击目标附加两轮绿牌易伤。只需把主技能 32 放入角色技能列表，子技能 35 不占用主动技能栏。

```json
[
  {"id":32,"cooldown":4,"effects":[
    {"kind":"Trigger","target":"Self","value":35,"turns":3,"uses":2,"when":"BeforeAttack","color":"G"}
  ]},
  {"id":35,"cooldown":0,"effects":[
    {"kind":"QuickCorrection","target":"Enemy","value":2200,"turns":2}
  ]}
]
```

## 效果执行模型

主动技能、宝具和被动触发共用一个效果列表。每个效果说明何时执行、作用于谁、满足什么条件、做什么以及持续多久。区分状态定义、局内实例与事件记录。两个同名增益可来自不同施放者，有独立的持续时间和可解除条件。

| 字段组 | 要表达的问题 |
| --- | --- |
| 身份 | 由哪次施法、哪个效果序号、哪名角色产生？ |
| 时机 | 立即、出手前、受击后、复活时、主行动结束还是整轮结束？ |
| 目标与条件 | 施法者、指定对象、前排全体、位置、存活状态和标签如何限制？ |
| 操作 | 修改数值、造成伤害、添加或移除状态、改变牌色、触发另一个技能等。 |
| 数值与期限 | 固定量或比例、等级表、成功率、剩余回合、剩余次数和消耗时机。 |
| 同时触发 | 优先级、来源顺序、目标顺序、能否叠加、刷新、驱散或递归。 |

运行时的 [Effect](../Battle/Core/Runtime/Rules.cs) 将类型、目标、数值、回合、次数、万分制概率、触发点、可选卡色、不可解除标记和特性条件分开。`StateRule` 描述分组、层数和生效条件，`CountRule` 描述计数对象和上限。下表是一种护卫技能的配置思路。

| 时间 | 目标 | 动作 |
| --- | --- | --- |
| 施放时 | 己方前排 | 添加两轮防御增益 |
| 施放时 | 自身 | 添加一次受击触发状态 |
| 首次实际受伤后 | 自身 | 恢复少量能量并消耗触发次数 |

每行都应有对应测试。零伤害时是否消耗、角色提前阵亡是否触发、重复施放是否刷新，都要由规则明确。导入器先检查引用、范围和不受支持的类型，执行时为触发深度与每轮事件数设上限，越界时报告完整来源链。

## 旧表接入和覆盖情况

旧选人表中 59 个角色直接引用 177 项技能。继续追踪 8 个触发子技能并加入 59 个宝具后，共有 540 条效果记录和 66 类不同的 `buffTypeString`。统计的是配置依赖，不能据此推断行为完整。

常规构建无需旧工程。拥有原始配置表时，可在本机额外运行以下检查。将最后一个参数替换为旧工程 `Assets/ScrapDog/Configs/MergedConfigs` 的路径。

```powershell
python -B Tools/Content/legacy.py '旧工程路径/Assets/ScrapDog/Configs/MergedConfigs'
python -B Tests/legacy_check.py '旧工程路径/Assets/ScrapDog/Configs/MergedConfigs'
```

1. 选人表 ID 9、22、25、30、31、52 的 52 行均能按字段转换，共 14 类。技能 1–10 级乘以宝具 1–5 级产生 50 套配置。可选检查在被忽略的 `Artifacts/LegacyCheck/` 生成数值表，用当前 C# 核心各自跑到终局，并重复计算每一轮。
2. ID 5 的复活、39 的绿牌攻击前、38 的主行动结束分别用自建匿名条件测试，两席互换。它们验证触发机制，未声称上述三名角色的所有效果已迁移。
3. 59 人按技能 10 级和宝具 1 级审计，465/540 行可以单独映射，75 行仍有缺口。较多的是魅惑 10 行、特攻 8 行、即死 7 行、目标集中 6 行和宝具特攻 5 行，另有难以解释的期限、参数表达式和超范围概率。兼容行数不表示角色可用率，更不证明和旧版整局结果一致。

旧表默认只输出统计。显式使用 `--emit-pilot` 才会写本机 `Content/Private/`。同名文件已存在时拒绝覆盖。个人数据和生成的私有规则不进入公用内容包。

## 开源参考和许可边界

[Atlas Academy](https://api.atlasacademy.io/docs) 提供结构化数据接口。[Chaldea 的说明](https://docs.chaldea.center/zh/laplace/faq)介绍了 Atlas 格式技能输入。优先研究 [Laplace 的效果分发](https://github.com/chaldea-center/chaldea/blob/main/lib/app/battle/functions/function_executor.dart)、[状态生命周期](https://github.com/chaldea-center/chaldea/blob/main/lib/app/battle/models/buff.dart)与[技能执行](https://github.com/chaldea-center/chaldea/blob/main/lib/app/battle/models/skill.dart)。对照时固定初始状态和随机输入，分别检查效果目标、顺序、次数、持续时间及实际数值。

正式运行端统一为 C#。把依赖弹窗的选择转换为可验证指令，把单方资源改为每队独立资源。只有通过样例核对的部分才能进入共享引擎。参考实现与 PvP 规则存在差异时，记录刻意保留的改动。

若移植代码，记录准确的上游提交、文件、版权和修改说明，核对[上游许可](https://github.com/chaldea-center/chaldea/blob/main/LICENSE)。初步考虑 AGPL-3.0，尚未为本工程确定最终许可或发布。外部数据、角色设定、图像、模型和音乐分别核对来源与授权。私人工作文件放在被忽略的 `Local/` 或 `Content/Private/`。

## Codex 与资产制作

建议先验证一个原创角色的完整流程。四视图确定比例和装备方向，三维重建后在 Blender 校准脚底、主发顶、肩线、骨架与蒙皮。复用现有 chibi-unity-pipeline 的处理经验，在独立工作副本里检查材质、描边、法线、动作和装备穿插。

进入客户端前检查待机、移动、普攻、受击、技能、准备、释放、死亡和胜利动作。技能使用命中标记播放飘字与特效，伤害来自战报。首批测试角色共享基础动作和占位特效。复杂衣物、特殊武器和脸部表情按角色追加验证。

Codex 负责生成校验脚本、转换配置、批量比对效果、整理资源映射和重复测试。数值取舍、视觉验收和对外发布由项目维护者确认。
