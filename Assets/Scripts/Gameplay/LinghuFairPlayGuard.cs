using Linghu.Network;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Client-side enforcement of the 4 non-negotiable player experience & fair-play redlines.
    /// </summary>
    public static class LinghuFairPlayGuard
    {
        public static bool ValidateShopItem(ShopItemDto item, out string reason)
        {
            if (item.combat_bonus != 0)
            {
                reason = $"拒绝展示/购买：商品 {item.item_id} 包含战斗数值加成 ({item.combat_bonus})，违背 0-P2W 红线。";
                return false;
            }
            if (item.is_gacha)
            {
                reason = $"拒绝展示/购买：商品 {item.item_id} 为概率抽卡项，违背明码标价红线。";
                return false;
            }
            if (item.price_jade <= 0)
            {
                reason = $"拒绝展示/购买：商品 {item.item_id} 缺少明码标价。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateAdRequest(string adType, out string reason)
        {
            if (adType != "voluntary_rewarded")
            {
                reason = "严禁强制插屏或误触诱导广告，仅允许玩家主动点击的激励视频。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateTravelPass(TravelPassDto pass, out string reason)
        {
            if (!pass.never_expires || pass.combat_bonus != 0)
            {
                reason = "游历通行证必须永不过期且零数值加成。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateChoiceBox(ChoiceBoxDefDto box, string chosenItemId, out string reason)
        {
            if (box.combat_bonus != 0 || box.is_gacha || box.price_jade <= 0)
            {
                reason = $"拒绝自选匣 {box.box_id}：严禁数值加成或概率抽卡。";
                return false;
            }
            if (box.candidate_ids == null || box.candidate_ids.Length < 2)
            {
                reason = "自选匣必须提供至少 2 个明码候选项。";
                return false;
            }
            if (!string.IsNullOrEmpty(chosenItemId))
            {
                bool found = false;
                for (int i = 0; i < box.candidate_ids.Length; i++)
                {
                    if (box.candidate_ids[i] == chosenItemId) { found = true; break; }
                }
                if (!found)
                {
                    reason = $"所选外观 {chosenItemId} 不在自选匣候选中。";
                    return false;
                }
            }
            reason = "";
            return true;
        }

        public static bool ValidateAdSlot(string adType, string adSlot, string mode, out string reason)
        {
            if (!ValidateAdRequest(adType, out reason)) return false;
            if (adSlot == "coop_revive_once" && mode != "coop_expedition")
            {
                reason = "拒绝触发：单局唯一自愿复活仅限合作探险 PVE，PVP 模式严禁复活。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateDualAffix(AffixDefDto primary, AffixDefDto secondary, out string reason)
        {
            if (!primary.symmetric || !secondary.symmetric)
            {
                reason = "双词缀派对房必须全员对称公平，禁止非对称数值偏向。";
                return false;
            }
            if (primary.affix_id == secondary.affix_id)
            {
                reason = "主副词缀不可重复。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateCupPrediction(int stakeCost, bool gambling, out string reason)
        {
            if (stakeCost != 0 || gambling)
            {
                reason = "周末杯竞猜严禁下注或对赌，必须零押注纯娱乐。";
                return false;
            }
            reason = "";
            return true;
        }

        public static bool ValidateSeasonCycle(ActiveSeasonInfoDto season, out string reason)
        {
            if (!season.never_expires || season.max_points <= 0)
            {
                reason = "轮换赛季徽章必须永不绝版可回溯，且积分目标有效。";
                return false;
            }
            reason = "";
            return true;
        }
    }
}
