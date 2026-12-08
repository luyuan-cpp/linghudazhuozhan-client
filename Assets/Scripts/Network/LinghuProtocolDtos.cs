using System;

namespace Linghu.Network
{
    // All DTOs are strictly Unity JsonUtility-compatible flat arrays/structs (zero dynamic maps).

    [Serializable]
    public struct FairplayRedlinesDto
    {
        public bool zero_pay_to_win;
        public bool zero_gacha;
        public bool zero_stamina_gate;
        public bool zero_forced_daily;
        public bool zero_p2w_leaderboard;
        public bool pass_never_expires;
        public bool no_forced_interstitial_ads;
    }

    [Serializable]
    public struct HeroDefDto
    {
        public string hero_id;
        public string name;
        public string title;
        public string portrait_key;
        public bool free_unlock;
        public float base_speed;
        public int base_bubbles;
        public int base_power;
        public int combat_bonus;
    }

    [Serializable]
    public struct ModeDefDto
    {
        public string mode_id;
        public string name;
        public string summary;
        public int min_players;
        public int max_players;
        public int duration_sec;
    }

    [Serializable]
    public struct AffixDefDto
    {
        public string affix_id;
        public string name;
        public string description;
        public bool symmetric;
    }

    [Serializable]
    public struct ShopItemDto
    {
        public string item_id;
        public string name;
        public string category;
        public string tier;
        public string hero_id;
        public string asset_key;
        public int price_jade;
        public int combat_bonus;
        public bool is_gacha;
        public bool team_shared_visual;
        public bool host_shared_dlc;
        public bool giftable;
    }

    [Serializable]
    public struct BundleDefDto
    {
        public string bundle_id;
        public string name;
        public string[] item_ids;
        public int discount_percent;
        public int combat_bonus;
        public bool is_gacha;
    }

    [Serializable]
    public struct PassTierDto
    {
        public int level;
        public int required_xp;
        public int free_coins;
        public string premium_item_id;
        public int premium_coins;
    }

    [Serializable]
    public struct TravelPassDto
    {
        public string pass_id;
        public string name;
        public bool never_expires;
        public int price_jade;
        public int combat_bonus;
        public PassTierDto[] tiers;
    }

    [Serializable]
    public struct CatalogDto
    {
        public FairplayRedlinesDto redlines;
        public HeroDefDto[] heroes;
        public ModeDefDto[] modes;
        public AffixDefDto[] affixes;
        public ShopItemDto[] shop_items;
        public BundleDefDto[] bundles;
        public TravelPassDto[] travel_pass;
    }

    [Serializable]
    public struct LoginReqDto
    {
        public string user_id;
        public string nickname;
        public string platform;
    }

    [Serializable]
    public struct UserProfileDto
    {
        public string user_id;
        public string nickname;
        public string platform;
        public int save_version;
        public string selected_hero_id;
        public string equipped_bubble;
        public string equipped_outfit;
        public string equipped_resonance;
        public string equipped_frame;
        public int jade_balance;
        public int cosmetic_coins;
        public string[] owned_items;
        public bool ad_free_card_owned;
        public bool pass_unlocked;
        public int pass_xp;
        public int[] claimed_free_lvls;
        public int[] claimed_prem_lvls;
        public int reservoir_coins;
        public int matches_played;
        public int matches_won;
        public int total_kills;
        public int total_rescues;
    }

    [Serializable]
    public struct LoginRespDto
    {
        public bool ok;
        public string token;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct RoomCreateReqDto
    {
        public string mode;
        public string map_id;
        public string affix;
    }

    [Serializable]
    public struct RoomMemberDto
    {
        public string user_id;
        public string nickname;
        public string hero_id;
        public string bubble_skin_id;
        public string outfit_id;
        public string resonance_id;
        public int team_id;
        public bool ready;
    }

    [Serializable]
    public struct LobbyRoomDto
    {
        public string room_id;
        public string host_user_id;
        public string mode;
        public string map_id;
        public string affix;
        public string status;
        public string team_resonance_skin;
        public bool host_shared_dlc;
        public RoomMemberDto[] members;
    }

    [Serializable]
    public struct RoomRespDto
    {
        public bool ok;
        public LobbyRoomDto room;
    }

    [Serializable]
    public struct RoomStartReqDto
    {
        public string room_id;
    }

    [Serializable]
    public struct MemberTicketDto
    {
        public string user_id;
        public string ticket;
    }

    [Serializable]
    public struct RoomStartRespDto
    {
        public bool ok;
        public string room_id;
        public string battle_ws_url;
        public string ticket;
        public MemberTicketDto[] member_tickets;
        public string team_resonance_skin;
        public bool host_shared_dlc;
    }

    [Serializable]
    public struct ShopPurchaseReqDto
    {
        public string receipt_id;
        public string item_id;
        public string bundle_id;
        public string gift_to_user_id;
    }

    [Serializable]
    public struct ShopPurchaseRespDto
    {
        public bool ok;
        public int charged_jade;
        public string[] granted_ids;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct AdRewardReqDto
    {
        public string ad_type;
    }

    [Serializable]
    public struct AdRewardRespDto
    {
        public bool ok;
        public bool ad_skipped;
        public int coins_granted;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct BattleCmdDto
    {
        public string cmd;
        public string dir;
        public int seq;
        public string emote_id;
    }

    [Serializable]
    public struct BattlePlayerDto
    {
        public string user_id;
        public string nickname;
        public string hero_id;
        public string bubble_skin_id;
        public int team_id;
        public bool is_bot;
        public bool connected;
        public float x;
        public float y;
        public string facing;
        public string state;
        public float trapped_sec;
        public int max_bubbles;
        public int power;
        public int needles;
        public bool carrying_bun;
        public int kills;
        public int rescues;
    }

    [Serializable]
    public struct BattleBubbleDto
    {
        public int id;
        public string owner_id;
        public string skin_id;
        public int grid_x;
        public int grid_y;
        public float x;
        public float y;
        public int power;
        public float fuse_sec;
    }

    [Serializable]
    public struct BattleFlameDto
    {
        public int grid_x;
        public int grid_y;
        public float ttl_sec;
    }

    [Serializable]
    public struct BattlePickupDto
    {
        public int id;
        public int grid_x;
        public int grid_y;
        public string kind;
    }

    [Serializable]
    public struct BattleCrateDto
    {
        public int grid_x;
        public int grid_y;
        public bool pushable;
    }

    [Serializable]
    public struct BattleTriggerDto
    {
        public int element_id;
        public int grid_x;
        public int grid_y;
        public int frame;
        public bool active;
        public string kind;
    }

    [Serializable]
    public struct BattleBossDto
    {
        public bool active;
        public string id;
        public string name;
        public string phase;
        public float x;
        public float y;
        public int hp;
        public int max_hp;
    }

    [Serializable]
    public struct BattleMinionDto
    {
        public int id;
        public string kind;
        public bool has_secondary_coat;
        public float x;
        public float y;
        public int hp;
    }

    [Serializable]
    public struct BattleSnapshotDto
    {
        public string type;
        public int tick;
        public string room_id;
        public string mode;
        public string map_id;
        public string affix;
        public string team_resonance_skin;
        public int grid_width;
        public int grid_height;
        public string phase;
        public int winner_team;
        public float remaining_sec;
        public int wave;
        public int team1_score;
        public int team2_score;
        public BattlePlayerDto[] players;
        public BattleBubbleDto[] bubbles;
        public BattleFlameDto[] flames;
        public BattlePickupDto[] pickups;
        public BattleCrateDto[] crates;
        public BattleTriggerDto[] triggers;
        public BattleBossDto boss;
        public BattleMinionDto[] minions;
    }
}
