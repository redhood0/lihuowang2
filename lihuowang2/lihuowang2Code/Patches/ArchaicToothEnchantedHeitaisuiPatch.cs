using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using lihuowang2.Cards;

namespace lihuowang2.Patches;

// 让「黑太岁」带附魔时依然能被官方遗物「古老牙齿」(ArchaicTooth) 超越成「岁岁公主」。
//
// 原因：官方附魔「特兹卡塔拉的余烬」(TezcatarasEmber) 在 OnEnchant 里给卡加上 CardKeyword.Eternal，
// 而 CardModel.IsRemovable => !Keywords.Contains(Eternal)，IsTransformable 在牌组里因此为 false；
// ArchaicTooth.AfterObtained 调 CardCmd.Transform 时会直接抛
// "Can't transform ... because it's un-transformable."，整个超越流程中断。
// 另外，若附魔对先古卡不满足 CanEnchant，RitsuLib 复制附魔时 CardCmd.Enchant 也会抛异常。
//
// 做法：只在古老牙齿真正结算前，针对本模组的初始卡「黑太岁」做两件兜底：
//   1. 摘掉 Eternal 关键字（保留附魔本身；RitsuLib 复制附魔时会把 Eternal 重新加到先古卡上）；
//   2. 附魔若无法施加到「岁岁公主」，先把附魔从源卡清掉，保证超越至少能完成。
// 只打本模组卡的补丁，不影响原版初始卡的超越行为。
internal static class ArchaicToothEnchantedHeitaisuiPatch
{
    private const string HarmonyId = "lihuowang2.archaic_tooth_enchanted_heitaisui";

    private static bool _applied;

    public static void Apply(Logger logger)
    {
        if (_applied)
        {
            return;
        }

        try
        {
            var harmony = new Harmony(HarmonyId);

            MethodInfo? obtained = AccessTools.Method(typeof(ArchaicTooth), "AfterObtained");
            MethodInfo? setup = AccessTools.Method(typeof(ArchaicTooth), "SetupForPlayer",
                [typeof(Player)]);
            MethodInfo? obtainedPrefix = AccessTools.Method(
                typeof(ArchaicToothEnchantedHeitaisuiPatch), nameof(PrepareStarterAfterObtained));
            MethodInfo? setupPrefix = AccessTools.Method(
                typeof(ArchaicToothEnchantedHeitaisuiPatch), nameof(PrepareStarterForPlayer));

            if (obtained == null || setup == null || obtainedPrefix == null || setupPrefix == null)
            {
                logger.Warn("ArchaicTooth patch target not found; enchanted Hei Tai Sui may not transcend.");
                return;
            }

            harmony.Patch(obtained, prefix: new HarmonyMethod(obtainedPrefix));
            harmony.Patch(setup, prefix: new HarmonyMethod(setupPrefix));
            _applied = true;
            logger.Info("ArchaicTooth patch applied: enchanted Hei Tai Sui can transcend to Princess Suisui.");
        }
        catch (Exception ex)
        {
            logger.Warn($"ArchaicTooth patch failed: {ex.Message}");
        }
    }

    private static void PrepareStarterAfterObtained(ArchaicTooth __instance)
    {
        PrepareStarter(__instance.Owner);
    }

    private static void PrepareStarterForPlayer(Player player)
    {
        PrepareStarter(player);
    }

    private static void PrepareStarter(Player? owner)
    {
        try
        {
            if (owner == null)
            {
                return;
            }

            CardModel? starter = owner.Deck.Cards.FirstOrDefault(c => c is Lihuowang2Heitaisui);
            if (starter == null)
            {
                return;
            }

            // 1. Eternal 会让 IsTransformable 为 false，导致 CardCmd.Transform 直接抛异常。
            if (starter.Keywords.Contains(CardKeyword.Eternal))
            {
                CardCmd.RemoveKeyword(starter, CardKeyword.Eternal);
            }

            // 2. 附魔若施加不到先古卡上，先清掉，避免 RitsuLib 复制附魔时抛异常。
            if (starter.Enchantment != null)
            {
                CardModel ancient = ModelDb.Card<lihuowang2LisuiGongzhu>();
                if (!starter.Enchantment.CanEnchant(ancient))
                {
                    CardCmd.ClearEnchantment(starter);
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"ArchaicTooth enchanted Hei Tai Sui prepare failed: {ex.Message}");
        }
    }
}
