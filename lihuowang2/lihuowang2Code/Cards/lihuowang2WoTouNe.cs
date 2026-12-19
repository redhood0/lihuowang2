using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using lihuowang2.Characters;
using lihuowang2.Powers;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Cards;

// 我头呢：技能牌（非普通）。
// 效果：获得 {JiaXue} 点假血（假血 = 虚拟生命池，见 Powers/JiaXuePower.cs），抽 1 张牌。
// 升级：假血 8 → 12（+4），抽牌数不变。
[RegisterCard(typeof(lihuowang2CardPool))]
public class lihuowang2WoTouNe : ModCardTemplate
{
    // 费用 / 类型 / 稀有度 / 目标
    private const int energyCost = 1;
    private const CardType type = CardType.Skill;
    private const CardRarity rarity = CardRarity.Uncommon;
    private const TargetType targetType = TargetType.Self;
    private const bool shouldShowInCardLibrary = true;

    // 卡图：images/cards/lihuowang2WoTouNe.png（缺失时用占位图）。
    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    // 悬停提示：描述里点名了模组能力「假血」。
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<JiaXuePower>()];

    // JiaXue = 获得的假血层数（8，升级 +4 → 12）。
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("JiaXue", 8m)
    ];

    public lihuowang2WoTouNe() : base(energyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    // 打出：给自己挂假血。层数 = 卡面上的 JiaXue，再打一张会叠加；再抽 1 张牌（升级不加抽牌数）。
    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<JiaXuePower>(choiceContext, Owner.Creature,
            DynamicVars["JiaXue"].BaseValue, Owner.Creature, this);

        await CardPileCmd.Draw(choiceContext, 1m, Owner.Creature.Player!);
    }

    // 升级：假血 8 → 12（抽牌数不变）
    protected override void OnUpgrade()
    {
        DynamicVars["JiaXue"].UpgradeValueBy(4);
    }
}
