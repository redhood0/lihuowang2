using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using lihuowang2.Characters;
using lihuowang2.Powers;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Cards;

// 离火：X 费技能牌。
// 效果：对所有敌人施加 Layers（2）层点燃，重复 X 次；
//       升级后重复 X+1 次（X = 打出时实际消耗的能量）。
// 注意：逐次施加而不是一次性施加 2X 层 —— 遗物「黑手」是"每次施加点燃 +1 层"，
//       次数本身有效果（X 次 = 多拿 X 层），合并成一次会少算。
//
// X 费的写法（与「迷惘天道·季灾」lihuowang2JiZai 相同，引擎自带 Cascade / 旋风类卡也是这一套）：
//   · 覆写 HasEnergyCostX => true；
//   · 构造函数里的费用传 -1（引擎据此把卡面渲染成 X，并在打出时消耗掉全部能量）；
//   · 打出时用 ResolveEnergyXValue() 取回"这张牌实际消耗了多少能量"= X。
//
[RegisterCard(typeof(lihuowang2CardPool))]
public class lihuowang2Lihuo : ModCardTemplate
{
    // 费用 -1 + HasEnergyCostX => 卡面显示 X 费
    private const int energyCost = -1;
    // 卡牌类型（技能）
    private const CardType type = CardType.Skill;
    // 卡牌稀有度
    private const CardRarity rarity = CardRarity.Uncommon;
    // 目标类型（AllEnemies：全体敌人）
    private const TargetType targetType = TargetType.AllEnemies;
    // 是否在卡牌图鉴中显示
    private const bool shouldShowInCardLibrary = true;

    // 每次施加的点燃层数，本地化用 {Layers:diff()} 显示
    private const string LayersVarName = "Layers";

    // 悬停提示：点燃是什么
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<DianranPower>()];

    // 卡图资源。对应 lihuowang2/images/cards/lihuowang2Lihuo.png（缺失时用占位图）。
    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    // 卡牌基础数值：Layers = 每次施加的点燃层数（2）。
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar(LayersVarName, 2m)
    ];

    public lihuowang2Lihuo() : base(energyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    // X 费：卡面显示 X，打出时消耗全部能量（引擎机制，不用自己写）。
    protected override bool HasEnergyCostX => true;

    // 打出：对所有敌人施加 2 层点燃，重复 X 次（升级 X+1 次）。
    // 升级只改次数，不改层数，所以不需要 OnUpgrade。
    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int x = ResolveEnergyXValue();
        int times = IsUpgraded ? x + 1 : x;
        if (times <= 0)
            return;

        int layers = (int)DynamicVars[LayersVarName].BaseValue;
        if (layers <= 0)
            return;

        // 第 i 轮：给当时还活着的所有敌人各施加 layers 层（点燃本身不造成伤害，敌人在此期间不会死，
        // 但每轮重新取一次存活列表，防止中途被别的效果带走）。
        for (int i = 0; i < times; i++)
        {
            List<Creature> targets = Owner.Creature.CombatState!.Enemies
                .Where(enemy => !enemy.IsDead)
                .ToList();
            if (targets.Count == 0)
                break;

            await DianranPower.ApplyIgnite(choiceContext, targets, layers, Owner.Creature, this);
        }
    }
}
