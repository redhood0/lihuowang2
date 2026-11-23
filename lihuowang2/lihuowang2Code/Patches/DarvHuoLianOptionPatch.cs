using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using lihuowang2.Characters;
using lihuowang2.Relics;

namespace lihuowang2.Patches;

// 把先古遗物「火莲」插进达弗（Darv）的初始选项，**保持三选一**，且只在角色是李火旺时出现。
//
// 为什么不用 RitsuLib 的 RegisterAncientOption<Darv>：
//   那个 API 是"往达弗自己生成的选项后面追加"（见 RitsuLib 的 AncientEventInitialOptionsRegistryPatch），
//   达弗原版本来就有 3 个选项（3 个普通遗物，或 2 个普通遗物 + 尘封魔典），追加后变成四选一。
//
// 做法：后置补丁达弗自己的 GenerateInitialOptions（RitsuLib 的追加补丁打在 wrapper 上，
//   我们改的是它内部调用的那个实现，所以两边不会叠加）：
//   · 角色不是李火旺 → 原样返回；
//   · 已经有火莲 → 原样返回（不重复给）；
//   · 否则随机挑一个**非尘封魔典**的普通遗物选项，把它换成火莲（位置随机），总数仍是 3。
//     不替换尘封魔典：那是李火旺唯一的先古卡来源（季灾），换掉等于把人家的先古卡吞了。
internal static class DarvHuoLianOptionPatch
{
    private const string HarmonyId = "lihuowang2.darv_huolian_option";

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

            // Darv 覆写的 protected GenerateInitialOptions()（无参）
            MethodInfo? target = AccessTools.Method(typeof(Darv), "GenerateInitialOptions", Type.EmptyTypes);
            MethodInfo? postfix = AccessTools.Method(typeof(DarvHuoLianOptionPatch), nameof(Postfix));

            if (target == null || postfix == null)
            {
                logger.Warn("Darv HuoLian patch target not found; Huo Lian will not appear in Darv's options.");
                return;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            _applied = true;
            logger.Info("Darv patch applied: Huo Lian replaces one relic option for Li Huowang (3 choices total).");
        }
        catch (Exception ex)
        {
            logger.Warn($"Darv HuoLian patch failed: {ex.Message}");
        }
    }

    private static void Postfix(Darv __instance, ref IReadOnlyList<EventOption> __result)
    {
        Player? owner = __instance.Owner;
        if (owner == null)
        {
            return;
        }

        // 只有李火旺才会看到（其它角色保持官方达弗不变）。
        if (owner.Character is not lihuowang2Character)
        {
            return;
        }

        // 已经拿过火莲就不再出现。
        if (owner.GetRelic<lihuowang2Relic_HuoLian>() != null)
        {
            return;
        }

        if (__result == null || __result.Count == 0)
        {
            return;
        }

        List<EventOption> options = __result.ToList();

        // 可替换的只有普通遗物：保留「尘封魔典」（李火旺的先古卡来源）。
        List<int> replaceable = Enumerable.Range(0, options.Count)
            .Where(index => options[index].Relic is not DustyTome)
            .ToList();
        if (replaceable.Count == 0)
        {
            return;
        }

        RelicModel relic = ModelDb.Relic<lihuowang2Relic_HuoLian>().ToMutable();
        relic.Owner = owner;

        // 与官方的 AllowedOptions 口径一致：游戏模式禁用该遗物时不要硬塞。
        if (!relic.IsAllowed(owner.RunState))
        {
            return;
        }

        int removeIndex = replaceable[__instance.Rng.NextInt(replaceable.Count)];
        options.RemoveAt(removeIndex);
        options.Insert(__instance.Rng.NextInt(options.Count + 1), CreateOption(__instance, relic));
        __result = options;
    }

    // 与官方 EventModel.RelicOption(RelicModel) 等价：选项文案回落到遗物自己的 Title / DynamicEventDescription
    // （events.json 里没有 DARV.pages.INITIAL.options.<遗物ID> 这个 key），选择后获得遗物并结束事件。
    private static EventOption CreateOption(Darv ancient, RelicModel relic)
    {
        string textKey = $"DARV.pages.INITIAL.options.{relic.Id.Entry}";

        return EventOption.FromRelic(relic, ancient, async () =>
        {
            await RelicCmd.Obtain(relic, ancient.Owner!);
            FinishAncient(ancient);
        }, textKey);
    }

    // 官方 AncientEventModel.RelicOption 的 onChosen 就是「RelicCmd.Obtain + Done()」，Done() 是 protected，
    // 从外部只能反射调用（游戏更新后若改名会在日志里报警）；官方 EventModel 里的同名单参重载不是我们要的。
    private static readonly MethodInfo? DoneMethod = typeof(AncientEventModel)
        .GetMethod("Done", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void FinishAncient(AncientEventModel ancient)
    {
        if (DoneMethod == null)
        {
            Entry.Logger.Warn("[lihuowang2] 找不到 AncientEventModel.Done()，达弗事件可能停在本页。");
            return;
        }

        DoneMethod.Invoke(ancient, null);
    }
}
