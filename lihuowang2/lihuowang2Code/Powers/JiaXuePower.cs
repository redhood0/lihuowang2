using System;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Powers;

// 假血（增益）：虚拟生命值池。剩余假血 = 层数 - 已消耗，1 层挡 1 点生命损失。
//
// 结算顺序（引擎 CreatureCmd.Damage 内部）：
//   ① 增伤/减伤修正 → ② 扣格挡（DamageBlockInternal）→ ③ ModifyHpLost(BeforeOsty)
//   → ④ 伤害转移（Osty）→ ⑤ ModifyHpLost(AfterOsty) ← 本能力在这里动手
//   → ⑥ ModifyHpLost(AfterOstyLate) → ⑦ 真正 LoseHpInternal
//
// 所以"格挡优先于假血"是**引擎顺序天然保证**的：走到我们的钩子时格挡已经扣完了；
// 假血挡完还有剩的伤害，才会继续走后面的减免、最后才扣真实生命。
//
// ⚠ 是按「每次伤害实例」结算的，不是按"每次出牌/每个效果"：
//   · 多段攻击打带荆棘的敌人 → 每段各反伤一次，各扣一次假血；
//   · 回合结束时，「支配」结算一次、手里每张「毒素」各结算一次 —— 同一瞬间多次累加。
//   想要"整回合只吃一次"就得改玩法语义，这里保持与官方（缓冲/硬化外壳）一致。
//
// ⚠⚠ 结算必须拆成「算」和「扣」两段，而且**扣要靠引擎最后给出的结果**（这里踩过两次坑）：
//
//   本作真实伤害是「先算、后落地」：
//     CreatureCmd.Damage
//       → GetDamageResults(...)      ← dryRun 算一遍，里面会调 ModifyHpLost(AfterOsty)（= 我们的"算"）
//       → await Hook.BeforeDamageReceived(...)   ← 这里有 await，卡面预览随时插进来再调一次我们的"算"
//       → await ApplyDamageResults(...)          ← 才真正扣血
//       → await Hook.AfterDamageReceived(...)    ← 真伤害独有的收尾钩子
//
//   · `ModifyHpLost*` 是**返回值型钩子，预览也会调**（DamageVar.UpdateCardPreview →
//     GetDamageResultsPreview → Hook.ModifyHpLost，dryRun）。所以在里面直接扣层数，会出现
//     「【呼唤】上手 / 用镇定回血（HP 变化 → 手牌预览重算）」白掉假血。
//   · 反过来，"钩子里只记账、到 After 钩子提交"也不行：dry-run 和落地之间夹着 await，
//     期间任何一次预览都会覆盖掉记的账 → 假血干脆不掉了。
//   · 所以现在的写法：钩子里**完全无副作用**（只返回要挡多少），
//     真正扣层放在 `AfterDamageReceived`，用引擎给的 `DamageResult.IntendedHpLoss`
//     （格挡后、减血钩子前的伤害，整数）复算出该挡多少。不依赖任何跨调用状态。
[RegisterPower]
public class JiaXuePower : ModPowerTemplate
{
    private sealed class Data
    {
        // 已经替主人吃掉的生命损失总量（Amount 会不会被外部改都跟着它算剩余）
        public decimal consumed;

        // 上一个已结算的伤害结果（同一个结果可能被列出多次，避免重复扣）
        public DamageResult? lastSettledResult;
    }

    protected override object InitInternalData()
    {
        return new Data();
    }

    // 类型：增益
    public override PowerType Type => PowerType.Buff;

    // Counter：层数 = 假血总量，图标上显示的是「剩余」（见 DisplayAmount）。
    public override PowerStackType StackType => PowerStackType.Counter;

    // 图标显示的剩余假血 = 层数 - 已消耗。
    public override int DisplayAmount
        => Math.Max(0, base.Amount - (int)GetInternalData<Data>().consumed);

    // 假血为 0 时不显示这个能力（图标、悬停一起消失）。
    //
    // ⚠ 必须放行 Owner == null 的情况：图鉴/卡面 hover 用的是「规范实例」
    //   （`HoverTipFactory.FromPower<JiaXuePower>()` → ModelDb 里的那一个），它没有 Owner、Amount 是 0，
    //   一刀切成不可见会让「我头呢」卡面里的假血悬停变空白。
    protected override bool IsVisibleInternal => Owner == null || DisplayAmount > 0;

    // 图标：复用官方能力「吞噬暗影」(ConsumingShadowPower) 的图标（模组还没画专属图）。
    public override PowerAssetProfile AssetProfile
    {
        get
        {
            PowerModel devourShadow = ModelDb.Power<ConsumingShadowPower>();
            return new PowerAssetProfile(
                IconPath: devourShadow.IconPath,
                BigIconPath: devourShadow.ResolvedBigIconPath);
        }
    }

    // 即将失去生命时（格挡已扣完、伤转已结算），用假血顶掉尽可能多的部分。
    //
    // 用 AfterOsty 而不是更早的 BeforeOsty：BeforeOsty 在"伤害转移（死为你 Osty 之类的守卫）"
    // 之前，那段伤害本来就不该由本人承担；AfterOsty 才是"确实要掉自己的血"的位置。
    // 也不用 AfterOstyLate（官方「缓冲」用的那个）：那是"别的减伤都算完再兜底"的语义。
    //
    // ⚠⚠ 必须带 `DamagePreviewTiming timing` 这个参数！官方（AbstractModel）的签名是 6 个参数：
    //   `ModifyHpLostAfterOsty(Creature target, decimal amount, ValueProp props, Creature? dealer,
    //    CardModel? cardSource, DamagePreviewTiming timing)`，
    //   `Hook.ModifyHpLost` 调的也是这个 6 参数版本。**少写 timing 的那个重载引擎根本不会调**
    //   （踩过：写成 5 参数后伤害一点没挡，真实生命照掉，而 AfterDamageReceived 又照常扣假血 → 两边一起掉）。
    public override decimal ModifyHpLostAfterOsty(Creature target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource, DamagePreviewTiming timing)
    {
        // ⚠ 本方法必须**无副作用**：卡面预览也会调它（dryRun）。记账一律放到 AfterDamageReceived。

        // 只替「挂着这个能力的单位」挡，其它人的生命损失不管。
        if (target != Owner)
        {
            return amount;
        }

        int left = DisplayAmount;
        if (left <= 0 || amount <= 0m)
        {
            return amount;
        }

        // 只吸收整数点（生命/伤害都是整数；不足 1 点的零头留给真实生命，避免层数被小数啃掉半层）。
        int absorbed = (int)Math.Min(decimal.Floor(amount), left);
        if (absorbed <= 0)
        {
            return amount;
        }

        return amount - absorbed;
    }

    // 伤害真正落地之后才会到这里（预览不会调）：这里才扣层数。
    //
    // 吸收量用 `DamageResult.IntendedHpLoss` 复算：它是「格挡扣完、HP 减免钩子之前」的伤害
    // （整数、截断），和上面钩子拿到的 `amount` 同源；再按剩余假血取小，
    // 与 `ModifyHpLostAfterOsty` 里的算法完全一致（min(整数点, 剩余)）。
    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target != Owner)
        {
            return;
        }

        // `OriginalTarget` = 这一笔伤害原本打的是谁。宠物被打时引擎会给主人造一个"占位结果"
        // （UnblockedDamage = 0、没有 OriginalTarget），那种不能算到假血头上。
        if (result.OriginalTarget != Owner)
        {
            return;
        }

        Data data = GetInternalData<Data>();

        int absorbed = Math.Min(result.IntendedHpLoss, DisplayAmount);

        // 同一个 DamageResult 可能被列多次（伤害转移的收尾），别重复扣。
        if (absorbed > 0 && !ReferenceEquals(data.lastSettledResult, result))
        {
            data.lastSettledResult = result;
            data.consumed += absorbed;
            InvokeDisplayAmountChanged();

            // 诊断日志：每次假血真挡伤输出一行（吸收量 / 本次伤害 / 剩余）。
            Entry.Logger.Info($"[JiaXue] 挡下 {absorbed} 点 / 本次伤害 {result.IntendedHpLoss} / 剩余 {DisplayAmount}");
        }

        await RemoveIfEmpty();
    }

    private async Task RemoveIfEmpty()
    {
        if (DisplayAmount > 0)
        {
            return;
        }

        // 已经收过尸了（Owner.Powers 里没有本能力）就别重复闪/重复移除。
        if (Owner == null || !Owner.Powers.Contains(this))
        {
            return;
        }

        Flash();
        Entry.Logger.Info("[JiaXue] 假血归零，移除能力");
        await PowerCmd.Remove(this);
    }

    // ---------- 统一施加假血的入口 ----------
    // 与 DianranPower.ApplyIgnite 同款：以后卡牌/遗物要给假血，统一走这里，方便加全局修正。
    public static async Task Apply(PlayerChoiceContext choiceContext, Creature target, decimal amount,
        Creature? applier, CardModel? cardSource)
    {
        await PowerCmd.Apply<JiaXuePower>(choiceContext, target, amount, applier, cardSource);
    }
}
