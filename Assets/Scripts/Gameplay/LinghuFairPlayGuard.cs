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
    }
}
