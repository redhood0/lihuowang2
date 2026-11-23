using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Cards;
using lihuowang2.Characters;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Relics;

// 火莲（先古级）：最大能量 +1；每场战斗开始时向抽牌堆塞 3 张灼烧。
//
// 获取途径：**达弗（Darv）的先古遗物选项**，且只有角色是李火旺时才会出现在选项里。
// 达弗本来固定给 3 个选项（3 个普通遗物，或 2 个普通遗物 + 尘封魔典），
// 火莲是**替换**掉其中一个普通遗物选项（总数仍是三选一），实现见 Patches/DarvHuoLianOptionPatch.cs。
// 稀有度是 RelicRarity.Ancient，所以不进普通遗物掉落池/商店。
[RegisterRelic(typeof(lihuowang2RelicPool))]
public class lihuowang2Relic_HuoLian : ModRelicTemplate
{
    // 先古遗物：引擎按稀有度取掉落与商店遗物，Ancient 天然不会出现在普通池里。
    public override RelicRarity Rarity => RelicRarity.Ancient;

    public override RelicAssetProfile AssetProfile => new(
        IconPath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png",
        IconOutlinePath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png",
        BigIconPath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png");

    // 悬停提示：描述里点名了官方的「灼伤」，给一张卡面预览。
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromCard<Burn>()];

    // 最大能量 +1（持有期间一直生效，等价原版 energyMaster +1）。
    // ⚠ 必须判 player != Owner：引擎给每个玩家算最大能量时（PlayerCombatState.MaxEnergy）
    //   都会问一遍场上所有遗物，官方给能量的遗物（EnergyMaster 等）全都这么筛；
    //   不筛就会连队友的最大能量一起 +1（单人看不出来，只有组队才暴露）。
    //   模组里「一炁·心素」「XiuZhenPower」是同样写法，可互相参照。
    public override decimal ModifyMaxEnergy(Player player, decimal amount)
        => player == Owner ? amount + 1m : amount;

    public override async Task BeforeCombatStart()
    {
        // 洗入抽牌堆：随机位置
        await CardPileCmd.AddToCombatAndPreview<Burn>(Owner.Creature, PileType.Draw, 3, Owner!,
            CardPilePosition.Random);
        await base.BeforeCombatStart();
    }
}
