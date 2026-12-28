using System;
using System.Linq;
using ScrapGo.Battle;
using static ScrapGo.Battle.EffectKind;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private static readonly string[] Names = { "系统", "砾锋", "澄潮", "岚叶", "响砧", "赤隼", "晨弦" };
        private static string NameOf(int id) => Names[id];

        private static string PowerName(int id) => id switch
        {
            11 => "振奋", 12 => "熔锋", 13 => "封锁", 14 => "破阵斩",
            21 => "净流", 22 => "蓄势", 23 => "回澜", 24 => "潮汐环", 25 => "回澜余波",
            31 => "列盾", 32 => "追风", 33 => "充能", 34 => "穿云矢", 35 => "风痕",
            41 => "坚守", 42 => "虹吸", 43 => "回响", 44 => "震山击", 45 => "回响护甲",
            51 => "鼓舞", 52 => "驱散", 53 => "浴火", 54 => "烈羽阵",
            61 => "协奏", 62 => "疗愈", 63 => "余音", 64 => "星弦箭", 65 => "余音回荡",
            _ => "技能 " + id
        };

        private static string Short(EffectKind kind) => kind switch
        {
            Attack => "攻击", Defense => "防御", NPDamage => "宝具威力", NPGain => "NP获取",
            NPCharge => "NP", Guts => "复活", Trigger => "触发", DebuffResist => "弱化耐性",
            Stun => "眩晕", NPSeal => "宝具封印", BusterPerformance => "红牌威力",
            ArtsCorrection => "蓝牌易伤", QuickCorrection => "绿牌易伤", ImmediateHurt => "伤害",
            StarGen2 => "暴击星", HPRecovery => "治疗", DebuffCleanse => "净化", BuffRemoval => "驱散",
            OverchargeUp => "OC", RemovalResist => "解除耐性", RemovalGrant => "解除成功率",
            StateImmune => "状态免疫", StateGrant => "状态成功率", StateResist => "状态耐性",
            DeathImmune => "即死免疫", DeathResist => "即死耐性", DeathGrant => "即死成功率",
            HealGrant => "治疗量", HPRecoveryGain => "受治疗量", NPScale => "当前NP",
            PercentHeal => "按最大HP回复", HpLoss => "扣血", SafeHpLoss => "扣血保底1",
            PercentHpLoss => "扣最大HP的", SafePercentHpLoss => "扣最大HP保底1",
            InstantDeath => "即死", ForceInstantDeath => "强制即死", IgnoreDefenseHurt => "无视防御伤害",
            TraitDamage => "伤害", LowHpDamage => "伤害", HighHpDamage => "伤害", SafeDamage => "伤害保底1",
            SkillCooldown => "冷却", RemoveStatus => "解除", ChangeBuffTurns => "状态轮数", ChangeBuffUses => "状态次数",
            AddTrait => "赋予特性", SuppressTrait => "暂时移除特性", TraitCountDamage => "叠加特攻",
            StatusDamage => "状态特攻", NPPerBuff => "每个匹配状态NP", NPPerStar => "每颗暴击星NP",
            NPPerTrait => "每项特性NP", NPPerTarget => "每名符合者NP",
            _ => kind.ToString()
        };

        private static string Percent(int value) => (value / 100f).ToString("0.##") + "%";
        private static string StatusName(Effect e)
        {
            string name = Short(e.Kind);
            if (e.Kind == OverchargeUp) return name + "+" + e.Value;
            if (e.Kind is AddTrait or SuppressTrait) return name + e.Value;
            return e.Value == 0 || e.Kind == Trigger || e.Kind == Guts ? name : name + (e.Value < 0 ? "↓" : "↑");
        }

        private string PowerHint(Power power, int oc = 0)
        {
            string Description(Effect e)
            {
                string who = e.Target switch
                {
                    Target.Self => "自身", Target.Allies => "友方全体", Target.Ally => "友方单体",
                    Target.Enemies => "敌方全体", _ => "敌方单体"
                };
                string what = Short(e.Kind);
                if (e.Kind == Trigger)
                {
                    what = e.When switch
                    {
                        Timing.Revived => "复活时", Timing.MainEnd => "回合末",
                        Timing.AfterDamage => "受伤后", _ => "绿牌攻击前"
                    };
                    var child = match.State.Rules.Get(e.Value);
                    what += string.Join("、", child.Effects.Select(s => Short(s.Kind)));
                }
                else if (e.Kind == AddTrait || e.Kind == SuppressTrait) what += e.Value;
                else if (e.Kind == RemoveStatus)
                {
                    what += e.Value == 0 ? "全部匹配状态" :
                        (e.Value > 0 ? "最早" : "最新") + Math.Abs(e.Value) + "个匹配状态";
                }
                else if (e.Value != 0)
                {
                    bool flat = e.Kind is HPRecovery or StarGen2 or Guts or OverchargeUp or SkillCooldown or
                        ChangeBuffTurns or ChangeBuffUses or HpLoss or SafeHpLoss;
                    if (e.Kind == SkillCooldown && e.SkillSlot > 0) what = "技能" + e.SkillSlot + what;
                    bool ratio = e.Kind is TraitDamage or LowHpDamage or HighHpDamage or SafeDamage or
                        TraitCountDamage or StatusDamage or ImmediateHurt or IgnoreDefenseHurt;
                    what += (e.Value > 0 && !ratio ? "+" : "") + (flat ? e.Value.ToString() : Percent(e.Value));
                    if (e.Kind == TraitDamage) what += "（特性" + e.Traits[0] + "时 ×" + Percent(e.Bonus) + "）";
                    if (e.Kind == StatusDamage) what += "（状态" + e.Traits[0] + "时 ×" + Percent(e.Bonus) + "）";
                    if (e.Kind == TraitCountDamage) what += "（每项+" + Percent(e.Bonus) + "）";
                    if (e.Kind == LowHpDamage || e.Kind == HighHpDamage)
                        what += " + " + (e.Kind == LowHpDamage ? "已损" : "剩余") + "血量比例×" + Percent(e.Bonus);
                }
                if (e.Kind is RemoveStatus or ChangeBuffTurns or ChangeBuffUses or NPPerBuff or NPPerTrait or NPPerTarget)
                    what += e.Traits.SequenceEqual(new[] { -101, 100 }) ? "（常规强化，OC除外）" :
                        e.Traits.Count == 0 ? "" : "（状态特性" + string.Join("/", e.Traits) + "）";
                if (e.Count.Limit > 0) what += "（上限" + e.Count.Limit + "）";
                if (e.StateRule != null && e.StateRule.OpponentTraits.SequenceEqual(new[] { 200 }))
                    what += "（弱化）";
                return who + " " + (e.Chance != 10000 ? Percent(e.Chance) + "概率 " : "") + what +
                    (e.Turns == 0 ? "" : " " + e.Turns + "轮") + (e.Uses == 0 ? "" : " " + e.Uses + "次") +
                    (e.Tag == 0 ? "" : "（特性 " + e.Tag + "）") +
                    (e.Conditions.Count == 0 ? "" : "（特性 " + string.Join("/", e.Conditions) + "）");
            }
            return PowerName(power.Id) + (oc == 0 ? "" : "  当前OC" + oc) + "   /   " +
                string.Join("   ·   ", power.AtCharge(Math.Max(1, oc)).Select(Description)) +
                (power.Cooldown > 0 ? "   /   冷却 " + power.Cooldown + " 轮" : "");
        }

        private static string ActionName(BattleAction a) => a.Kind switch
        {
            ActionKind.Release => "宝具", ActionKind.Draw => "平局", ActionKind.Prepare => "准备",
            ActionKind.Extra => "追击", _ => a.Weak ? "弱化普攻" : "普攻"
        };

        private static string Why(BlockedBy reason) => reason switch
        {
            BlockedBy.Dead => "已退场", BlockedBy.Stunned => "被眩晕", BlockedBy.Sealed => "被封印",
            BlockedBy.LowNp => "NP不足", BlockedBy.NoTarget => "目标已退场", _ => "冷却中"
        };

        private static string Describe(BattleEvent e)
        {
            string phase = e.Slot < 0 ? "前置" : e.Slot == 6 ? "结束" : "格 " + (e.Slot + 1);
            string who = NameOf(e.Source), to = NameOf(e.Target);
            string result = e.Kind switch
            {
                EventKind.Skill => who + "  使用  " + PowerName(e.PowerId),
                EventKind.Action => e.Action.Value.Kind == ActionKind.Draw ? "同色平局" :
                    who + "  " + ActionName(e.Action.Value) + "  /  " + to,
                EventKind.Blocked => who + "  " + Why(e.Reason) + "，取消" +
                    (e.Action.HasValue ? ActionName(e.Action.Value) : PowerName(e.PowerId)),
                EventKind.Damage => to + "  受到 " + e.Value + " 伤害，剩余 HP " + e.Detail,
                EventKind.Heal => to + "  恢复 " + e.Value + " HP",
                EventKind.HpLost => to + "  扣除 " + e.Value + " HP，剩余 HP " + e.Detail,
                EventKind.DeathCheck => to + "  即死判定，最终概率 " + Percent(e.Value),
                EventKind.StateCheck => to + "  状态生效概率 " + Percent(e.Detail) + " → " + Percent(e.Value),
                EventKind.Overcharge => who + "  " + PowerName(e.PowerId) + "  OC" + e.Value + "，消耗 " + Percent(e.Detail) + " NP",
                EventKind.TraitBonus => to + "  特性 " + e.Detail + "，伤害倍率 ×" + Percent(e.Value),
                EventKind.CountBonus => to + "  特性计数 " + e.Detail + "，伤害倍率 ×" + Percent(e.Value),
                EventKind.CooldownChanged => to + "  技能" + e.Instance + " 冷却剩余 " + e.Detail + " 轮",
                EventKind.TurnsChanged => to + "  状态 #" + e.Instance + " 剩余 " + e.Detail + " 轮",
                EventKind.UsesChanged => to + "  状态 #" + e.Instance + " 剩余 " + e.Detail + " 次",
                EventKind.Np => to + "  NP " + (e.Value / 100f).ToString("+0.##;-0.##;0") + "%，现有 " +
                    (e.Detail / 100f).ToString("0.##") + "%",
                EventKind.Stars => who + (e.Value < 0 ? "  分配暴击星 " : "  获得暴击星 ") + Math.Abs(e.Value),
                EventKind.Critical => who + "  暴击",
                EventKind.Applied => to + "  获得状态  " + Short((EffectKind)e.Detail) + "  #" + e.Instance,
                EventKind.Expired => to + "  状态结束  " + Short((EffectKind)e.Detail) + "  #" + e.Instance,
                EventKind.Removed => to + "  解除状态  " + Short((EffectKind)e.Detail) + "  #" + e.Instance,
                EventKind.Failed => who + "  效果未命中  " + to,
                EventKind.Died => to + "  HP 归零",
                EventKind.Revived => to + "  复活，恢复 " + e.Value + " HP",
                EventKind.Triggered => who + "  触发  " + PowerName(e.Value),
                _ => null
            };
            return result == null ? null : phase + "      " + result;
        }
    }
}
